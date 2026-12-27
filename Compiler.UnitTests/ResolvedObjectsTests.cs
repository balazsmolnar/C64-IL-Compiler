using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Compiler.UnitTests;

// Object look-ups that are not repeated (Compiler/ResolvedObjects.cs), field
// stores with the object in a variable and `x = x + 1` (DirectOperands), and
// the 16-bit shifts by a constant: compiled, run on the emulator, compared
// with the same C# here.
[TestFixture]
public class ResolvedObjectsTests
{
    static int[] RunAndRead(string source, int count, bool noStaticFrames)
    {
        var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames);
        TopLevelStatementsTests.Run(emulator);
        return Enumerable.Range(0, count).Select(i => (int)emulator.GetMemory(0x0400 + i)).ToArray();
    }

    [Test]
    public void Shifts_Of_16_Bit_Values_By_Every_Constant([Values(0, 1, 2)] int part)
    {
        var all = new[] { 0, 1, -1, 2, -2, 63, 64, 65, -63, -64, -65, 127, 128, 255, 256, -128, -255, -256, 1000, -1000, 12345, -12345, 0x7F80, 32767, -32768, -32767, 0x5555, -21846 };
        var values = all.Skip(part * 10).Take(10).ToArray();    // (the results fit in $0400-$07FF)
        var body = new StringBuilder();
        var expected = new List<int>();
        void Expect(int v) { expected.Add(v & 255); expected.Add((v >> 8) & 255); }
        for (int n = 1; n < 16; n++)
            body.AppendLine($"        long r{n} = v >> {n}; Put((ulong)r{n}); Put(u >> {n}); Put((ulong)(uint)(v >> {n}));");
        foreach (int v in values)
            for (int n = 1; n < 16; n++)
            {
                Expect(v >> n);
                Expect((v & 0xFFFF) >> n);
                Expect((v >> n) & 255);
            }
        var source = $@"using C64Lib;
static class Program
{{
    static ulong out_;
    static void Put(ulong v) {{ C64.FillMemory(0x0400UL + out_, (uint)(v & 0xFF), 1); C64.FillMemory(0x0401UL + out_, (uint)(v >> 8), 1); out_ = out_ + 2; }}
    static void All(long v)
    {{
        ulong u = (ulong)v;
{body}
    }}
    static void Main()
    {{
        out_ = 0;
{string.Join("\n", values.Select(v => $"        All({v});"))}
    }}
}}
";
        Assert.That(expected.Count, Is.LessThan(0x0400));
        foreach (var noStaticFrames in new[] { false, true })
            Assert.That(RunAndRead(source, expected.Count, noStaticFrames), Is.EqualTo(expected));
    }

    // Each line may change the object a variable holds, or tmpPointer, just
    // before the variable is used again.
    const string Program_ = @"using C64Lib;
class Node { public uint A, B; public long W; public Node Next; public uint[] Data; public bool F; }
static class Program
{
    static ulong out_; static Node s_, t_; static uint one_;
    static uint[] arr_; static uint[] other_;
    static void Put(uint v) { C64.FillMemory(0x0400UL + out_, v, 1); out_ = out_ + 1; }
    static void Swap() { Node x = s_; s_ = t_; t_ = x; }
    static uint Touch(Node n) { return n.A; }

    static void Stores(Node p, Node q, uint v)
    {
        p.A = v; p.B = v + 1; p.W = -300; p.F = v > 3;
        q.A = p.A + p.B; q.B = p.B * 2; q.W = p.W - 5; q.F = !p.F;
        p.A = p.A + q.A; p.B = q.B;
        p.Next = q; p.Next.A = p.Next.A + 1; p.A = p.A + 1; q.B = q.B + p.B;
        Put(p.A); Put(p.B); Put((uint)p.W); Put((uint)((ulong)p.W >> 8)); Put(p.F ? 1u : 0u);
        Put(q.A); Put(q.B); Put((uint)q.W); Put((uint)((ulong)q.W >> 8)); Put(q.F ? 1u : 0u);
    }

    static void Reassigned(Node p, Node q)
    {
        p.A = 10; q.A = 20;
        Node n = p; n.B = 1; n = q; n.B = 2; n.A = n.A + 1;
        Put(p.A); Put(p.B); Put(q.A); Put(q.B);
        n = n.Next; n.A = 77; Put(n.A); Put(q.A);
        p = q; p.A = 5; p.B = p.A; Put(q.A); Put(q.B);
    }

