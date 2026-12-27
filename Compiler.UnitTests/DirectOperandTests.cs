using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace Compiler.UnitTests;

// DirectOperands: operands used where they are. Every operation is compiled
// with its operands in every kind of place and in every combination, run on
// the emulator, and compared with what the operation should give.
[TestFixture]
public class DirectOperandTests
{
    static readonly string[] Arithmetic = { "+", "-", "*", "&", "|", "^" };
    static readonly string[] Comparisons = { "==", "!=", "<", "<=", ">", ">=" };

    static bool Compare(string op, long a, long b) => op switch
    {
        "==" => a == b, "!=" => a != b, "<" => a < b, "<=" => a <= b, ">" => a > b, _ => a >= b,
    };

    static long Compute(string op, long a, long b) => op switch
    {
        "+" => a + b, "-" => a - b, "*" => a * b, "&" => a & b, "|" => a | b, _ => a ^ b,
    };

    // The places a value can be: the text that reads it. The last ones are
    // computed (they end up on the stack), and leave the value as it is.
    static string Read(string place, string name, long value, bool wide, bool signed) => place switch
    {
        "const" => signed ? $"({(wide ? "long" : "int")})({value})" : $"{value}{(wide ? "UL" : "u")}",
        "static" => name + "S",
        "local" => name + "L",
        "array" => $"{name}A[k]",
        "field" => $"o.{name}F",
        "param" => name + "P",
        _ => signed || wide ? $"Same{(wide ? "W" : "")}({name}S)" : $"(({name}S ^ m) ^ m)",
    };

