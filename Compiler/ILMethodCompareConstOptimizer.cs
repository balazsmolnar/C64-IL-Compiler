using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

// A comparison with a constant (`ldc; ceq/cgt/clt`): the constant becomes
// the compare macro's parameter instead of being pushed.
class ILMethodCompareConstOptimizer : PeepholeOptimizerPass
{
    private static readonly (ILOpCode Op, string Macro)[] Ops =
    {
        (ILOpCode.Ceq, "compareEqual_const"),
        (ILOpCode.Cgt, "compareGreater_const"),
        (ILOpCode.Cgt_un, "compareGreater_unsigned_const"),
        (ILOpCode.Clt, "compareLess_const"),
        (ILOpCode.Clt_un, "compareLess_unsigned_const"),
    };

    private static readonly Value Constant = new("constant");

    protected override IEnumerable<Rule> Rules => Ops.Select(o =>
        new Rule($"{o.Op} against a constant")
            .Match(Const(Constant), Op(o.Op))
            .Emit(m => Macro(o.Macro, m[Constant]))
            .SafeInInlinedCode());
}
