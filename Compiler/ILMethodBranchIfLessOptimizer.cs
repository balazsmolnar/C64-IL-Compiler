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
// All of it is one compare-and-branch on the local, when the temporary
// stored is the one loaded and nothing else reads it (the fusion drops its
// store; "bool c = x < 10; if (!c) ...; return c ? ..." keeps it).
class ILMethodBranchIfLessOptimizer : PeepholeOptimizerPass
{
    private static readonly Local X = new("x"), Temporary = new("temporary");
    private static readonly Value Constant = new("constant"), Target = new("target");

    protected override IEnumerable<Rule> Rules => new[]
    {
        new Rule("branch if a local is less than a constant")
            .Match(
                Ldloc(X),
                Const(Constant),
                Op(ILOpCode.Clt, ILOpCode.Clt_un),
                Stloc(Temporary),
                Ldloc(Temporary),
                Op(ILOpCode.Brtrue, ILOpCode.Brtrue_s).Param(Target))
            .When(m => m.LoadCount(Temporary) == 1)
            .Emit(m => new OpBranchIfVarLess(m[X], m.Int(Constant), (string)m[Target])),
    };
}
