using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler;

class ILMethodBranchConstOptimizer : PeepholeOptimizerPass
{
    private static readonly HashSet<ILOpCode> CompareBranches = new()
    {
        ILOpCode.Beq, ILOpCode.Beq_s, ILOpCode.Bne_un, ILOpCode.Bne_un_s,
        ILOpCode.Blt, ILOpCode.Blt_s, ILOpCode.Blt_un, ILOpCode.Blt_un_s,
        ILOpCode.Ble, ILOpCode.Ble_s, ILOpCode.Ble_un, ILOpCode.Ble_un_s,
        ILOpCode.Bgt, ILOpCode.Bgt_s, ILOpCode.Bgt_un, ILOpCode.Bgt_un_s,
        ILOpCode.Bge, ILOpCode.Bge_s, ILOpCode.Bge_un, ILOpCode.Bge_un_s,
    };

    // The original also re-checked "!lines[i].Optimized" as part of its own match
    // condition; that's now handled once, centrally, by PeepholeOptimizerPass for
    // every rule's start position, so it's dropped here as redundant.
    protected override IEnumerable<PeepholeRule> Rules => new[]
    {
        new PeepholeRule(
            (ctx, w) => new OpBranchConst(w[1].Operation.Command + "_const"),
            l => l.Operation is OpLdConst,
            l => l.Operation is OpShortJump && l.OpCode != ILOpCode.Br_s && string.IsNullOrEmpty(l.Label))
            .WithRawParameter((ctx, w) => w[0].RawParameter + ", " + w[1].RawParameter)
            .AllowInlinedWindows(),

        // A 16-bit (long/ulong) value against a constant: Roslyn loads the
        // constant as an int and widens it (`ldc; conv.i8/u8; b<cc>`).
        // Pushing the constant and pulling both operands into zero page
        // cost about 25 bytes more than comparing with immediates
        // (branch_*_const16, asm/helper/branch.asm). The macro gets the
        // constant's 16-bit pattern; conv.i8 and conv.u8 agree on it.
        new PeepholeRule(
            (ctx, w) => new OpBranchConst(w[2].Operation.Command + "_const16"),
            l => l.Operation is OpLdConst && l.RawParameter is int,
            l => l.OpCode is ILOpCode.Conv_i8 or ILOpCode.Conv_u8 && !l.Optimized,
            l => l.Operation is OpJump && CompareBranches.Contains(l.OpCode) && !l.Optimized)
            .WithGuard((ctx, w) =>
            {
                // the other operand, under the widened constant
                var stack = w[1].StackContent;
                return stack.Count >= 2 && (stack[^2] == typeof(long) || stack[^2] == typeof(ulong));
            })
            .WithRawParameter((ctx, w) => ((int)w[0].RawParameter & 0xFFFF) + ", " + w[2].RawParameter)
            .AllowInlinedWindows(),
    };
}
