using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;

namespace Compiler;

// x-- in its four shapes: ILMethodIncOptimizer's rules with Sub. Roslyn
// compiles a decrement as "ldc.i4.1; sub" (not "ldc.i4.m1; add"), confirmed
// against Test/ArithmeticTests.cs's TestDecrement's generated asm.
class ILMethodDecOptimizer : PeepholeOptimizerPass
{
    protected override IEnumerable<Rule> Rules =>
        ILMethodIncOptimizer.StepRules("decrement", ILOpCode.Sub, "#dec_var", index => new OpDecVar(index), slot => new OpDecVarZp(slot));
}
