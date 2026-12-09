using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler.Peephole;

// A small pattern language for peephole rules: a rule reads as the IL it
// matches, one LinePattern a line, and names what it needs from the lines
// with captures instead of indexing into the window. A capture used twice
// means "the same value both times".
//
//     var x = new Local("x");
//     new Rule("x++ as a statement")
//         .Match(Ldloc(x), Op(ILOpCode.Ldc_i4_1), Op(ILOpCode.Add), Stloc(x))
//         .Emit(m => new OpIncVar(m[x]));
//
// See Rule for how a match is applied.

// A named slot a pattern fills in. The name is for reading only.
abstract class Capture
{
    public string Name { get; }
    protected Capture(string name) => Name = name;

    // Whether the captured value means something only against the method
    // the line came from (a local's index, a metadata token): a rule with
    // such a capture can't be Rule.SafeInInlinedCode. Resolved values (a
    // line's RawParameter, or the line itself) were computed against the
    // callee's own context by the inlining pass's callee-isolated pre-pass,
    // and localsStack addressing is relative to the runtime stack pointer
    // either way, so reusing them in inlined code is fine.
    public abstract bool SourceDependent { get; }

    public override string ToString() => Name;
}

// A local variable's index, as the IL names it.
sealed class Local : Capture
{
    public Local(string name) : base(name) { }
    public override bool SourceDependent => true;
}

// A static field's metadata token.
sealed class StaticField : Capture
{
    public StaticField(string name) : base(name) { }
    public override bool SourceDependent => true;
}

// A line's already resolved operand (its RawParameter): a constant's value,
// a parameter's or a field's position. The same wherever the line came from.
sealed class Value : Capture
{
    public Value(string name) : base(name) { }
    public override bool SourceDependent => false;
}

// A matched line itself, for what no other capture says (its width, its
// stack).
sealed class Line : Capture
{
    public Line(string name) : base(name) { }
    public override bool SourceDependent => false;
}

// What one line must be. Built by the functions in Patterns.
sealed class LinePattern
{
    private readonly Func<ILOperation, bool> _accepts;
    private readonly (Capture Capture, Func<ILOperation, object> Value)[] _binds;
    private readonly LinePattern[] _alternatives;      // Either's

    private LinePattern(Func<ILOperation, bool> accepts, (Capture, Func<ILOperation, object>)[] binds, LinePattern[] alternatives)
    {
        _accepts = accepts;
        _binds = binds;
        _alternatives = alternatives;
    }

    internal LinePattern(Func<ILOperation, bool> accepts) : this(accepts, Array.Empty<(Capture, Func<ILOperation, object>)>(), null) { }

    internal static LinePattern Either(LinePattern[] alternatives) =>
        new(l => alternatives.Any(a => a.Accepts(l)), Array.Empty<(Capture, Func<ILOperation, object>)>(), alternatives);

    // The same pattern, also binding capture to value(line).
    internal LinePattern Binding(Capture capture, Func<ILOperation, object> value) =>
        new(_accepts, _binds.Append((capture, value)).ToArray(), _alternatives);

    // Only lines that also pass this.
    public LinePattern Where(Func<ILOperation, bool> condition) =>
        new(l => _accepts(l) && condition(l), _binds, _alternatives);

    // Names the line, for the rule's When and Emit.
    public LinePattern As(Line line) => Binding(line, l => l);

    // Binds the line's resolved operand (RawParameter): a branch's target,
    // a parameter's position.
    public LinePattern Param(Value value) => Binding(value, l => l.RawParameter);

    internal IEnumerable<Capture> Captures =>
        _binds.Select(b => b.Capture).Concat(_alternatives?.SelectMany(a => a.Captures) ?? Enumerable.Empty<Capture>());

    private bool Accepts(ILOperation line) => _accepts(line);

    // Accepts the line and binds its captures: false when it is not
    // accepted, or a capture is already bound to something else.
    internal bool TryMatch(Match match, ILOperation line)
    {
        if (!_accepts(line))
            return false;
        if (_alternatives != null && !_alternatives.First(a => a.Accepts(line)).TryMatch(match, line))
            return false;
        foreach (var (capture, value) in _binds)
            if (!match.Bind(capture, value(line), line))
                return false;
        return true;
    }
}

// The values a match bound, for a rule's When and Emit.
sealed class Match
{
    private readonly Dictionary<Capture, (object Value, ILOperation Line)> _bound = new();

    public CompilerMethodContext Context { get; }

    internal Match(CompilerMethodContext context) => Context = context;

    internal bool Bind(Capture capture, object value, ILOperation line)
    {
        if (_bound.TryGetValue(capture, out var existing))
            return Equals(existing.Value, value);
        _bound[capture] = (value, line);
        return true;
    }

    public int this[Local local] => (int)_bound[local].Value;
    public int this[StaticField field] => (int)_bound[field].Value;
    public object this[Value value] => _bound[value].Value;
    public ILOperation this[Line line] => _bound[line].Line;

    // A constant capture's value as an int.
    public int Int(Value value) => (int)_bound[value].Value;

    // The line that first bound a capture.
    public ILOperation LineOf(Capture capture) => _bound[capture].Line;

