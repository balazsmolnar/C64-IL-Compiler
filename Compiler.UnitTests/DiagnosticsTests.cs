using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace Compiler.UnitTests;

// What the compiler says when a C# program uses something it can't compile.
// Each test compiles a small C# snippet with Roslyn (to a real assembly and
// PDB), runs the real compiler driver on it, and checks the diagnostics: a
// stable code, a plain-language message, a hint, and the C# source line.
// Host-side only -- nothing is assembled or run on the emulator here.
[TestFixture]
public class DiagnosticsTests
{
    static int counter;

    // The asm folder of the last CompileProgram call.
    internal static string lastOutDir;

    // How the C# compiler builds the snippets (set it back after a change).
    internal static OptimizationLevel optimization = OptimizationLevel.Release;

    // Compiles `source` (which may use C64Lib) and runs the C64 compiler on it.
    // Returns the exit code and everything the compiler printed.
    // Extra arguments go to the compiler (e.g. --no-static-frames).
    internal static (int exitCode, string output) CompileProgram(string source, params string[] extraArgs)
    {
        var dir = Path.Combine(Path.GetTempPath(), "c64_diag_tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var name = "DiagSnippet" + ++counter;
        var dll = Path.Combine(dir, name + ".dll");
        var pdb = Path.Combine(dir, name + ".pdb");

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(Path.Combine(AppContext.BaseDirectory, "C64Lib.dll")))
            .ToList();
        var tree = CSharpSyntaxTree.ParseText(source, path: Path.Combine(dir, "snippet.cs"), encoding: System.Text.Encoding.UTF8);
        var compilation = CSharpCompilation.Create(name, new[] { tree }, references,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, optimizationLevel: optimization, allowUnsafe: false));

        using (var dllStream = File.Create(dll))
        using (var pdbStream = File.Create(pdb))
        {
            var emit = compilation.Emit(dllStream, pdbStream, options: new Microsoft.CodeAnalysis.Emit.EmitOptions(debugInformationFormat: Microsoft.CodeAnalysis.Emit.DebugInformationFormat.PortablePdb));
            Assert.That(emit.Success, Is.True, "the test's own C# does not compile:\n" + string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        }

        var outDir = Path.Combine(dir, "asm");
        Directory.CreateDirectory(outDir);
        lastOutDir = outDir;
        var errors = new StringWriter();
        var exit = Program.Run(new[] { dll, outDir, Path.Combine(dir, "entry.asm"), "program" }.Concat(extraArgs).ToArray(), errors);
        return (exit, errors.ToString());
    }

    // The snippet is wrapped in a class with a Main; `Body` is the body of a
    // static uint Run() called from it. Types goes before the class.
    static string Wrap(string types, string body) => $@"using C64Lib;
{types}
class Program
{{
    static void Main()
    {{
        uint r = Run();
        C64.FillMemory(0x0900UL, r, 2);
    }}

    static uint Run()
    {{
{body}
    }}
}}";

    static string Errors(string types, string body)
    {
        var (exit, output) = CompileProgram(Wrap(types, body));
        Assert.That(exit, Is.EqualTo(1), "expected the compiler to reject this program; output:\n" + output);
        return output;
    }

    // A value the C# compiler cannot fold into a constant, so the variable it
    // initialises really is emitted as a local.
    const string Input = "class In { public static uint N = 5; }";

    // The C# compiler's IL for the same snippet differs between versions (a
    // local may or may not exist), so the same problem can be reported at the
    // declaration (C64003) or at the instruction (C64001/C64002): accept either.
    static void AssertReportsAny(string output, string text, string hint)
    {
        Assert.That(output, Does.Match(@"error C64(001|002|003):"), output);
        Assert.That(output, Does.Contain(text), output);
        Assert.That(output, Does.Contain(hint), output);
    }

    static void AssertReports(string output, string code, string text, string hint = null)
    {
        Assert.That(output, Does.Contain($"error {code}:"), output);
        Assert.That(output, Does.Contain(text), output);
        if (hint != null)
            Assert.That(output, Does.Contain(hint), output);
    }

    // --- instructions ---------------------------------------------------

    [Test]
    public void Type_Test_With_Is_Is_Rejected_With_A_Hint()
    {
        var output = Errors("class A { } class B : A { }", "A a = new B(); return a is B ? 1u : 0u;");
        AssertReports(output, "C64001", "type test ('is' or 'as')", "virtual method");
    }

