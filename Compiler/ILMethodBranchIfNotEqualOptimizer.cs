using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

// if (x == 0) -- in a debug build Roslyn keeps the comparison in a
// temporary:
// IL_0054: ldloc.0
// IL_0055: ldc.i4.0
// IL_0056: ceq
// IL_0058: stloc.s 7
// IL_005a: ldloc.s 7
// IL_005c: brfalse.s IL_0060
// All after the first load is one compare-and-branch, when the temporary stored is
// the one loaded and nothing else reads it (the fusion drops its store).
class ILMethodBranchIfNotEqualOptimizer : PeepholeOptimizerPass
{
    private static readonly Local Temporary = new("temporary");
    private static readonly Value Constant = new("constant"), Target = new("target");

    protected override IEnumerable<Rule> Rules => new[]
    {
        new Rule("branch unless a value equals a constant")
            .Match(
                Const(Constant),
                Op(ILOpCode.Ceq),
                AnyStloc(Temporary),
                AnyLdloc(Temporary),
                Op(ILOpCode.Brfalse, ILOpCode.Brfalse_s).Param(Target))
            .When(m => m.LoadCount(Temporary) == 1)
            .Emit(m => new Replacement(new OpBranchConst("#branch_not_equal_const"))
                .WithParameter(m[Constant] + ", " + m[Target])),
    };
}