    static void Statics()
    {
        s_.A = 1; s_.B = 2; t_.A = 3; t_.B = 4;
        uint x = s_.A; Swap(); x = x * 10 + s_.A; Put(x);
        s_.A = s_.A + s_.B; Put(s_.A); Put(t_.A);
        s_ = t_; s_.B = 9; Put(t_.B); Put(s_.A);
        s_ = new Node(); s_.A = 6; Put(s_.A); Put(t_.A);
        arr_[0] = 5; arr_[1] = arr_[0] + 1; arr_[2] = arr_[1] + arr_[0];
        uint[] keep = arr_; arr_ = other_; arr_[0] = 50; arr_[1] = arr_[0] + keep[2];
        Put(arr_[1]); Put(keep[0]); Put(keep[1]); Put(keep[2]);
    }

    static void Branches(Node p, Node q, uint v)
    {
        p.A = v; q.A = v + 100;
        Node n = p;
        if (v > 3) { n = q; n.B = 8; }
        n.A = n.A + 1; Put(p.A); Put(q.A);
        for (uint i = 0; i < 3; i++) { p.A = p.A + i; q.A = q.A + p.A; p.B = (i == 1 ? p.A : q.A); }
        Put(p.A); Put(q.A); Put(p.B);
        p.A = Touch(q) + p.A; p.W = p.A * 100L; q.W = p.W >> 6; Put(p.A); Put((uint)q.W);
        p.Data[1] = p.A; q.Data[1] = p.Data[1] + 1; p.Data[p.Data[0]] = q.Data[1]; Put(p.Data[1]); Put(q.Data[1]); Put(p.Data[0]); p.Data[0] = 0;
    }

    static void Steps(uint a, int b)
    {
        uint x = a; x = x + 1; Put(x); x = 1 + x; Put(x); x = x - 1; Put(x); x = x + 2; Put(x); x = x - 2; Put(x); x = x + 255; Put(x); x = x + 3; Put(x); x = 1 - x; Put(x);
        a = a + 1; Put(a); a = a - 1; Put(a); one_ = one_ + 1; Put(one_); one_ = one_ - 1; Put(one_); x = a + 1; Put(x); Put(a);
        int y = b; y = y - 1; Put((uint)y); y = y + 2; Put((uint)y); y = y & 7; Put((uint)y); y = y - 1 - b; Put((uint)y);
    }