    // A 16-bit value shifts only by a constant: what ILMethodMulConstOptimizer
    // cannot rewrite is reported, not crashed on.
    [Test]
    public void Variable_16_Bit_Shift_Is_Rejected()
    {
        var output = Errors("", "ulong a = 1000; int n = 3; return (uint)(a >> n);");
        AssertReports(output, "C64001", "by a variable amount", "Shift by a constant");
    }

    [Test]
    public void Constant_16_Bit_Shifts_Compile()
    {
        Compiles("", "long a = -1000; ulong b = 3; return (uint)((a >> 3) + (long)(b << 9));");
    }

    // a[i] += x takes the element's address, which only that pattern
    // supports (ElementAddressSupport); a ref to an element is reported.
    [Test]
    public void Compound_Assignment_To_An_Element_Compiles()
    {
        Compiles("", "uint[] a = { 1, 2 }; a[1] += 5; a[0]++; a[1] -= a[0]; return a[1];");
    }

    [Test]
    public void Ref_To_An_Element_Is_Rejected()
    {
        var output = Errors("class H { public static uint[] A = { 1 }; public static uint Get(in uint x) => x; }", "return H.Get(in H.A[0]);");
        AssertReports(output, "C64001", "address of an array element");
    }

    // An array is at most 255 bytes (ArrayLimits).
    [Test]
    public void Float_Array_Of_52_Is_Rejected()
    {
        var output = Errors("", "var a = new float[52]; return (uint)a.Length;");
        AssertReports(output, "C64001", "at most 51 elements", "Split it");
    }

    [Test]
    public void Long_Array_Of_128_Is_Rejected()
    {
        var output = Errors("", "var a = new long[128]; return (uint)a.Length;");
        AssertReports(output, "C64001", "at most 127 elements", "Split it");
    }

    [Test]
    public void Long_Array_Literal_Of_128_Is_Rejected()
    {
        var output = Errors("", "var a = new long[] { " + string.Join(", ", System.Linq.Enumerable.Range(1, 128)) + " }; return (uint)a.Length;");
        AssertReports(output, "C64001", "at most 127 elements", "Split it");
    }

    [Test]
    public void Record_Class_Is_Rejected_Not_Crashed()
    {
        var output = Errors("record class Named(string Name);", "return 1;");
        AssertReports(output, "C64004", "record 'Named'", "primary constructor");
    }

    [Test]
    public void Class_Cast_Is_Rejected()
    {
        var output = Errors("class A { } class B : A { public uint Y; }", "A a = new B(); B b = (B)a; return b.Y;");
        AssertReports(output, "C64001", "cast between class types");
    }

    [Test]
    public void Try_Catch_Is_Rejected()
    {
        var output = Errors("", "try { return 1; } catch (System.Exception) { return 2; }");
        AssertReports(output, "C64001", "try/catch/finally", "check for the error condition");
    }

    [Test]
    public void Throw_Is_Rejected_As_An_Exception()
    {
        var output = Errors("", "uint x = 1; if (x == 2) throw new System.InvalidOperationException(); return 1;");
        Assert.That(output, Does.Contain("Exceptions are not supported"), output);
    }

    // --- constants that do not fit 8 bits ----------------------------------

    [Test]
    public void Loop_Bound_Above_255_On_A_Uint_Is_Rejected()
    {
        var output = Errors("", "uint n = 0; for (uint i = 0; i < 700; i++) n++; return n;");
        AssertReports(output, "C64006", "The constant 700 does not fit in 8 bits", "ulong");
    }

    [Test]
    public void Uint_Assigned_A_Constant_Above_255_Is_Rejected()
    {
        var output = Errors(Input, "uint x = In.N; x = x + 300; return x;");
        AssertReports(output, "C64006", "The constant 300", "300UL");
    }

    [Test]
    public void Array_Of_More_Than_255_Elements_Is_Rejected()
    {
        var output = Errors("", "uint[] a = new uint[1000]; return a[0];");
        AssertReports(output, "C64006", "The constant 1000");
    }

    [Test]
    public void Wide_Constants_On_Ulong_And_Byte_Range_Constants_Compile()
    {
        var (exit, output) = CompileProgram(Wrap(Input,
            "ulong w = In.N; for (ulong i = 0; i < 700; i++) w = w + 1000; uint b = In.N + 200; int m = -128; return b + (uint)m + (uint)(w & 255);"));
        Assert.That(exit, Is.EqualTo(0), output);
    }

    // --- the class library -------------------------------------------------

