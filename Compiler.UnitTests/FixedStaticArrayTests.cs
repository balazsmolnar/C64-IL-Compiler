using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Compiler.UnitTests;

// ILFixedStaticArrayPass: static arrays that are only indexed live at a
// fixed address. Every program here runs on the emulator twice, with the
// arrays at fixed addresses and (--no-fixed-arrays) on the heap, starting
// from memory full of garbage, and must leave the same bytes behind.
[TestFixture]
public class FixedStaticArrayTests
{
    const int Out = 0x0340;

    // `members` go into class Program; `main` calls Put(value) for each result.
    static string Wrap(string members, string main) => $@"using C64Lib;
static class Program
{{
    static ulong out_;
    static void Put(uint v) {{ C64.FillMemory(0x0340UL + out_, v, 1); out_ = out_ + 1; }}
    static void Put16(ulong v) {{ Put((uint)(v & 0xFF)); Put((uint)(v >> 8)); }}
{members}
    static void Main()
    {{
        out_ = 0;
{main}
    }}
}}
";

    static byte[] Results(string source, int count, bool noStaticFrames, bool fixedArrays, int runs)
    {
        var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames, fixedArrays ? [] : ["--no-fixed-arrays"]);
        // Whatever the .prg does not load is not zero on a real machine.
        long end = new FileInfo(Path.Combine(Path.GetDirectoryName(DiagnosticsTests.lastOutDir), "program.prg")).Length - 2 + 0x0801;
        for (int a = (int)end; a < 0xd000; a++)
            emulator.SetMemory(a, 0xA5);
        for (int r = 0; r < runs; r++)
            TopLevelStatementsTests.Run(emulator);
        return Enumerable.Range(0, count).Select(i => (byte)emulator.GetMemory(Out + i)).ToArray();
    }

    // Same results in every configuration, and as C# defines them. Two runs:
    // the second (RUN again) starts from what the first left in memory.
    static string Check(string members, string main, params int[] expected)
    {
        var source = Wrap(members, main);
        var bytes = expected.Select(e => (byte)e).ToArray();
        Assert.That(Results(source, bytes.Length, false, false, 1), Is.EqualTo(bytes), "on the heap");
        Assert.That(Results(source, bytes.Length, true, true, 1), Is.EqualTo(bytes), "fixed, without static frames");
        Assert.That(Results(source, bytes.Length, false, true, 2), Is.EqualTo(bytes), "fixed, run twice");
        return File.ReadAllText(Path.Combine(DiagnosticsTests.lastOutDir, "generated.asm"))
            + File.ReadAllText(Path.Combine(DiagnosticsTests.lastOutDir, "Program.asm"));
    }

    static int Fixed(string asm) => int.Parse(Regex.Match(asm, @"Static arrays .*: (\d+) at a fixed address").Groups[1].Value);

    [Test]
    public void Constant_Tables_Are_Used_In_Place()
    {
        var asm = Check(@"
    static readonly uint[] Small = { 3, 1, 4, 1, 5 };
    static readonly ulong[] Wide = { 1000, 2, 40000, 7, 513 };
    static readonly int[] Signed = { -1, -20, 30 };
    static readonly bool[] Flags = { true, false, true };
    static readonly string[] Names = { ""AB"", ""C"", ""DEF"" };
    static uint at_;
", @"
        for (uint i = 0; i < Small.Length; i++) Put(Small[i]);
        for (uint i = 0; i < Wide.Length; i++) Put16(Wide[i]);
        Put(Small[4]); Put16(Wide[2]);
        int s = 0;
        for (int i = 0; i < Signed.Length; i++) s += Signed[i];
        Put((uint)s);
        at_ = 2;
        Put(Flags[at_] ? 9u : 8u); Put(Flags[at_ - 1] ? 9u : 8u);
        Put((uint)Names[at_].Length); Put((uint)Names[1].Length);
        string n = Names[at_ - 2];
        Put(n == ""AB"" ? 1u : 0u);
", 3, 1, 4, 1, 5, 0xE8, 3, 2, 0, 0x40, 0x9C, 7, 0, 1, 2, 5, 0x40, 0x9C, 9, 9, 8, 3, 1, 1);
        Assert.That(Fixed(asm), Is.EqualTo(5), asm);
        Assert.That(asm, Does.Not.Match(@"field_[A-Z]\w* = StaticData").And.Not.Contain("#fixed_array_c"), "constant tables, used in place");
        Assert.That(asm, Does.Not.Contain("resolveObjPtr").And.Not.Contain("#newArr"), "no handle left");
    }

    [Test]
    public void Written_Tables_Start_From_Their_Initial_Values_On_Every_Run()
    {
        var asm = Check("static uint[] t_ = { 1, 2, 3, 4 }; static ulong[] w_ = { 300, 400 };", @"
        t_[1] += 10; t_[3]++; uint k = 2; t_[k] -= 1; t_[k + 1] = t_[k] + t_[0];
        w_[1] += 1000; w_[k - 2] = w_[1] + 1;
        for (uint i = 0; i < 4; i++) Put(t_[i]);
        Put16(w_[0]); Put16(w_[1]);
", 1, 12, 2, 3, 0x79, 5, 0x78, 5);
        Assert.That(Fixed(asm), Is.EqualTo(2), asm);
        Assert.That(asm, Does.Contain("#fixed_array_copy"));
    }

    [Test]
    public void Zeroed_Buffers_Are_Clear_However_Large_They_Are_Together()
    {
        // 250 + 200 + 254 + 1 bytes: cleared by the paged loop.
        var asm = Check(@"
    static uint[] a_ = new uint[250]; static uint[] b_ = new uint[200]; static ulong[] c_ = new ulong[127]; static uint[] d_ = new uint[1];
", @"
        uint bad = 0;
        for (uint i = 0; i < 250; i++) if (a_[i] != 0) bad++;
        for (uint i = 0; i < 200; i++) if (b_[i] != 0) bad++;
        for (uint i = 0; i < 127; i++) if (c_[i] != 0) bad++;
        if (d_[0] != 0) bad++;
        Put(bad);
        for (uint i = 0; i < 250; i++) a_[i] = i;
        for (uint i = 0; i < 200; i++) b_[i] = 200 - i;
        for (uint i = 0; i < 127; i++) c_[i] = (ulong)i * 256 + 1;
        d_[0] = 77;
        Put(a_[0]); Put(a_[249]); Put(b_[0]); Put(b_[199]); Put16(c_[0]); Put16(c_[126]); Put(d_[0]);
", 0, 0, 249, 200, 1, 1, 0, 1, 126, 77);
        Assert.That(Fixed(asm), Is.EqualTo(4), asm);
        Assert.That(asm, Does.Contain("Program_field_d_ = StaticData + 704"));
    }

    [Test]
    public void A_New_Array_In_A_Method_Starts_Over_Each_Time()
    {
        var asm = Check(@"
    static uint[] z_; static uint[] v_; static uint[] two_;
    static void Reset() { z_ = new uint[5]; v_ = new uint[] { 7, 8, 9 }; }
    static void One() { two_ = new uint[] { 1, 1 }; }
    static void Two() { two_ = new uint[] { 2, 3 }; }
", @"
        for (uint i = 0; i < 3; i++)
        {
            Reset();
            Put(z_[4]); Put(v_[2]);
            z_[4] = 5; v_[2] = 6;
            Put(z_[4]); Put(v_[2]);
        }
        One(); Put(two_[1]); Two(); Put(two_[1]); Put(two_[0]); One(); Put(two_[0]);
", 0, 9, 5, 6, 0, 9, 5, 6, 0, 9, 5, 6, 1, 3, 2, 1);
        Assert.That(Fixed(asm), Is.EqualTo(3), asm);
        Assert.That(asm, Does.Contain("#fixed_array_clear"));
    }

    [Test]
    public void An_Array_Created_In_A_Static_Constructor_Loop_Is_Cleared_Each_Time()
    {
        Check(@"
    static uint[] a_; static uint sum_;
    static Program() { for (uint i = 0; i < 3; i++) { a_ = new uint[4]; sum_ += a_[2]; a_[2] = 9; } }
", "Put(a_[2]); Put(sum_); sum_ = 0;", 9, 0);
    }

    [Test]
    public void Any_Index_And_Value_Expression()
    {
        var asm = Check(@"
    static uint[] a_ = new uint[10]; static ulong[] w_ = new ulong[10];
    static uint n_;
    static uint Next() { n_ = n_ + 1; return n_; }
    static uint Read(uint i) => a_[i];
    static uint Pick(bool b, uint x) => a_[b ? x : x + 1];
", @"
        n_ = 0;
        a_[Next()] = Next();                    // a[1] = 2
        a_[Next()] += Next() * 2;               // a[3] = 8
        a_[a_[1]] = a_[a_[1] + 1] + 1;          // a[2] = 9
        a_[4] = a_[3] += a_[2] += 1;            // nested: a[2] = 10, a[3] = 18, a[4] = 18
        uint i = 5;
        a_[i++] = i; a_[i] = i--;               // a[5] = 6, a[6] = 6
        w_[Next()] = (ulong)a_[4] * 1000;       // w[5]
        w_[i] += w_[a_[5] - 1];                 // w[5] doubled
        w_[a_[1]] = w_[i] + 1;                  // w[2]
        a_[9] = n_ > 3 ? a_[1] : a_[2];
        if (a_[3] == 18) Put(1); if (w_[5] > 35999) Put(2); if (a_[1] < a_[2]) Put(3);
        for (uint k = 0; k < 10; k++) Put(a_[k]);
        Put16(w_[5]); Put16(w_[2]);
        Put(Read(4)); Put(Read(6)); Put(Pick(true, 1)); Put(Pick(false, 1));
        a_[i] ^= 0xFF; Put(a_[5]--); Put(--a_[5]);
        ulong total = 0;
        foreach (uint idx in new uint[] { 2, 5 }) total += w_[idx];
        Put16(total);
", 1, 2, 3, 0, 2, 10, 18, 18, 6, 6, 0, 0, 2, 0xA0, 0x8C, 0xA1, 0x8C, 18, 6, 2, 10, 249, 247, 0x41, 0x19);
        Assert.That(Fixed(asm), Is.EqualTo(2), asm);
    }

    // The index of a store computed from an array element or from a variable:
    // ILMethodStaticArrayAccessOptimizer once took its first part for all of it.
    [TestCase("a_[1] = 2; a_[a_[1]] = 6; Put(a_[2]); Put(a_[1]);", 6, 2)]
    [TestCase("a_[1] = 2; a_[a_[1]] = a_[a_[1] + 1] + 1; Put(a_[2]); Put(a_[1]);", 1, 2)]
    [TestCase("n_ = 3; a_[n_ + 1] = 6; Put(a_[4]); Put(a_[3]);", 6, 0)]
    [TestCase("n_ = 3; a_[n_ * 2 - 1] = a_[n_] + 6; Put(a_[5]); Put(a_[3]);", 6, 0)]
    [TestCase("n_ = 3; a_[n_ & 1] = 6; Put(a_[1]); Put(a_[3]);", 6, 0)]
    public void A_Computed_Store_Index(string main, int first, int second) =>
        Check("static uint[] a_ = new uint[10]; static uint n_;", main, first, second);

    [Test]
    public void An_Array_Of_Another_Class_And_From_Inlined_Methods()
    {
        var source = @"using C64Lib;
static class Table
{
    public static readonly uint[] Values = { 5, 6, 7 };
    public static uint[] Live = new uint[3];
    public static uint Get(uint i) { return Live[i] + Values[i]; }
    public static void Set(uint i, uint v) { Live[i] = v; }
    public static uint Count() { return (uint)Values.Length; }
}
static class Program
{
    static void Main()
    {
        Table.Set(1, 30);
        uint i = 2;
        Table.Live[i] = Table.Count();
        C64.FillMemory(0x0340UL, Table.Get(1), 1);
        C64.FillMemory(0x0341UL, Table.Get(i), 1);
    }
}
";
        foreach (var noStaticFrames in new[] { false, true })
            foreach (var fixedArrays in new[] { false, true })
                Assert.That(Results(source, 2, noStaticFrames, fixedArrays, 2), Is.EqualTo(new byte[] { 36, 10 }));
    }

    // Each of these needs a real array object: the field stays a handle.
    [TestCase("static uint[] a_ = new uint[3];", "if (a_ != null) a_[1] = 4; Put(a_[1]);", 4, TestName = "Compared_With_Null")]
    [TestCase("static uint[] a_ = new uint[3];", "uint[] b = a_; b[1] = 4; b[2] = 5; Put(a_[1]);", 4, TestName = "Copied_To_A_Local")]
    [TestCase("static uint[] a_ = new uint[3]; static uint[] b_;", "b_ = a_; b_[1] = 4; Put(a_[1]);", 4, TestName = "Copied_To_A_Field")]
    [TestCase("static uint[] a_ = new uint[3]; static void Set(uint[] x) { x[1] = 4; }", "Set(a_); Put(a_[1]);", 4, TestName = "Passed_On")]
    [TestCase("static uint[] a_ = new uint[3]; static uint[] Get() => a_;", "Get()[1] = 4; Put(a_[1]);", 4, TestName = "Returned")]
    [TestCase("static uint[] a_ = new uint[3];", "a_ = new uint[5]; Put((uint)a_.Length);", 5, TestName = "Different_Lengths")]
    [TestCase("static uint[] a_; static uint n_ = 3;", "a_ = new uint[n_]; a_[1] = 4; Put(a_[1]);", 4, TestName = "Length_Not_Constant")]
    [TestCase("static uint[] a_ = { 1, 2 }; static uint[] b_ = { 3, 4 }; static bool f_ = true;", "f_ = !f_; Put((f_ ? a_ : b_)[1] & 2);", 0, TestName = "Chosen_Between_Two")]
    [TestCase("static uint[] a_ = new uint[3];", "a_[1] = 4; Put(a_[1]); a_ = null;", 4, TestName = "Set_To_Null")]
    public void Other_Uses_Keep_The_Array_On_The_Heap(string members, string main, int expected)
    {
        var source = Wrap(members, main);
        foreach (var fixedArrays in new[] { false, true })
            Assert.That(Results(source, 1, false, fixedArrays, 1), Is.EqualTo(new[] { (byte)expected }));
        Assert.That(Fixed(File.ReadAllText(Path.Combine(DiagnosticsTests.lastOutDir, "generated.asm"))), Is.EqualTo(0));
    }

    [Test]
    public void Heap_Objects_And_Garbage_Collection_Are_Unaffected()
    {
        // (Run once: a heap array's field still holds the first run's handle
        // when the program is RUN again.)
        var source = Wrap(@"
    static uint[] fix_ = new uint[6]; static uint[] heap_;
    static uint Sum(uint[] x) { uint s = 0; for (uint i = 0; i < 4; i++) s += x[i]; return s; }
", @"
        for (uint r = 0; r < 5; r++)
        {
            heap_ = new uint[4];
            for (uint i = 0; i < 4; i++) { heap_[i] = r + i; fix_[i] = fix_[i] + heap_[i]; }
            System.GC.Collect();
        }
        Put(Sum(heap_)); Put(fix_[0]); Put(fix_[3]); Put(fix_[5]);
");
        foreach (var fixedArrays in new[] { false, true })
            Assert.That(Results(source, 4, false, fixedArrays, 1), Is.EqualTo(new byte[] { 22, 10, 25, 0 }));
    }

    [Test]
    public void A_Program_Without_Static_Arrays_Pays_Nothing()
    {
        var source = Wrap("", "Put(3);");
        TopLevelStatementsTests.AssembleAndLoad(source, false);
        var with = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(DiagnosticsTests.lastOutDir), "program.prg"));
        TopLevelStatementsTests.AssembleAndLoad(source, false, "--no-fixed-arrays");
        var without = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(DiagnosticsTests.lastOutDir), "program.prg"));
        Assert.That(with, Is.EqualTo(without));
    }
}
