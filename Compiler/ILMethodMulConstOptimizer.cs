using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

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

    private static bool IsPowerOfTwo(int v) => ShiftForValue.ContainsKey(v);
    private static bool UpTo7(int v) => v >= 1 && v <= 7;
    private static bool UpTo15(int v) => v >= 1 && v <= 15;

    // One rule a row: the constant it takes, whether Roslyn widens that
    // constant first (Conv_i8/Conv_u8, before 16-bit arithmetic), the
    // operation after it, and the macro and its parameter.
    private static readonly (string What, Func<int, bool> Constant, bool Widened, LinePattern Operation, string Macro, Func<int, int> Parameter)[] Table =
    {
        // int/uint: the constant feeds straight into Mul.
        ("multiply by a power of two", IsPowerOfTwo, false,
            Op(ILOpCode.Mul), "#mul_shift_const", v => ShiftForValue[v]),

        // long/ulong: Roslyn always widens an int constant with Conv_i8/
        // Conv_u8 before a 64-bit multiply (the same shape OpLdConst.Is16Bit
        // already special-cases to decide the constant itself needs a
        // 16-bit push). Every power of two up to 128: #mul_shift_const16
        // is smaller than the constant's push and #mul16 for all of them,
        // and far faster. (Only x * constant: in constant * x the other
        // operand's code lies between the two.)
        ("16-bit multiply by a power of two", IsPowerOfTwo, true,
            Op(ILOpCode.Mul), "#mul_shift_const", v => ShiftForValue[v]),

        // x << n / x >> n by a constant 1..7 (8-bit values): an unrolled
        // shift instead of #shift_left8/#shift_right8's counted loop (which
        // also pushes and pulls the count). A signed value (OpShift.
        // IsSignedShift) shifts right arithmetically, the rest logically.
        ("8-bit shift left by a constant", UpTo7, false,
            Op(ILOpCode.Shl).Where(Leaves8Bit), "#mul_shift_const", v => v),
        ("8-bit unsigned shift right by a constant", UpTo7, false,
            Op(ILOpCode.Shr, ILOpCode.Shr_un).Where(l => Leaves8Bit(l) && !OpShift.IsSignedShift(l)), "#div_shift_const", v => v),
        ("8-bit signed shift right by a constant", UpTo7, false,
            Op(ILOpCode.Shr).Where(l => Leaves8Bit(l) && OpShift.IsSignedShift(l)), "#sar_shift_const", v => v),

        // 16-bit x << n by a constant 1..15.
        ("16-bit shift left by a constant", UpTo15, false,
            Op(ILOpCode.Shl).Where(Leaves16Bit), "#mul_shift_const", v => v),

        // long >> n by a constant 1..15: an arithmetic shift.
        ("16-bit signed shift right by a constant", UpTo15, false,
            Op(ILOpCode.Shr).Where(l => Leaves16Bit(l) && OpShift.IsSignedShift(l)), "#sar_shift_const", v => v),

        // ulong >> n by a constant 1..15: the same as / 2^n. Shr_un only:
        // a signed long shifts arithmetically (above).
        ("16-bit unsigned shift right by a constant", UpTo15, false,
            Op(ILOpCode.Shr_un).Where(Leaves16Bit), "#div_shift_const", v => v),
    };

    private static readonly Value Constant = new("constant");

    protected override IEnumerable<Rule> Rules => Table.Select(row =>
        new Rule(row.What)
            .Match(row.Widened
                ? new[] { Const(Constant, row.Constant), Widen(), row.Operation }
                : new[] { Const(Constant, row.Constant), row.Operation })
            .Emit(m => Macro(row.Macro, row.Parameter(m.Int(Constant))))
            .SafeInInlinedCode());
}