    // The zero-page slot a local was promoted to (ILMethodPromoteLocalsPass),
    // or null.
    public string Promoted(Local local) => Context.PromotedLocalSlot(LineOf(local).SourceMethod, this[local]);

    // How many lines of the method being compiled load the local (its own
    // lines only: an inlined line's index belongs to another method).
    // ldloca.s is an OpLdloc_s too, so taking its address counts.
    public int LoadCount(Local local)
    {
        int index = this[local];
        return Context.Lines.Count(l => l.SourceMethod == null && l.Operation switch
        {
            OpLdloc ldloc => ldloc.VarIndex == index,
            OpLdloc_s => System.Convert.ToInt32(l.OriginalParameter) == index,
            _ => false,
        });
    }

    // Whether the line's value is 16 bits wide.
    public bool Is16Bit(Line line) => this[line].Operation.Is16Bit(Context, this[line]);
    public bool Is16Bit(Local local) => LineOf(local).Operation.Is16Bit(Context, LineOf(local));
}

// What a rule puts in place of its window: an operation, and optionally the
// line's RawParameter (default: the operation's ConvertParameter) and its
// stack content (default: the window's last line's).
sealed class Replacement
{
    public OpBase Operation { get; }
    public bool HasParameter { get; private init; }
    public object Parameter { get; private init; }
    public bool HasStack { get; private init; }
    public List<Type> Stack { get; private init; }

    public Replacement(OpBase operation) => Operation = operation;

    public static implicit operator Replacement(OpBase operation) => new(operation);

    public Replacement WithParameter(object parameter) =>
        new(Operation) { HasParameter = true, Parameter = parameter, HasStack = HasStack, Stack = Stack };

    public Replacement WithStack(List<Type> stack) =>
        new(Operation) { HasParameter = HasParameter, Parameter = Parameter, HasStack = true, Stack = stack };
}

// The line patterns, captures' helpers and the common replacements:
// `using static Compiler.Peephole.Patterns;`.
static class Patterns
{
    // A line with one of these opcodes.
    public static LinePattern Op(params ILOpCode[] codes) => new(l => codes.Contains(l.OpCode));

    // A line whose operation is a T.
    public static LinePattern Is<T>() where T : OpBase => new(l => l.Operation is T);

    // Any line (narrowed with Where).
    public static LinePattern AnyLine() => new(_ => true);

    // One of several patterns.
    public static LinePattern Either(params LinePattern[] alternatives) => LinePattern.Either(alternatives);

    // ldloc.0..3 / ldloc (OpLdloc), and stloc the same.
    public static LinePattern Ldloc(Local x) => Is<OpLdloc>().Binding(x, l => ((OpLdloc)l.Operation).VarIndex);
    public static LinePattern Stloc(Local x) => Is<OpStloc>().Binding(x, l => ((OpStloc)l.Operation).VarIndex);

    // Every form of ldloc / stloc, ldloc.s and stloc.s included.
    public static LinePattern AnyLdloc(Local x) => Either(Ldloc(x), Is<OpLdloc_s>().Binding(x, l => (int)l.OriginalParameter));
    public static LinePattern AnyStloc(Local x) => Either(Stloc(x), Is<OpStloc_s>().Binding(x, l => (int)l.OriginalParameter));

    // A constant (its value in c); with a condition, an int constant that
    // passes it.
    public static LinePattern Const(Value c, Func<int, bool> condition = null) =>
        (condition == null
            ? Is<OpLdConst>()
            : Is<OpLdConst>().Where(l => l.RawParameter is int v && condition(v)))
        .Binding(c, l => l.RawParameter);

    // An instance field's load and store: c is its position.
    public static LinePattern Ldfld(Value f) => Is<OpLdfld>().Binding(f, l => l.RawParameter);
    public static LinePattern Stfld(Value f) => Is<OpStfld>().Binding(f, l => l.RawParameter);

    // ldarg (OpLdarg): p is its position.
    public static LinePattern Ldarg(Value p) => Is<OpLdarg>().Binding(p, l => l.RawParameter);

    // A static field's load and store: f is its token.
    public static LinePattern Ldsfld(StaticField f) => Op(ILOpCode.Ldsfld).Binding(f, l => (int)l.OriginalParameter);
    public static LinePattern Stsfld(StaticField f) => Op(ILOpCode.Stsfld).Binding(f, l => (int)l.OriginalParameter);

    // Widening an int to a long (what Roslyn puts before 16-bit arithmetic
    // with an int constant).
    public static LinePattern Widen() => Op(ILOpCode.Conv_i8, ILOpCode.Conv_u8);

    // The value a line leaves on top of the stack is 8 / 16 bits wide
    // (a string reference counts as neither).
    public static bool Leaves8Bit(ILOperation l) =>
        l.StackContent != null && l.StackContent.Count > 0 && l.StackContent[^1].GetStorageBytes() == 1;

    public static bool Leaves16Bit(ILOperation l) =>
        l.StackContent != null && l.StackContent.Count > 0 && l.StackContent[^1].GetStorageBytes() == 2 && l.StackContent[^1] != typeof(string);

    // An asm macro taking a stack operand and a compile-time parameter.
    public static Replacement Macro(string macro, object parameter) => new Replacement(new OpArithmetic2(macro)).WithParameter(parameter);
}
