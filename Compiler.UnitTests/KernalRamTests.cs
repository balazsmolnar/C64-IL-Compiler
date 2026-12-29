using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace Compiler.UnitTests;

// The library's drawing and 3D helpers for double-buffered programs
// (Screen.PaintCells, Screen.SetPixelByte, Perspective), in the ordinary
// layout and with [assembly: KernalRam] (Templates/ProgramEntry.asm), which
// has the program run without the KERNAL ROM and its static fields and heap
// at $E000 on.
[TestFixture]
public class KernalRamTests
{
    const int Results = 0x0700;

    static string Program(bool kernalRam, string body, string members = "") => $@"using C64Lib;
{(kernalRam ? "[assembly: KernalRam]" : "")}
static class Program
{{
    static ulong out_;
    static void Put(long v) {{ C64.FillMemory(0x0700UL + out_, (uint)((ulong)v & 0xFF), 1); C64.FillMemory(0x0701UL + out_, (uint)((ulong)v >> 8), 1); out_ = out_ + 2; }}
{members}
    static void Main()
    {{
        C64.Screen.SetScreenMode(ScreenMode.Bitmap);
        C64.Screen.SwapBuffers();
{body}
    }}
}}
";

    static int[] Words(SimpleEmulator.Emulator emulator, int count) =>
        Enumerable.Range(0, count).Select(i => (int)(short)(emulator.GetMemory(Results + 2 * i) | emulator.GetMemory(Results + 2 * i + 1) << 8)).ToArray();

    [Test]
    public void Cells_And_Pixels_Go_To_The_Draw_Buffer([Values(false, true)] bool kernalRam, [Values(0, 1)] int buffer)
    {
        var emulator = TopLevelStatementsTests.AssembleAndLoad(Program(kernalRam, $@"
        C64.Screen.SetDrawBuffer({buffer});
        C64.Screen.PaintCells(0, 0, 40, 25, 0x12);
        C64.Screen.PaintCells(3, 5, 7, 4, 0xAB);
        C64.Screen.PaintCells(39, 24, 1, 1, 0xCD);
        C64.Screen.SetPixelByte(0, 0, 0x81);
        C64.Screen.SetPixelByte(39, 199, 0x7E);
        C64.Screen.SetPixelByte(33, 77, 0x3C);
"), false);
        TopLevelStatementsTests.Run(emulator);
        int matrix = buffer == 0 ? 0x0C00 : 0x6000, bitmap = buffer == 0 ? 0x2000 : 0x4000;
        for (int row = 0; row < 25; row++)
            for (int column = 0; column < 40; column++)
            {
                int expected = row >= 5 && row < 9 && column >= 3 && column < 10 ? 0xAB : row == 24 && column == 39 ? 0xCD : 0x12;
                Assert.That(emulator.GetMemory(matrix + 40 * row + column), Is.EqualTo(expected), $"cell {column}, {row}");
            }
        var pixels = new Dictionary<int, int> { [0] = 0x81, [24 * 320 + 39 * 8 + 7] = 0x7E, [9 * 320 + 33 * 8 + 5] = 0x3C };
        for (int i = 0; i < 8000; i++)
            Assert.That((int)emulator.GetMemory(bitmap + i), Is.EqualTo(pixels.GetValueOrDefault(i)), $"byte {i}");
    }

    // Against the exact quotient: right to 1 in 200, and a pixel.
    [Test]
    public void Perspective_Projects([Values(false, true)] bool kernalRam)
    {
        var points = new List<(int Right, int Down, int Distance)>
        {
            (0, 0, 1), (100, -100, 1), (1, -1, 2), (24, 176, 24), (-24, -176, 127), (127, 128, 128), (255, -255, 129),
            (256, -256, 255), (-257, 257, 256), (1000, -1000, 257), (4000, -4000, 511), (-4000, 60, 4095), (4000, -1, 4096), (30, 90, 8000),
        };
        var random = new Random(3);
        for (int i = 0; i < 40; i++)
        {
            int distance = random.Next(24, 6000);
            points.Add((random.Next(-distance, distance), random.Next(-500, 500), distance));
        }
        var body = new StringBuilder();
        foreach (var (right, down, distance) in points)
            body.AppendLine($"        Point({right}L, {down}L, {distance}L);");
        var emulator = TopLevelStatementsTests.AssembleAndLoad(Program(kernalRam, body.ToString(),
            "    static void Point(long r, long d, long f) { Perspective.Project(r, d, f); Put(Perspective.X); Put(Perspective.Y); }"), false);
        TopLevelStatementsTests.Run(emulator);
        var words = Words(emulator, 2 * points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            var (right, down, distance) = points[i];
            foreach (var (value, result) in new[] { (right, words[2 * i]), (down, words[2 * i + 1]) })
            {
                double exact = value * 160.0 / distance;
                Assert.That(result, Is.EqualTo(exact).Within(1 + Math.Abs(exact) / 200), $"{value} at {distance}");
            }
        }
    }

    // Static fields, a fixed array, objects and strings, with the heap under
    // the ROM.
    [Test]
    public void The_Heap_And_The_Static_Fields_Are_Under_The_Rom()
    {
        var emulator = TopLevelStatementsTests.AssembleAndLoad(Program(true, @"
        for (uint i = 0; i < 100; i++) { Node n = new Node(); n.A = i; if (i < 3) { n.Next = head_; head_ = n; } table_[i & 7] = i; }
        Put((long)(ulong)head_.A); Put((long)(ulong)head_.Next.Next.A); Put((long)(ulong)table_[3]); Put((long)start_);
        string s = 1234UL.ToString(); Put((long)(ulong)(uint)s.Length);
", "    class Node { public uint A; public Node Next; }\n    static Node head_; static uint[] table_ = new uint[8]; static long start_ = -300;"), false);
        TopLevelStatementsTests.Run(emulator);
        Assert.That(Words(emulator, 5), Is.EqualTo(new[] { 2, 0, 99, -300, 4 }));
    }

    [Test]
    public void What_Needs_The_Kernal_Is_An_Error()
    {
        foreach (var body in new[] { "        C64.Delay(1);", "        C64.Disk.Load(\"X\", 0x4000);" })
        {
            var error = Assert.Throws<AssertionException>(() => { using (new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext()) TopLevelStatementsTests.AssembleAndLoad(Program(true, body), false); });
            Assert.That(error.Message, Does.Contain("[KernalRam]"));
        }
    }
}
