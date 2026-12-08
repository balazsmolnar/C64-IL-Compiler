using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace Compiler.UnitTests;

// Structural tests for ILMethodLoopEntryOptimizer: Roslyn's `jmp TEST` into
// a loop is dropped only when the first test is known to pass (a constant
// start compared with a constant bound, both 0..127, branching into the
// body). Each case counts the LIVE loop-entry jumps in Main: a dropped one
// stays in the listing only as an `; OPT` comment. Runtime behaviour (the
// loops still run the right number of times) is in
// Test.Language/LoopEntryTests.cs.
[TestFixture]
public class LoopEntryOptimizerTests
{
    static int counter;

    static string CompileAndGetAsmDir(string source)
    {
        var dir = Path.Combine(Path.GetTempPath(), "c64_loop_entry_tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var name = "LoopEntry" + ++counter;
        var dll = Path.Combine(dir, name + ".dll");
        var pdb = Path.Combine(dir, name + ".pdb");

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(Path.Combine(AppContext.BaseDirectory, "C64Lib.dll")))
            .ToList();
        var tree = CSharpSyntaxTree.ParseText(source, path: Path.Combine(dir, "snippet.cs"), encoding: System.Text.Encoding.UTF8);
        var compilation = CSharpCompilation.Create(name, new[] { tree }, references,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, optimizationLevel: OptimizationLevel.Release, allowUnsafe: false));

        using (var dllStream = File.Create(dll))
        using (var pdbStream = File.Create(pdb))
        {
            var emit = compilation.Emit(dllStream, pdbStream, options: new Microsoft.CodeAnalysis.Emit.EmitOptions(debugInformationFormat: Microsoft.CodeAnalysis.Emit.DebugInformationFormat.PortablePdb));
            Assert.That(emit.Success, Is.True, "the test's own C# does not compile:\n" + string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        }

        var outDir = Path.Combine(dir, "asm");
        Directory.CreateDirectory(outDir);
        var errors = new StringWriter();
        var exit = Program.Run(new[] { dll, outDir, Path.Combine(dir, "entry.asm"), "program" }, errors);
        Assert.That(exit, Is.EqualTo(0), "expected the program to compile cleanly; output:\n" + errors);
        return outDir;
    }

    // Live `jmp X ; Br` lines (a dropped one is `; OPT   jmp X ; Br_s`).
    static int LiveLoopJumps(string body)
    {
        var asm = File.ReadAllText(Path.Combine(CompileAndGetAsmDir(@"
class Program
{
    static void Main()
    {
" + body + @"
    }
}"), "Program.asm"));
        return Regex.Matches(asm, @"^\s+jmp \w+ ; Br", RegexOptions.Multiline).Count;
    }

    [Test]
    public void Constant_Loop_Enters_The_Body_Directly()
    {
        Assert.That(LiveLoopJumps(@"
        for (int i = 0; i < 10; i++)
            C64Lib.C64.FillMemory(0x0900UL, 1, 1);"), Is.EqualTo(0));
    }

    [Test]
    public void Nested_Constant_Loops_Lose_Both_Jumps()
    {
        Assert.That(LiveLoopJumps(@"
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 8; x++)
                C64Lib.C64.FillMemory(0x0900UL, (uint)(x + y), 1);"), Is.EqualTo(0));
    }

    [Test]
    public void Other_Comparisons_Known_True_Are_Dropped_Too()
    {
        Assert.That(LiveLoopJumps(@"
        for (int i = 10; i > 0; i--)
            C64Lib.C64.FillMemory(0x0900UL, 1, 1);
        for (int j = 0; j <= 7; j++)
            C64Lib.C64.FillMemory(0x0901UL, 1, 1);
        for (int k = 3; k != 9; k++)
            C64Lib.C64.FillMemory(0x0902UL, 1, 1);"), Is.EqualTo(0));
    }

    [Test]
    public void Variable_Bound_Keeps_The_Jump()
    {
        Assert.That(LiveLoopJumps(@"
        int n = (int)C64Lib.C64.GetMemory(0x0900UL, 0);
        for (int i = 0; i < n; i++)
            C64Lib.C64.FillMemory(0x0901UL, 1, 1);"), Is.EqualTo(1));
    }

    [Test]
    public void Loop_That_Runs_Zero_Times_Keeps_The_Jump()
    {
        Assert.That(LiveLoopJumps(@"
        for (int i = 5; i < 3; i++)
            C64Lib.C64.FillMemory(0x0900UL, 1, 1);"), Is.EqualTo(1));
    }

    [Test]
    public void Bound_Above_127_Keeps_The_Jump()
    {
        Assert.That(LiveLoopJumps(@"
        for (int i = 0; i < 200; i++)
            C64Lib.C64.FillMemory(0x0900UL, 1, 1);"), Is.EqualTo(1));
    }
}
