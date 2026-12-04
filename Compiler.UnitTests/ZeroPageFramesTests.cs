using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Compiler.UnitTests;

// Static frames in zero page (ILStaticFramePass.ZeroPageWindow): from $54 in
// a program without floats, from $73 in one with them (the BASIC ROM's float
// routines write $56-$72). Past $73 they overwrite BASIC's CHRGET routine and
// text pointer, which the program entry saves and puts back before returning
// to BASIC; without that, BASIC continues through whatever the frames left
// there (an earlier check in VICE got back to READY. only by luck).
[TestFixture]
public class ZeroPageFramesTests
{
    // Five nested calls, 38 bytes of frames: $54-$79.
    const string Nested = @"using C64Lib;
static class Program
{
    static uint Outer(uint a, uint b, uint c, uint d)
    {
        uint e = a * 2, f = b * 3, g = c + e, h = d + f;
        uint r = Mix(e, f, g, h);
        return r - e + f - g + h;
    }
    static uint Mix(uint a, uint b, uint c, uint d)
    {
        uint e = a + b, f = c + d, g = e * 3, h = f * 5;
        uint r = Inner(e, f, g, h);
        return r + e + f + g + h;
    }
    static uint Inner(uint a, uint b, uint c, uint d)
    {
        uint e = a ^ b, f = c ^ d, g = e + 7, h = f + 9;
        uint r = Leaf(e, f, g, h);
        return r + e - f + g - h;
    }
    static uint Leaf(uint a, uint b, uint c, uint d)
    {
        uint e = a + b, f = c - d, g = e + f, h = g + a;
        for (uint i = 0; i < 3; i++) { e += f; f += g; g += h; h += e; }
        return e + f + g + h;
    }
    static void Main()
    {
        uint total = 0;
        for (uint i = 0; i < 4; i++)
            total += Outer(i, i + 1, i + 2, i + 3);
        C64.FillMemory(0x0340UL, total, 1);
    }
}
";

    static int FramesAt() =>
        System.Convert.ToInt32(Regex.Match(File.ReadAllText(Path.Combine(DiagnosticsTests.lastOutDir, "generated.asm")),
            @"StaticFramesZp = \$([0-9a-f]+)").Groups[1].Value, 16);

    static byte[] Chrget(SimpleEmulator.Emulator e) => Enumerable.Range(0x73, 24).Select(a => e.GetMemory(a)).ToArray();

    [Test]
    public void Frames_Past_Chrget_Compute_The_Same_And_Give_Chrget_Back()
    {
        var reference = TopLevelStatementsTests.AssembleAndLoad(Nested, noStaticFrames: true);
        TopLevelStatementsTests.Run(reference);

        var emulator = TopLevelStatementsTests.AssembleAndLoad(Nested, noStaticFrames: false);
        Assert.That(FramesAt(), Is.EqualTo(0x54), "frames in zero page from $54");
        // CHRGET as the KERNAL's power-on initialisation copies it ($e3a2).
        var chrget = Enumerable.Range(0, 24).Select(i => emulator.GetMemory(0xe3a2 + i)).ToArray();
        emulator.SetMemory(0x73, chrget);
        TopLevelStatementsTests.Run(emulator);

        Assert.That(emulator.GetMemory(0x0340), Is.EqualTo(reference.GetMemory(0x0340)), "same result as with frames on the locals stack");
        Assert.That(Chrget(emulator), Is.EqualTo(chrget), "CHRGET and TXTPTR as BASIC left them");
    }

    // A chain of `depth` calls, 9 frame bytes each; `withFloat` adds a
    // float, which moves the window to $73 (29 bytes).
    static string Chain(int depth, bool withFloat)
    {
        var sb = new System.Text.StringBuilder("using C64Lib;\nstatic class Program\n{\n");
        for (int i = 0; i < depth; i++)
        {
            var call = i + 1 < depth ? $"Level{i + 1}(e, f, g, h)" : "e ^ h";
            sb.Append($@"    static uint Level{i}(uint a, uint b, uint c, uint d)
    {{
        uint e = a + b + {i}, f = c ^ d, g = e * 3, h = f + a;
        uint r = {call};
        return r + e - f + g - h;
    }}
");
        }
        var start = withFloat ? "Half(10f)" : "5";
        if (withFloat)
            sb.Append("    static uint Half(float x) { return (uint)(x * 0.5f); }\n");
        sb.Append($@"    static void Main()
    {{
        uint total = 0;
        for (uint i = 0; i < 3; i++)
            total += Level0(i, i + {start}, i + 2, i + 3);
        C64.FillMemory(0x0340UL, total, 1);
    }}
}}
");
        return sb.ToString();
    }

    // Frames larger than the window: its bytes in zero page, the rest in
    // RAM (sf in asm/helper/objectTables.asm picks per byte).
    [TestCase(false, 0x54, 60)]
    [TestCase(true, 0x73, 29)]
    public void Frames_Larger_Than_The_Window_Split_Between_Zero_Page_And_Ram(bool withFloat, int at, int zpBytes)
    {
        var source = Chain(9, withFloat);
        var reference = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames: true);
        TopLevelStatementsTests.Run(reference);

        var emulator = TopLevelStatementsTests.AssembleAndLoad(source, noStaticFrames: false);
        var generated = File.ReadAllText(Path.Combine(DiagnosticsTests.lastOutDir, "generated.asm"));
        Assert.That(FramesAt(), Is.EqualTo(at));
        Assert.That(Regex.Match(generated, @"StaticFramesZpSize = (\d+)").Groups[1].Value, Is.EqualTo(zpBytes.ToString()));
        Assert.That(int.Parse(Regex.Match(generated, @"StaticFramesSize = (\d+)").Groups[1].Value), Is.GreaterThan(zpBytes), "the frames overflow the window");
        var chrget = Enumerable.Range(0, 24).Select(i => emulator.GetMemory(0xe3a2 + i)).ToArray();
        emulator.SetMemory(0x73, chrget);
        TopLevelStatementsTests.Run(emulator);

        Assert.That(emulator.GetMemory(0x0340), Is.EqualTo(reference.GetMemory(0x0340)), "same result as with frames on the locals stack");
        Assert.That(Chrget(emulator), Is.EqualTo(chrget), "CHRGET and TXTPTR as BASIC left them");
    }

    [Test]
    public void A_Program_With_Floats_Keeps_Its_Frames_Above_The_Rom_Float_Bytes()
    {
        var emulator = TopLevelStatementsTests.AssembleAndLoad(@"using C64Lib;
static class Program
{
    static float Half(float x) { float h = x * 0.5f; return h; }
    static void Main() { C64.FillMemory(0x0340UL, (uint)Half(9f), 1); }
}
", noStaticFrames: false);
        Assert.That(FramesAt(), Is.EqualTo(0x73));
        TopLevelStatementsTests.Run(emulator);
        Assert.That(emulator.GetMemory(0x0340), Is.EqualTo(4));
    }
}
