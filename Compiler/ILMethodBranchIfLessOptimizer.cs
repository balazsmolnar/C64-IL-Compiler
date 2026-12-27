using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

// A loop condition in a debug build, the comparison kept in a temporary:
// IL_0032: ldloc.0
// IL_0033: ldc.i4.s 10
// IL_0035: clt
// IL_0037: stloc.1
// IL_0038: ldloc.1
// IL_0039: brtrue.s IL_0021
// All after the first load is one compare-and-branch, when the temporary
// stored is the one loaded and nothing else reads it (the fusion drops its
// store; "bool c = x < 10; if (!c) ...; return c ? ..." keeps it).
class ILMethodBranchIfLessOptimizer : PeepholeOptimizerPass
{
    private static readonly Local Temporary = new("temporary");
    private static readonly Line Compare = new("compare");
    private static readonly Value Constant = new("constant"), Target = new("target");

    protected override IEnumerable<Rule> Rules => new[]
    {
        new Rule("branch if a value is less than a constant")
            .Match(
                Const(Constant),
                Op(ILOpCode.Clt, ILOpCode.Clt_un).As(Compare),
                AnyStloc(Temporary),
                AnyLdloc(Temporary),
                Op(ILOpCode.Brtrue, ILOpCode.Brtrue_s).Param(Target))
            .When(m => m.LoadCount(Temporary) == 1)
            .Emit(m => new Replacement(new OpBranchConst(m[Compare].OpCode == ILOpCode.Clt ? "#branch_less_const" : "#branch_less_unsigned_const"))
                .WithParameter(m[Constant] + ", " + m[Target])),
    };
}