    [Test]
    public void Disk_Load_Compiles_And_Links_Its_Routine()
    {
        var (exit, output) = CompileProgram(Wrap("",
            "return C64.Disk.Load(\"picture\", 0x4000UL) ? 1u : 0u;"));
        Assert.That(exit, Is.EqualTo(0), output);
        var flags = File.ReadAllText(Path.Combine(lastOutDir, "library_flags.asm"));
        Assert.That(flags, Does.Contain("Flag_Disk_Load = 1"), flags);
    }

    // --- types ------------------------------------------------------------

    [Test]
    public void Short_Local_Names_The_Type_With_Its_C_Sharp_Keyword()
    {
        var output = Errors(Input, "short s = (short)In.N; s += 1; return (uint)s;");
        AssertReportsAny(output, "short", "ulong");
    }

    [Test]
    public void Double_Local_Suggests_Float()
    {
        var output = Errors(Input, "double d = In.N; d = d * 1.5; return (uint)d;");
        AssertReportsAny(output, "double", "float");
    }

    [Test]
    public void Struct_Local_Suggests_A_Class()
    {
        var output = Errors("struct P { public uint X; }", "var p = new P(); p.X = 3; return p.X;");
        AssertReports(output, "C64003", "type 'P' (a struct)", "class");
    }

    [Test]
    public void Ref_Parameter_Is_Rejected()
    {
        var output = Errors("class H { public static void Inc(ref uint x) { x++; } }", "uint v = 4; H.Inc(ref v); return v;");
        AssertReports(output, "C64003", "by-reference");
    }

    [Test]
    public void Field_Of_An_Unsupported_Type_Is_Rejected()
    {
        var output = Errors("class H { public short Value; }", "return 1;");
        AssertReports(output, "C64003", "field 'Value' of type 'short'");
    }

    [Test]
    public void Func_With_Parameters_Is_Rejected()
    {
        var output = Errors("", "System.Func<uint, uint> f = x => x + 1; return f(4);");
        AssertReports(output, "C64003", "'Func<...>'", "Func<TResult>");
    }

    // --- declarations ------------------------------------------------------

    [Test]
    public void Interface_Call_Is_Rejected_Instead_Of_Silently_Miscompiled()
    {
        var output = Errors("interface I { uint A(); uint B(); } class C : I { public uint A() => 1; public virtual uint Z() => 9; public uint B() => 2; }",
            "I i = new C(); return i.B();");
        AssertReports(output, "C64004", "interface method 'I.B'", "abstract base class");
    }

    [Test]
    public void Generic_Method_Is_Rejected()
    {
        var output = Errors("class G { public static T Id<T>(T x) => x; }", "return G.Id<uint>(4);");
        AssertReports(output, "C64004", "generic method 'Id'");
    }

    [Test]
    public void Method_Of_A_Generic_Class_Is_Rejected()
    {
        var output = Errors("class Box<T> { public T V; public T Get() => V; }", "var b = new Box<uint>(); return b.Get();");
        AssertReports(output, "C64004", "method 'Get' of the generic class 'Box<...>'");
    }

    // --- constructors (Compiler/ConstructorSupport.cs) -----------------------

    static string Compiles(string types, string body)
    {
        var (exit, output) = CompileProgram(Wrap(types, body));
        Assert.That(exit, Is.EqualTo(0), output);
        return File.ReadAllText(Path.Combine(lastOutDir, "Program.asm"));
    }

    [Test]
    public void Constructor_With_A_Body_Is_Called_After_Allocation()
    {
        var asm = Compiles("class A { public uint X; public A(uint x) { X = x; } }", "var a = new A(5); return a.X;");
        Assert.That(asm, Does.Contain("#newObjCtor 1, 0, A_VTable, 1"));
        Assert.That(asm, Does.Contain("A_x_ctor"));
    }

    [Test]
    public void Field_Initializers_Become_The_Initial_Bytes()
    {
        // No constructor call at all: the constants are the object's
        // initial bytes, like an object initializer's.
        var asm = Compiles("class A { public uint X = 7; public uint Y { get; set; } = 3; }", "var a = new A(); return a.X;");
        Assert.That(asm, Does.Contain("#newObjInit"));
        Assert.That(asm, Does.Not.Contain("newObjCtor"));
        Assert.That(asm, Does.Not.Contain("A_x_ctor"));
    }

    [Test]
    public void Primary_Constructor_And_Base_Chaining_Compile()
    {
        Compiles("class A(uint legs) { public uint Legs => legs; } class B(uint t) : A(4) { public uint T => t; }",
            "var b = new B(2); return b.Legs + b.T;");
    }

    [Test]
    public void Record_Is_Rejected_With_A_Hint()
    {
        var output = Errors("record class P(uint X);", "var p = new P(1); return p.X;");
        AssertReports(output, "C64004", "The record 'P' is not supported", "primary constructor");
    }