    // One program per type and operand values: the operations are spread over
    // methods, a few to each, results as a running list in memory.
    static void Check(string type, long a, long b, string[] places)
    {
        bool wide = type is "long" or "ulong", signed = type is "int" or "long";
        long mask = wide ? 0xFFFF : 0xFF;
        var expected = new List<int>();
        var names = new List<string>();
        var methods = new StringBuilder();
        var calls = new StringBuilder();
        int count = 0;
        foreach (var pa in places)
            foreach (var pb in places)
            {
                if (pa == "const" && pb == "const")
                    continue;
                string x = Read(pa, "a", a, wide, signed), y = Read(pb, "b", b, wide, signed);
                methods.AppendLine($"    static void T{count}({type} aP, {type} bP) {{ {type} aL = aP; {type} bL = bP; {type} m = 85; {type} r = 0; uint k = one_; Obj o = obj_; m = ({type})(m + zero_); r = r + aL - aL;");
                foreach (var op in Arithmetic)
                {
                    // to a local, to a static and cut to a byte
                    methods.AppendLine($"        r = {x} {op} {y}; Put((uint)r);{(wide ? " Put((uint)((ulong)r >> 8));" : "")}");
                    methods.AppendLine($"        s_ = {x} {op} {y}; Put((uint)s_); Put((uint)({x} {op} {y}));");
                    long r = Compute(op, a, b) & mask;
                    expected.Add((int)(r & 255));
                    if (wide)
                        expected.Add((int)(r >> 8));
                    expected.Add((int)(r & 255));
                    expected.Add((int)(r & 255));
                    for (int i = 0; i < (wide ? 4 : 3); i++)
                        names.Add($"{type} {pa}:{a} {op} {pb}:{b}");
                }
                methods.AppendLine("    }");
                methods.AppendLine($"    static void C{count}({type} aP, {type} bP) {{ {type} aL = aP; {type} bL = bP; {type} m = 85; uint n = 0; uint k = one_; Obj o = obj_; m = ({type})(m + zero_); bool f;");
                foreach (var op in Comparisons)
                {
                    methods.AppendLine($"        if ({x} {op} {y}) n = 3; else n = 5; Put(n); f = {x} {op} {y}; Put(f ? 7u : 9u); if (!({x} {op} {y})) Put(1); else Put(2);");
                    bool c = Compare(op, a, b);
                    expected.AddRange(new[] { c ? 3 : 5, c ? 7 : 9, c ? 2 : 1 });
                    for (int i = 0; i < 3; i++)
                        names.Add($"{type} {pa}:{a} {op} {pb}:{b} [{i}]");
                }
                methods.AppendLine("    }");
                calls.AppendLine($"        T{count}(aS, bS); C{count}(aS, bS);");
                count++;
            }

        string Lit(long v) => signed ? $"({type})({v})" : $"{v}{(wide ? "UL" : "u")}";
        var source = $@"using C64Lib;
class Obj {{ public {type} aF; public {type} bF; }}
static class Program
{{
    static ulong out_; static uint one_, zero_; static Obj obj_;
    static {type} aS, bS, s_; static {type}[] aA = new {type}[3]; static {type}[] bA = new {type}[3];
    static void Put(uint v) {{ C64.FillMemory(0x0400UL + out_, v, 1); out_ = out_ + 1; }}
    static {type} Same{(wide ? "W" : "")}({type} v) {{ if (one_ == 0) return 0; return v; }}
{methods}
    static void Main()
    {{
        out_ = 0; one_ = 1; zero_ = 0; obj_ = new Obj();
        aS = {Lit(a)}; bS = {Lit(b)}; aA[1] = aS; bA[1] = bS; obj_.aF = aS; obj_.bF = bS;
{calls}
    }}
}}
";
        foreach (var noStaticFrames in new[] { false, true })
        {
            var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames);
            for (int i = 0; i < expected.Count; i++)
                emulator.SetMemory(0x0400 + i, 0xEE);
            TopLevelStatementsTests.Run(emulator);
            var wrong = Enumerable.Range(0, expected.Count).Where(i => emulator.GetMemory(0x0400 + i) != expected[i])
                .Select(i => $"{names[i]} = {emulator.GetMemory(0x0400 + i)}, not {expected[i]}").Distinct().ToList();
            Assert.That(wrong, Is.Empty, $"static frames: {!noStaticFrames}\n" + string.Join("\n", wrong.Take(30)));
        }
    }

    static readonly string[][] PlaceSets =
    {
        new[] { "const", "static", "local", "computed" },
        new[] { "array", "computed", "field" },
        new[] { "param", "field", "static" },
    };

    static IEnumerable<TestCaseData> Cases()
    {
        var values = new (string type, long a, long b)[]
        {
            ("uint", 200, 100), ("uint", 7, 7), ("uint", 3, 255), ("uint", 255, 0), ("uint", 0, 1),
            ("int", 20, -30), ("int", -5, -5), ("int", -1, 6),
            // More than 127 apart: the 8-bit difference overflows.
            ("int", 100, -100), ("int", -100, 100), ("int", -128, 127), ("int", 127, -128), ("int", 127, 127), ("int", -128, 0), ("int", 0, 127), ("int", 3, -127), ("int", -1, 0),
            ("ulong", 1000, 300), ("ulong", 258, 513), ("ulong", 40000, 40000), ("ulong", 0, 65535), ("ulong", 65535, 255), ("ulong", 256, 255),
            ("long", -1000, 300), ("long", 30000, -30000), ("long", -2, -2), ("long", 5, 32767), ("long", -32768, 1),
        };
        for (int i = 0; i < values.Length; i++)
        {
            // Every set of places for each type, spread over its values.
            var (type, a, b) = values[i];
            yield return new TestCaseData(type, a, b, i % 3).SetName($"Operands_{type}_{a}_{b}_{string.Join('_', PlaceSets[i % 3])}");
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void Every_Operation_On_Every_Operand(string type, long a, long b, int places) => Check(type, a, b, PlaceSets[places]);

    [Test]
    public void Nested_Expressions_And_Stores()
    {
        var source = @"using C64Lib;
static class Program
{
    static ulong out_, w_, v_; static uint a_, b_; static long s_;
    static uint[] t_ = { 4, 5, 6 };
    static void Put(uint v) { C64.FillMemory(0x0340UL + out_, v, 1); out_ = out_ + 1; }
    static void Put16(ulong v) { Put((uint)(v & 0xFF)); Put((uint)(v >> 8)); }
    static uint Bump() { a_ = a_ + 1; return a_; }
    static void Main()
    {
        out_ = 0; a_ = 10; b_ = 3; w_ = 250; v_ = 1000;
        Put(100 - (a_ - (b_ + 1)));                 // 94
        Put(a_ - (20 - (b_ * 2 + 1)));              // 253
        Put(a_ + Bump());                           // 10 + 11: read before the call
        Put(a_ - Bump());                           // 11 - 12
        Put(Bump() - a_);                           // 0
        Put(t_[2] - t_[0] + (t_[1] & (a_ - 9)));    // 2 + (5 & 4) = 6
        w_ += 10; Put16(w_);                        // 260
        w_ -= 5; Put16(w_);                         // 255
        w_ += 1; Put16(w_);                         // 256
        w_ -= 1; Put16(w_);                         // 255
        w_ = v_ - (w_ * 2 + 6); Put16(w_);          // 484
        w_ = 2000 - w_ - (v_ >> 1); Put16(w_);      // 1016
        ulong x = w_ + (ulong)b_; x = x + a_; Put16(x);     // 1016 + 3 + 13 = 1032
        Put((uint)(x + v_)); Put((uint)(v_ - x));   // 2032, -32
        s_ = -5; s_ = 3 - s_ * 2; Put16((ulong)s_); // 13
        if (100 - a_ > b_ * 29) Put(1); else Put(0);    // 87 > 87
        if (v_ - 1 < x - 32) Put(1); else Put(0);       // 999 < 1000
        if (5000 > v_ * 4) Put(1); else Put(0);
        uint i = 0; while (i + 1 <= t_[0]) i = i + 1; Put(i);
    }
}
";
        int[] expected = { 94, 253, 21, 255, 0, 6, 4, 1, 255, 0, 0, 1, 255, 0, 228, 1, 248, 3, 8, 4, 2032 & 255, 224, 13, 0, 0, 1, 1, 4 };
        foreach (var noStaticFrames in new[] { false, true })
        {
            var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames);
            TopLevelStatementsTests.Run(emulator);
            Assert.That(Enumerable.Range(0, expected.Length).Select(i => (int)emulator.GetMemory(0x0340 + i)), Is.EqualTo(expected));
        }
    }

    // A byte is 0 to 255 although IL compares it as a signed int.
    [Test]
    public void Bytes_Compare_As_Unsigned()
    {
        var values = new[] { 0, 10, 100, 127, 128, 150, 200, 255 };
        var body = new StringBuilder();
        var expected = new List<int>();
        void Add(string condition, bool result)
        {
            body.AppendLine($"        if ({condition}) Put(1); else Put(0); f = {condition}; Put(f ? 1u : 0u);");
            expected.Add(result ? 1 : 0);
            expected.Add(result ? 1 : 0);
        }
        var calls = new StringBuilder();
        var methods = new StringBuilder();
        foreach (int a in new[] { 0, 10, 150, 255 })
        {
            body.Clear();
            foreach (int b in values)
                foreach (var op in Comparisons)
                {
                    Add($"a {op} {b}", Compare(op, a, b));
                    Add($"{b} {op} t_[{System.Array.IndexOf(new[] { 0, 10, 150, 255 }, a)}]", Compare(op, b, a));
                    if (b is 10 or 200)
                        Add($"a {op} b{b}", Compare(op, a, b));
                }
            Add("(a >> 1) + 100 > 120", (a >> 1) + 100 > 120);
            Add("a - 20 < 0", a - 20 < 0 || a - 20 > 127);  // (an 8-bit int: 150 - 20 and up is negative)
            methods.AppendLine($"    static void T{a}(byte a) {{ bool f; byte b10 = t_[1]; byte b200 = (byte)(b10 * 20);\n{body}    }}");
            calls.AppendLine($"        T{a}(t_[{System.Array.IndexOf(new[] { 0, 10, 150, 255 }, a)}]);");
        }
        var source = $@"using C64Lib;
static class Program
{{
    static ulong out_; static byte[] t_ = {{ 0, 10, 150, 255 }};
    static void Put(uint v) {{ C64.FillMemory(0x0400UL + out_, v, 1); out_ = out_ + 1; }}
{methods}
    static void Main()
    {{
        out_ = 0;
{calls}
    }}
}}
";
        foreach (var noStaticFrames in new[] { false, true })
        {
            var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames);
            TopLevelStatementsTests.Run(emulator);
            var wrong = Enumerable.Range(0, expected.Count).Where(i => emulator.GetMemory(0x0400 + i) != expected[i]).ToList();
            Assert.That(wrong, Is.Empty);
        }
    }

    // Debug-build conditions, which ILMethodBranchIfLessOptimizer and
    // ILMethodBranchIfNotEqualOptimizer make one compare-and-branch.
    [Test]
    public void Debug_Build_Loops_And_Conditions()
    {
        var source = @"using C64Lib;
static class Program
{
    static void Main()
    {
        uint n = 0;
        for (uint i = 0; i < 200; i++) n++;
        C64.FillMemory(0x0400UL, n, 1);
        n = 0;
        for (int i = -100; i < 100; i++) n++;
        C64.FillMemory(0x0401UL, n, 1);
        uint five = n - 195;
        n = 1;
        if (five == 5) n += 2;
        if (five == 6) n += 4;
        C64.FillMemory(0x0402UL, n, 1);
    }
}
";
        DiagnosticsTests.optimization = Microsoft.CodeAnalysis.OptimizationLevel.Debug;
        try
        {
          foreach (var noStaticFrames in new[] { false, true })
          {
            var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames);
            TopLevelStatementsTests.Run(emulator);
            Assert.That(new[] { (int)emulator.GetMemory(0x0400), emulator.GetMemory(0x0401), emulator.GetMemory(0x0402) }, Is.EqualTo(new[] { 200, 200, 3 }));
          }
        }
        finally
        {
            DiagnosticsTests.optimization = Microsoft.CodeAnalysis.OptimizationLevel.Release;
        }
        var asm = string.Concat(System.IO.Directory.GetFiles(DiagnosticsTests.lastOutDir, "*.asm").Select(System.IO.File.ReadAllText));
        foreach (var macro in new[] { "#branch_less_unsigned_const 200", "#branch_less_const 100", "#branch_not_equal_const 5" })
            Assert.That(asm, Does.Contain(macro), "the optimizers ran");
    }
}
