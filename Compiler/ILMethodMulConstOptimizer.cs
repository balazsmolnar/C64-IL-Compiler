using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler;

// Replaces "push constant 1/2/4; mul" with a fixed-count bit-shift (0/1/2
// asl's, baked in at compile time -- no runtime loop at all, unlike the
// general-purpose #shift_left which pulls its shift count off the stack
// every time it runs). Truncated multiplication by a power of two is
// exactly a left shift regardless of the other operand's sign, so this is
// safe for both int and uint.
//
// Mirrors ILMethodCompareConstOptimizer's shape (match "const, then op",
// replace with a "_const" macro variant) but only fires for the specific
// values that have a shift equivalent -- any other constant (3, 5, 100...)
// falls through untouched to the general #mul8/#mul16 shift-and-add macro.
class ILMethodMulConstOptimizer : PeepholeOptimizerPass
{
    private static readonly Dictionary<int, int> ShiftForValue = new()
    {
        [1] = 0,
        [2] = 1,
        [4] = 2,
        [8] = 3,
        [16] = 4,
        [32] = 5,
        [64] = 6,
        [128] = 7,
    };

    private static bool IsNarrowResult(ILOperation l) =>
        l.StackContent != null && l.StackContent.Count > 0 && l.StackContent[^1].GetStorageBytes() == 1;

    protected override IEnumerable<PeepholeRule> Rules => new[]
    {
        // int/uint: the constant feeds straight into Mul.
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#mul_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && ShiftForValue.ContainsKey(v),
            l => l.OpCode == ILOpCode.Mul && string.IsNullOrEmpty(l.Label))
            .WithRawParameter((ctx, w) => ShiftForValue[(int)w[0].RawParameter])
            .AllowInlinedWindows(),

        // long/ulong: Roslyn always widens an int constant with Conv_i8/
        // Conv_u8 before a 64-bit multiply (the same shape OpLdConst.Is16Bit
        // already special-cases to decide the constant itself needs a
        // 16-bit push) -- one more line in the window to match past that
        // conversion. Every power of two up to 128: #mul_shift_const16 is
        // smaller than the constant's push and #mul16 for all of them, and
        // far faster. (Only x * constant: in constant * x the other
        // operand's code lies between the two.)
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#mul_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && ShiftForValue.ContainsKey(v),
            l => (l.OpCode == ILOpCode.Conv_i8 || l.OpCode == ILOpCode.Conv_u8) && string.IsNullOrEmpty(l.Label),
            l => l.OpCode == ILOpCode.Mul && string.IsNullOrEmpty(l.Label))
            .WithRawParameter((ctx, w) => ShiftForValue[(int)w[0].RawParameter])
            .AllowInlinedWindows(),

        // x << n / x >> n by a constant 1..7 (8-bit values): an unrolled
        // shift instead of #shift_left8/#shift_right8's counted loop (which
        // also pushes and pulls the count). A signed value (OpShift.
        // IsSignedShift) shifts right arithmetically, the rest logically.
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#mul_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 7,
            l => l.OpCode == ILOpCode.Shl && string.IsNullOrEmpty(l.Label) && IsNarrowResult(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),

        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#div_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 7,
            l => (l.OpCode == ILOpCode.Shr || l.OpCode == ILOpCode.Shr_un) && string.IsNullOrEmpty(l.Label) && IsNarrowResult(l) && !OpShift.IsSignedShift(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),

        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#sar_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 7,
            l => string.IsNullOrEmpty(l.Label) && IsNarrowResult(l) && OpShift.IsSignedShift(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),

        // 16-bit x << n by a constant 1..15.
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#mul_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 15,
            l => l.OpCode == ILOpCode.Shl && string.IsNullOrEmpty(l.Label) && IsWideResult(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),

        // long >> n by a constant 1..15: an arithmetic shift.
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#sar_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 15,
            l => string.IsNullOrEmpty(l.Label) && IsWideResult(l) && OpShift.IsSignedShift(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),

        // ulong >> n by a constant 1..15: the same as / 2^n. Shr_un only:
        // a signed long shifts arithmetically (above).
        new PeepholeRule(
            (ctx, w) => new OpArithmetic2("#div_shift_const"),
            l => l.Operation is OpLdConst && l.RawParameter is int v && v >= 1 && v <= 15,
            l => l.OpCode == ILOpCode.Shr_un && string.IsNullOrEmpty(l.Label) && IsWideResult(l))
            .WithRawParameter((ctx, w) => (int)w[0].RawParameter)
            .AllowInlinedWindows(),
    };

    private static bool IsWideResult(ILOperation l) =>
        l.StackContent != null && l.StackContent.Count > 0 && l.StackContent[^1].GetStorageBytes() == 2 && l.StackContent[^1] != typeof(string);
}