    [Test]
    public void Derived_Reference_Field_Under_Base_Value_Fields_Is_Rejected()
    {
        var output = Errors("class A { public uint X; } class B : A { public A Other; }", "var b = new B(); return b.X;");
        AssertReports(output, "C64004", "declares a reference field", "base class 'A'");
    }

    // --- class library calls -------------------------------------------------

    [Test]
    public void String_Equality_Compiles_Successfully()
    {
        // s == "abc"/s != "abc" (and s == null/s != null, and the static
        // string.Equals(a, b) overload) are supported -- see
        // Test.Runtime/LanguageFeatureTests.cs for the actual emulator-run
        // checks of what they compute. Only the .Equals()/Compare()/
        // CompareOrdinal() instance-method shapes stay rejected, see
        // Instance_String_Equals_Explains_What_To_Do below.
        var (exit, output) = CompileProgram(Wrap("", "string s = \"abc\"; return s == \"abc\" ? 1u : 0u;"));
        Assert.That(exit, Is.EqualTo(0), output);
    }

    [Test]
    public void Instance_String_Equals_Explains_What_To_Do()
    {
        var output = Errors("", "string s = \"abc\"; string t = \"abd\"; return s.Equals(t) ? 1u : 0u;");
        AssertReports(output, "C64002", "'String.Equals'", "Only s == other");
    }

    [Test]
    public void Math_Max_Suggests_A_Ternary()
    {
        var output = Errors("", "return System.Math.Max(3u, 4u);");
        AssertReports(output, "C64002", "'Math.Max'", "(a > b ? a : b)");
    }

    [Test]
    public void List_Explains_That_Collections_Need_Generics()
    {
        var output = Errors("", "var l = new System.Collections.Generic.List<uint>(); l.Add(3); return l[0];");
        AssertReportsAny(output, "List", "Use arrays");
    }

    [Test]
    public void Multi_Dimensional_Array_Suggests_A_Jagged_Array()
    {
        var output = Errors("", "uint[,] g = new uint[3, 3]; return g[1, 2];");
        AssertReports(output, "C64002", "", "jagged array");
    }

    [Test]
    public void Invoking_A_Custom_Delegate_Is_Rejected()
    {
        var output = Errors("delegate uint D(uint x); class H { public static uint Dbl(uint x) => x * 2; }", "D d = H.Dbl; return d(4);");
        AssertReports(output, "C64002", "delegate type 'D'", "Func<TResult>");
    }

    // --- run-time strings (one shared scratch buffer) -----------------------

    const string Hint7 = "Store only string literals";

    [Test]
    public void Concat_Stored_In_A_Field_Is_Rejected()
    {
        var output = Errors(Input + " class Label { public string Text; }",
            "var l = new Label(); l.Text = \"n=\" + In.N.ToString(); return (uint)l.Text.Length;");
        AssertReports(output, "C64007", "stored in the field 'Label.Text'", Hint7);
    }

    [Test]
    public void Interpolation_Stored_In_A_Static_Or_An_Array_Is_Rejected()
    {
        var output = Errors(Input + " static class S { public static string Last; public static string[] All = new string[2]; }",
            "S.Last = $\"{In.N} items\"; S.All[1] = In.N.ToString(); return 1;");
        AssertReports(output, "C64007", "stored in the field 'S.Last'", Hint7);
        AssertReports(output, "C64007", "stored in an array element", Hint7);
    }

    [Test]
    public void Concat_Passed_To_A_Constructor_That_Keeps_It_Is_Rejected()
    {
        // Through a helper that returns its argument, an auto-property, and a local.
        var output = Errors(Input + " class Item { public string Name { get; set; } public Item(string name) { Name = name; } } static class H { public static string Same(string s) => s; }",
            "string s = H.Same(\"#\" + In.N.ToString()); var i = new Item(s); return (uint)i.Name.Length;");
        AssertReports(output, "C64007", "passed to the constructor of 'Item', which keeps it (stores its parameter 'name'", Hint7);
    }

    [Test]
    public void Run_Time_Strings_Used_Right_Away_Compile()
    {
        // Drawn, measured, compared, returned, stored as a literal: all fine.
        var types = Input + @" class Label { public string Text = ""x""; }
static class H { public static string Make(uint n) => ""n="" + n.ToString(); public static uint Len(string s) => (uint)s.Length; }";
        var body = @"var l = new Label(); l.Text = ""fixed"";
        string s = H.Make(In.N);
        System.Console.WriteLine(s);
        return H.Len(s) + (s == ""n=5"" ? 1u : 0u) + H.Len(l.Text);";
        var (exit, output) = CompileProgram(Wrap(types, body));
        Assert.That(exit, Is.EqualTo(0), output);
    }

