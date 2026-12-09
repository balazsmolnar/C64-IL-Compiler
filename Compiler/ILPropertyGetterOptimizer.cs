using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

class ILPropertyGettterOptimizer : PeepholeOptimizerPass
{
    private static readonly Line Object = new("object"), Field = new("field");

    private static OpPushFld PushField(Match m) =>
        new(m[Object].RawParameter.ToString(), m[Field].RawParameter.ToString(), m.Is16Bit(Field), m[Field].StackContent.Last() == typeof(float));

    protected override IEnumerable<Rule> Rules => new[]
    {
        // A property getter's body in a debug build:
        // IL_0001: ldarg.0
        // IL_0002: ldfld uint32 Player::x_
        // IL_0007: stloc.0
        // IL_0008: br.s IL_000a
        // IL_000a: ldloc.0
        new Rule("a getter returning a field")
            .Match(Is<OpLdarg>().As(Object), Is<OpLdfld>().As(Field), Is<OpStloc>(), Op(ILOpCode.Br_s), Is<OpLdloc>())
            .Emit(m => PushField(m))
            .SafeInInlinedCode(),

        // this.field. No stack content (left null): IPushFldOperation.
        // IsFloat/Is16BitField is what consumers of a fused field read
        // check instead (see the next rule).
        new Rule("a field of this")
            .Match(Op(ILOpCode.Ldarg_0).As(Object), Is<OpLdfld>().As(Field))
            .Emit(m => new Replacement(PushField(m)).WithStack(null))
            .SafeInInlinedCode(),

        // Generalizes the rule above beyond `this` specifically: any
        // reference held in a local or a parameter (IL guarantees Ldfld's
        // receiver is reference-typed, so no extra type check is needed
        // here) gets the same fusion, via OpPushFldAt (Operands/
        // OperandInline.cs) -- already built for ILMethodInliningPass's
        // own argument substitution, and already strictly no worse than
        // OpPushFld's hardcoded-this macro even at relpos 1 (pushfld8_at's
        // own "ldx localsStack-relpos,y" bakes the offset into the
        // instruction itself, skipping the separate "dey" OpPushFld's
        // macro needs) -- so this rule runs last, only picking up
        // whatever Ldarg_0 the rule above didn't already claim. A field's
        // real reflection Type (not just IsFloat/Is16Bit booleans) is
        // already sitting in the Ldfld's own StackContent (OpLdfld.
        // SetStackContent), which is exactly what OpPushFldAt's
        // constructor wants. Left at null StackContent, as the rule above: IPushFldOperation.IsFloat/
        // Is16BitField (not StackContent) is what every consumer of a
        // fused field read -- ILMethodCachedFieldAccessPass,
        // ILMethodFloatOperandFusionOptimizer, ILMethodIntOperandFusionOptimizer
        // -- already knows to check instead.
        new Rule("a field of a local or a parameter")
            .Match(Either(Is<OpLdloc>(), Is<OpLdloc_s>(), Is<OpLdarg>(), Is<OpLdarg_s>()).As(Object), Is<OpLdfld>().As(Field))
            .Emit(m => new Replacement(new OpPushFldAt(m[Object].RawParameter.ToString(), m[Field].RawParameter.ToString(), m[Field].StackContent.Last()))
                .WithStack(null))
            .SafeInInlinedCode(),
    };
}
