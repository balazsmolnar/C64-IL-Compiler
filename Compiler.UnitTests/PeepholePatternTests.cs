using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using NUnit.Framework;

namespace Compiler.UnitTests;

// The peephole pattern language (Compiler/Peephole): matching, captures,
// and the window rules Rule.TryApply enforces, on hand-built IL lines.
[TestFixture]
public class PeepholePatternTests
{
    static ILOperation Ldloc(int index) => new() { OpCode = ILOpCode.Ldloc_0, Operation = new OpLdloc(index) };
    static ILOperation Stloc(int index) => new() { OpCode = ILOpCode.Stloc_0, Operation = new OpStloc(index) };
    static ILOperation Ldc1() => new() { OpCode = ILOpCode.Ldc_i4_1, Operation = new OpLdConst(0), RawParameter = 1 };
    static ILOperation Plain(ILOpCode code) => new() { OpCode = code, Operation = new OpArithmetic2("#x") };

    static readonly Local X = new("x");
    static readonly Value C = new("c");

    // x = x + 1 as a statement.
    static Rule Increment() => new Rule("x++")
        .Match(Patterns.Ldloc(X), Patterns.Op(ILOpCode.Ldc_i4_1), Patterns.Op(ILOpCode.Add), Patterns.Stloc(X))
        .Emit(m => Patterns.Macro("#inc", m[X]));

    static List<ILOperation> Lines(params ILOperation[] lines) => new(lines);

    [Test]
    public void MatchReplacesTheWindow()
    {
        var lines = Lines(Ldloc(2), Ldc1(), Plain(ILOpCode.Add), Stloc(2));
        Assert.That(Increment().TryApply(null, lines, 0), Is.True);
        Assert.That(lines.Count, Is.EqualTo(5));
        Assert.That(lines.GetRange(0, 4).TrueForAll(l => l.Optimized), Is.True);
        Assert.That(lines[4].Operation.Command, Is.EqualTo("#inc"));
        Assert.That(lines[4].RawParameter, Is.EqualTo(2));
    }

    [Test]
    public void ACaptureUsedTwiceMustMatchBothTimes()
    {
        // y = x + 1 is not x++.
        var lines = Lines(Ldloc(2), Ldc1(), Plain(ILOpCode.Add), Stloc(3));
        Assert.That(Increment().TryApply(null, lines, 0), Is.False);
        Assert.That(lines.Count, Is.EqualTo(4));
        Assert.That(lines.TrueForAll(l => !l.Optimized), Is.True);
    }

    [Test]
    public void ALabelInsideTheWindowBlocksIt()
    {
        var lines = Lines(Ldloc(2), Ldc1(), Plain(ILOpCode.Add), Stloc(2));
        lines[3].Label = "IL_0010";
        Assert.That(Increment().TryApply(null, lines, 0), Is.False);
    }

    [Test]
    public void ALabelOnTheFirstLineDoesNot()
    {
        var lines = Lines(Ldloc(2), Ldc1(), Plain(ILOpCode.Add), Stloc(2));
        lines[0].Label = "IL_0010";
        Assert.That(Increment().TryApply(null, lines, 0), Is.True);
    }

    [Test]
    public void ASourceDependentRuleSkipsInlinedLines()
    {
        var lines = Lines(Ldloc(2), Ldc1(), Plain(ILOpCode.Add), Stloc(2));
        lines[1].SourceMethod = typeof(PeepholePatternTests).GetMethod(nameof(ASourceDependentRuleSkipsInlinedLines));
        Assert.That(Increment().TryApply(null, lines, 0), Is.False);
    }

    static Rule AddConst() =>
        new Rule("ldc; add").Match(Patterns.Const(C), Patterns.Op(ILOpCode.Add)).Emit(m => Patterns.Macro("#add_const", m[C]));

    static List<ILOperation> InlinedAddConst()
    {
        var lines = Lines(Ldc1(), Plain(ILOpCode.Add));
        lines[0].SourceMethod = typeof(PeepholePatternTests).GetMethod(nameof(InlinedAddConst), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return lines;
    }

    [Test]
    public void InlinedLinesAreSkippedByDefault()
    {
        Assert.That(AddConst().TryApply(null, InlinedAddConst(), 0), Is.False);
    }

    [Test]
    public void ARuleMarkedSafeAppliesToInlinedLines()
    {
        var lines = InlinedAddConst();
        Assert.That(AddConst().SafeInInlinedCode().TryApply(null, lines, 0), Is.True);
        Assert.That(lines[2].RawParameter, Is.EqualTo(1));
    }

    [Test]
    public void ARuleWithALocalCaptureCannotBeMarkedSafe()
    {
        Assert.Throws<System.InvalidOperationException>(() => Increment().SafeInInlinedCode());
    }

    [Test]
    public void EitherBindsThroughTheAlternativeThatMatched()
    {
        var ldlocS = new ILOperation { OpCode = ILOpCode.Ldloc_s, Operation = new OpLdloc_s(), OriginalParameter = 7 };
        var rule = new Rule("any ldloc; stloc same").Match(Patterns.AnyLdloc(X), Patterns.Stloc(X)).Emit(m => Patterns.Macro("#copy", m[X]));
        Assert.That(rule.TryApply(null, Lines(ldlocS, Stloc(7)), 0), Is.True);
        Assert.That(rule.TryApply(null, Lines(ldlocS, Stloc(6)), 0), Is.False);
    }

    [Test]
    public void WhenCanDecline()
    {
        var rule = new Rule("x++ of x 0 only").Match(Patterns.Ldloc(X), Patterns.Op(ILOpCode.Ldc_i4_1), Patterns.Op(ILOpCode.Add), Patterns.Stloc(X))
            .When(m => m[X] == 0)
            .Emit(m => Patterns.Macro("#inc", m[X]));
        Assert.That(rule.TryApply(null, Lines(Ldloc(1), Ldc1(), Plain(ILOpCode.Add), Stloc(1)), 0), Is.False);
        Assert.That(rule.TryApply(null, Lines(Ldloc(0), Ldc1(), Plain(ILOpCode.Add), Stloc(0)), 0), Is.True);
    }

    [Test]
    public void AWindowPastTheEndDoesNotMatch()
    {
        Assert.That(Increment().TryApply(null, Lines(Ldloc(2), Ldc1()), 0), Is.False);
    }
}
