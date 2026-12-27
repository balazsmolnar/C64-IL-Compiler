using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace Compiler.UnitTests;

// A program that ended and is RUN again without loading it anew starts from
// the same state: static fields are cleared (ILTypeStaticFieldInitPass).
// And the 16-bit multiply (Multiply16, asm/helper/division.asm).
[TestFixture]
public class RunAgainTests
{
    const string Source = @"using C64Lib;
class Node { public uint A; public Node Next; }
static class Program
{
    static ulong out_; static uint count_; static float f_; static long big_; static bool set_;
    static Node head_; static Node other_ = new Node(); static uint[] kept_; static uint[] passed_;
    static uint[] fixed_ = new uint[4]; static uint start_ = 7;
    static void Put(uint v) { C64.FillMemory(0x0400UL + out_, v, 1); out_ = out_ + 1; }
    static uint Sum(uint[] a) { uint s = 0; for (int i = 0; i < a.Length; i++) s += a[i]; return s; }
    static void Main()
    {
        Put(count_); Put(head_ == null ? 1u : 0u); Put(kept_ == null ? 1u : 0u); Put(set_ ? 1u : 0u);
        Put((uint)big_); Put((uint)(int)f_); Put(start_); Put(fixed_[2]); Put(other_.A);
        kept_ = new uint[] { 1, 2, 3 };
        passed_ = new uint[5]; passed_[4] = 9;
        for (uint i = 0; i < 5; i++) { Node n = new Node(); n.A = i; n.Next = head_; head_ = n; }
        Node w = head_; while (w != null) { Put(w.A); w = w.Next; }
        Put(Sum(kept_)); Put(Sum(passed_)); kept_[1] = 50; Put(Sum(kept_)); Put(Sum(passed_));
        count_ = count_ + 3; f_ = 5.0f; big_ = -300; set_ = true; start_ = 99; fixed_[2] = 8; other_.A = 4; other_ = head_;
        Put(count_); Put(fixed_[2]); Put(other_.A);
    }
}
";

    [Test]
    public void A_Second_Run_Gives_The_Same_Results([Values(false, true)] bool noStaticFrames, [Values(false, true)] bool noFixedArrays)
    {
        var expected = new[] { 0, 1, 1, 0, 0, 0, 7, 0, 0, 4, 3, 2, 1, 0, 6, 9, 54, 9, 3, 8, 4 };
        var emulator = TopLevelStatementsTests.AssembleAndLoad(Source, noStaticFrames, noFixedArrays ? new[] { "--no-fixed-arrays" } : new string[0]);
        for (int run = 1; run <= 3; run++)
        {
            for (int i = 0; i < expected.Length; i++)
                emulator.SetMemory(0x0400 + i, 0xAA);
            TopLevelStatementsTests.Run(emulator);
            Assert.That(Enumerable.Range(0, expected.Length).Select(i => (int)emulator.GetMemory(0x0400 + i)), Is.EqualTo(expected), $"run {run}");
        }
    }

    [Test]
    public void Multiply_16_Bit([Values(0, 1, 2)] int part)
    {
        var values = new[] { 0, 1, 2, 3, 127, 128, 255, 256, 257, 512, 0x1234, 0x7FFF, 0x8000, 0x8001, 0xABCD, 0xFE00, 0xFF00, 0xFF01, 0xFF80, 0xFFFE, 0xFFFF };
        var body = new StringBuilder();
        var expected = new List<int>();
        foreach (int a in values.Skip(part * 7).Take(7))
            foreach (int b in values)
            {
                body.AppendLine($"        Put(M({a}UL, {b}UL));");
                expected.Add(a * b & 255);
                expected.Add((a * b >> 8) & 255);
            }
        var source = $@"using C64Lib;
static class Program
{{
    static ulong out_;
    static ulong M(ulong a, ulong b) {{ return a * b; }}
    static void Put(ulong v) {{ C64.FillMemory(0x0400UL + out_, (uint)(v & 0xFF), 1); C64.FillMemory(0x0401UL + out_, (uint)(v >> 8), 1); out_ = out_ + 2; }}
    static void Main()
    {{
{body}
    }}
}}
";
        var emulator = TopLevelStatementsTests.AssembleAndLoad(source, false);
        TopLevelStatementsTests.Run(emulator);
        Assert.That(Enumerable.Range(0, expected.Count).Select(i => (int)emulator.GetMemory(0x0400 + i)), Is.EqualTo(expected));
    }
}
