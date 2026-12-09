using System;
using System.Collections.Generic;
using System.Linq;

namespace Compiler.Peephole;

// One peephole rule: a run of consecutive IL lines (Match), conditions on
// what they bound (When), and the operation that replaces them (Emit).
//
// Applying it (TryApply) inserts the replacement right after the window and
// marks the window's lines Optimized (ILMethodEmitPass skips those). A
// window is never fused when:
//   * a line other than the first is a branch target (it would be jumped
//     to in the middle of the fused operation: in `x = c ? x + 1 : x - 1`
//     both arms share the final `stloc x`);
//   * a line of the window was inlined from another method, unless the
//     rule says it is safe there (SafeInInlinedCode).
sealed class Rule
{
    private readonly string _name;
    private LinePattern[] _lines = Array.Empty<LinePattern>();
    private readonly List<Func<Match, bool>> _conditions = new();
    private Func<Match, Replacement> _emit;
    private bool _sourceDependent, _safeInInlinedCode;

    // The name says what the rule fuses, for reading and debugging.
    public Rule(string name) => _name = name;

    public Rule Match(params LinePattern[] lines)
    {
        _lines = lines;
        _sourceDependent = lines.SelectMany(l => l.Captures).Any(c => c.SourceDependent);
        CheckInlinedSafety();
        return this;
    }

    // Lets the rule match lines inlined from another method (ILMethodInliningPass
    // marks those with SourceMethod). Off by default: what a rule builds is
    // resolved at emit time against the method being compiled, the caller,
    // so anything it takes from a line as a raw index (a local's VarIndex, a
    // metadata token, a ConvertParameter call on a matched line's operation)
    // would be looked up in the wrong method ("VarIndex hazard",
    // ILMethodInliningPass). Safe only for a rule that reuses resolved values
    // as they are: a line's RawParameter, or the line itself. A rule with a
    // Local or StaticField capture can't be (it throws); a Line capture is
    // not checked, so audit what the rule reads from it before calling this.
    // Forgetting it only loses the fusion in inlined code, never correctness.
    public Rule SafeInInlinedCode()
    {
        _safeInInlinedCode = true;
        CheckInlinedSafety();
        return this;
    }

    private void CheckInlinedSafety()
    {
        if (_safeInInlinedCode && _sourceDependent)
            throw new InvalidOperationException($"Peephole rule '{_name}' captures a source-dependent index and can't be SafeInInlinedCode.");
    }

    // A condition on the whole match. Several are all required.
    public Rule When(Func<Match, bool> condition)
    {
        _conditions.Add(condition);
        return this;
    }

    public Rule Emit(Func<Match, Replacement> emit)
    {
        _emit = emit;
        return this;
    }

    public override string ToString() => _name;

    public bool TryApply(CompilerMethodContext context, List<ILOperation> lines, int i)
    {
        if (i + _lines.Length > lines.Count)
            return false;

        for (int k = 1; k < _lines.Length; k++)
            if (lines[i + k].Label != null)
                return false;

        if (!_safeInInlinedCode)
            for (int k = 0; k < _lines.Length; k++)
                if (lines[i + k].SourceMethod != null)
                    return false;

        var match = new Match(context);
        for (int k = 0; k < _lines.Length; k++)
            if (!_lines[k].TryMatch(match, lines[i + k]))
                return false;

        foreach (var condition in _conditions)
            if (!condition(match))
                return false;

        var replacement = _emit(match);
        var newOperation = new ILOperation { Operation = replacement.Operation };
        newOperation.RawParameter = replacement.HasParameter
            ? replacement.Parameter
            : replacement.Operation.ConvertParameter(context, null);
        newOperation.StackContent = replacement.HasStack
            ? replacement.Stack
            : lines[i + _lines.Length - 1].StackContent;

        lines.Insert(i + _lines.Length, newOperation);
        for (int k = 0; k < _lines.Length; k++)
            lines[i + k].Optimized = true;
        return true;
    }
}