    // --- collection expression spreads ---------------------------------------

    [Test]
    public void Spreading_Arrays_Into_An_Array_Compiles()
    {
        var types = "static class D { public static uint[] A = { 1, 2 }; public static uint[] B = { 3 }; public static string[] S = { \"a\" }; }";
        var body = "uint x = 9; uint[] all = [.. D.A, x, .. D.B]; string[] s = [.. D.S, .. D.S]; return all[3] + (uint)s.Length;";
        var (exit, output) = CompileProgram(Wrap(types, body));
        Assert.That(exit, Is.EqualTo(0), output);
    }

    [Test]
    public void Spread_Built_Through_A_List_Explains_What_To_Do()
    {
        var output = Errors("static class D { public static ulong[] A = { 1 }; public static ulong N = 5; }",
            "ulong e = D.N; ulong[] all = [9, .. D.A, e, .. D.A]; return (uint)all.Length;");
        AssertReports(output, "C64002", "built by the C# compiler through a List<T>", "move the single elements into a small array");
    }

    // --- location and completeness ------------------------------------------

    [Test]
    public void The_Message_Names_The_C_Sharp_File_And_Line()
    {
        // The offending statement is on line 12 of the wrapped source.
        var source = Wrap("class A { } class B : A { }", "A a = new B();\n        return a is B ? 1u : 0u;");
        var line = source.Split('\n').ToList().FindIndex(l => l.Contains("a is B")) + 1;
        var (exit, output) = CompileProgram(source);
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(output, Does.Contain($"snippet.cs({line}): error C64001:"), output);
        Assert.That(output, Does.Contain("(in Program.Run)"), output);
    }

    [Test]
    public void Every_Problem_Is_Reported_Not_Just_The_First()
    {
        var types = Input + " class Bad { public static uint A() { short s = (short)In.N; s += 1; return (uint)s; } public static uint B() { double d = In.N; d = d * 2; return (uint)d; } public static uint C() { return System.Math.Max(1u, 2u); } }";
        var (exit, output) = CompileProgram(Wrap(types, "return Bad.A() + Bad.B() + Bad.C();"));
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(output, Does.Contain("short"), output);
        Assert.That(output, Does.Contain("double"), output);
        Assert.That(output, Does.Contain("Math.Max"), output);
        Assert.That(output, Does.Contain("Compilation failed: 3 error(s)."), output);
    }

    [Test]
    public void An_Error_Is_Never_A_Raw_Exception()
    {
        // Every rejection is a coded diagnostic, not "KeyNotFoundException" etc.
        // (checked arithmetic is one that stays unsupported: no overflow checks on the C64).
        var output = Errors("", "uint x = 5; return checked(x * 2);");
        Assert.That(output, Does.Not.Contain("Exception"), output);
        Assert.That(output, Does.Contain("error C64"), output);
    }

    // --- what must keep working -----------------------------------------------

    [Test]
    public void A_Program_Using_Only_Supported_Features_Compiles_Cleanly()
    {
        var types = @"
enum Kind { A, B, C }
abstract class Shape { public abstract uint Area(); }
class Sq : Shape { public uint S; public override uint Area() => S * S; }
static class Data { public static readonly uint[] Table = { 1, 2, 3 }; }
static class Util { public static uint Inc(uint a) { a = a + 1; return a; } }
";
        var body = @"
        var shape = new Sq { S = 3 };
        Shape other = shape;
        bool same = other == shape;
        bool notNull = other != null;
        uint k = 2;
        System.Func<uint> f = () => k + 1;
        uint area = shape.Area();
        string text = $""area={area}"";
        Kind kind = Kind.B;
        uint sum = 0;
        foreach (var v in Data.Table) sum += v;
        switch (kind) { case Kind.A: sum += 1; break; case Kind.B: sum += 2; break; }
        byte[] bytes = { 1, 2, 3 };
        bool[] flags = new bool[2];
        flags[1] = true;
        uint inverted = ~sum & 15u;
        return (same ? 1u : 0u) + (notNull ? 1u : 0u) + f() + (uint)text.Length + sum + bytes[2] + Util.Inc(1) + inverted + (flags[1] ? 1u : 0u);";
        var (exit, output) = CompileProgram(Wrap(types, body));
        Assert.That(exit, Is.EqualTo(0), output);
    }
}