    static void Main()
    {
        out_ = 0; one_ = 1;
        s_ = new Node(); t_ = new Node(); s_.Next = t_; t_.Next = s_;
        s_.Data = new uint[3]; t_.Data = new uint[3];
        arr_ = new uint[3]; other_ = new uint[3];
        Node p = s_; Node q = t_;
        Stores(p, q, 3); Stores(q, p, 40); Stores(p, p, 7);
        Node r = new Node(); r.Next = p; q.Next = r;
        Reassigned(p, q);
        q.Data = new uint[3]; p.Data = new uint[3];
        Branches(p, q, 2); Branches(p, q, 5); Branches(q, q, 9);
        Statics();
        Steps(7, 3); Steps(255, -1);
        Put(123);
    }
}
";

    // The same program as ordinary C#: uint is a byte, long is 16 bits there.
    static int[] Expected()
    {
        var text = Program_.Replace("using C64Lib;", "").Replace("static class Program", "public static class Program")
            .Replace("C64.FillMemory(0x0400UL + out_, v, 1); out_ = out_ + 1;", "Out.Add(v);").Replace("static ulong out_;", "public static System.Collections.Generic.List<int> Out = new(); static ulong out_;")
            .Replace("static void Main()", "public static void Main()");
        // 8-bit and 16-bit arithmetic: every stored value is cut to its width by a type of that width.
        text = Regex.Replace(text, @"\buint\b", "U8");
        text = Regex.Replace(text, @"\bulong\b", "U16");
        text = Regex.Replace(text, @"\blong\b", "I16");
        text = Regex.Replace(text, @"\bint\b", "I8").Replace("List<I8>", "List<int>");
        text = text.Replace("? 1u : 0u", "? (U8)1 : (U8)0").Replace("100L", "(I16)100");
        string Type(string name, string raw, bool eight, string others) => $@"
public readonly struct {name} {{
    public readonly {raw} V; public {name}(long v) {{ V = unchecked(({raw})v); }}
    public static implicit operator {name}(int v) => new(v);
    public static implicit operator int({name} v) => v.V;
    {others}
    public static {name} operator +({name} a, {name} b) => new(a.V + b.V); public static {name} operator -({name} a, {name} b) => new(a.V - b.V);
    public static {name} operator *({name} a, {name} b) => new(a.V * b.V); public static {name} operator &({name} a, {name} b) => new(a.V & b.V);
    public static {name} operator >>({name} a, int n) => new(a.V >> n); public static {name} operator ++({name} a) => new(a.V + 1);
    public static bool operator <({name} a, {name} b) => a.V < b.V; public static bool operator >({name} a, {name} b) => a.V > b.V;
    public static bool operator ==({name} a, {name} b) => a.V == b.V; public static bool operator !=({name} a, {name} b) => a.V != b.V;
    public override bool Equals(object o) => false; public override int GetHashCode() => 0; }}";
        text = Type("U8", "byte", true, "public static explicit operator U8(U16 v) => new(v.V); public static explicit operator U8(I16 v) => new(v.V); public static explicit operator U8(I8 v) => new(v.V);")
            + Type("U16", "ushort", false, "public static explicit operator U16(I16 v) => new(v.V);") + Type("I16", "short", false, "public static implicit operator I16(U8 v) => new(v.V);") + Type("I8", "sbyte", true, "") + "\n" + text;
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(text);
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator).Select(p => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(p));
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("Expected" + Guid.NewGuid().ToString("N"), new[] { tree }, refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.That(result.Success, Is.True, string.Join("\n", result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
        var program = System.Reflection.Assembly.Load(stream.ToArray()).GetType("Program");
        program.GetMethod("Main").Invoke(null, null);
        return ((List<int>)program.GetField("Out").GetValue(null)).Select(v => v & 255).ToArray();
    }

    [Test]
    public void Objects_That_Change_Between_Uses([Values] bool noStaticFrames)
    {
        var expected = Expected();
        Assert.That(expected.Last(), Is.EqualTo(123));
        Assert.That(RunAndRead(Program_, expected.Length, noStaticFrames), Is.EqualTo(expected));
        if (!noStaticFrames && Environment.GetEnvironmentVariable("C64_RESOLVED_OBJECTS") != "0")
        {
            var asm = string.Concat(Directory.GetFiles(DiagnosticsTests.lastOutDir, "*.asm").Select(File.ReadAllText));
            Assert.That(asm.Contains("; RESOLVED"), Is.True, "the pass ran");
        }
    }

    // Every macro the pass sees through, followed down to its last jsr.
    [Test]
    public void Transparent_Macros_Look_Up_No_Object()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "asm", "helper")))
            folder = folder.Parent;
        var macros = new Dictionary<string, List<string>>();
        foreach (var file in Directory.GetFiles(Path.Combine(folder.FullName, "asm", "helper"), "*.asm"))
        {
            List<string> body = null;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Split(';')[0].Trim();
                var m = Regex.Match(line, @"^(\w+)\s+\.macro");
                if (m.Success)
                    macros[m.Groups[1].Value] = body = new List<string>();
                else if (line.StartsWith(".endm"))
                    body = null;
                else
                    body?.Add(line);
            }
        }
        // Routines that only calculate in zp_param, or count references.
        var harmless = new[] { "Multiply8", "Multiply16", "DecRefCountIfAllocated" };
        var wrong = new List<string>();
        void Follow(string top, string name, HashSet<string> seen)
        {
            if (!seen.Add(name))
                return;
            foreach (var line in macros[name])
            {
                var call = Regex.Match(line, @"\bjsr\s+(\S+)");
                if (call.Success && !harmless.Contains(call.Groups[1].Value) || Regex.IsMatch(line, @"\bst[axy]\s+tmpPointer"))
                    wrong.Add($"{top}: {line}");
                foreach (Match used in Regex.Matches(line, @"#(\w+)"))
                    if (macros.ContainsKey(used.Groups[1].Value))
                        Follow(top, used.Groups[1].Value, seen);
            }
        }
        foreach (var name in ResolvedObjects.Transparent)
            if (macros.ContainsKey(name))
                Follow(name, name, new HashSet<string>());
            else
                wrong.Add(name + ": no such macro");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
    }
}
