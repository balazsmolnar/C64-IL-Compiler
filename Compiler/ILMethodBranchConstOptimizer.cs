using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

// A comparison branch against a constant: the constant becomes the branch
// macro's immediate operand instead of being pushed.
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

    private static readonly Value Constant = new("constant");
    private static readonly Line Branch = new("branch"), Widened = new("widened");

    protected override IEnumerable<Rule> Rules => new[]
    {
        // x <cc> constant, 8-bit: `ldc; b<cc>.s`.
        new Rule("8-bit compare-and-branch against a constant")
            .Match(Const(Constant), Is<OpShortJump>().Where(l => l.OpCode != ILOpCode.Br_s).As(Branch))
            .Emit(m => new Replacement(new OpBranchConst(m[Branch].Operation.Command + "_const"))
                .WithParameter(m[Constant] + ", " + m[Branch].RawParameter))
            .SafeInInlinedCode(),

        // A 16-bit (long/ulong) value against a constant: Roslyn loads the
        // constant as an int and widens it (`ldc; conv.i8/u8; b<cc>`).
        // Pushing the constant and pulling both operands into zero page
        // cost about 25 bytes more than comparing with immediates
        // (branch_*_const16, asm/helper/branch.asm). The macro gets the
        // constant's 16-bit pattern; conv.i8 and conv.u8 agree on it.
        new Rule("16-bit compare-and-branch against a constant")
            .Match(
                Const(Constant, _ => true),
                Widen().Where(l => !l.Optimized).As(Widened),
                Is<OpJump>().Where(l => CompareBranches.Contains(l.OpCode) && !l.Optimized).As(Branch))
            .When(m =>
            {
                // the other operand, under the widened constant
                var stack = m[Widened].StackContent;
                return stack.Count >= 2 && (stack[^2] == typeof(long) || stack[^2] == typeof(ulong));
            })
            .Emit(m => new Replacement(new OpBranchConst(m[Branch].Operation.Command + "_const16"))
                .WithParameter((m.Int(Constant) & 0xFFFF) + ", " + m[Branch].RawParameter))
            .SafeInInlinedCode(),
    };
}
