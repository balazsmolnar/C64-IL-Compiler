using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;

namespace SimpleEmulator.Test;

// The cell-level routines of asm/C64Graphics.asm -- Screen.DrawImage (and
// its decompressor), SetCellColors, RemapCellColors -- plus the "high"
// memory layout they normally run in: assembled with 64tass around the REAL
// source file with GRAPHICS_HIGH = 1 and the addresses ProgramEntry.asm
// uses there (bitmap $E000, underneath the KERNAL ROM; matrix $CC00).
//
// The images come from tools/c64img.py ("testvectors": random images run
// through the real compressor, with the bytes each plane must end up
// holding), so compressor and decompressor are checked against each other.
// SimpleEmulator maps the KERNAL ROM over $E000-$FFFF like the real machine,
// which is what makes the banking testable: a routine that read the bitmap
// without banking the ROM out would get ROM bytes back.
//
// Skipped when 64tass or Python is not installed.
[TestFixture]
public class GraphicsImageTests
{
    const int Bitmap = 0xE000;
    const int Matrix = 0xCC00;
    const int ColorRam = 0xD800;
    const int ImageData = 0x4000;
    const int Table = 0x3F00;

    static string prgPath;
    static Dictionary<string, int> labels;
    static List<ImageCase> cases;

    Emulator emulator;

    class ImageCase
    {
        public int X, Y, Cols, Rows;
        public byte[] Payload;
        public Dictionary<int, byte> BitmapBytes, MatrixBytes, ColourBytes;
    }

    [OneTimeSetUp]
    public void AssembleHarness()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        var tass = Environment.GetEnvironmentVariable("TASS_EXE") ?? @"c:\tools\64tass-1.60.3243\64tass.exe";
        if (!File.Exists(tass))
            Assert.Ignore($"64tass not found at {tass} (set TASS_EXE).");

        var dir = Path.Combine(Path.GetTempPath(), "c64_image_harness");
        Directory.CreateDirectory(dir);
        var asmPath = Path.Combine(dir, "harness.asm");
        prgPath = Path.Combine(dir, "harness.prg");
        var labelsPath = Path.Combine(dir, "harness.labels");
        var vectorsPath = Path.Combine(dir, "vectors.json");

        string python = Environment.GetEnvironmentVariable("PYTHON_EXE") ?? "python";
        try
        {
            var output = RunProcess(python, Path.Combine(repoRoot, "tools", "c64img.py"), "testvectors", vectorsPath);
            Assert.That(output.ExitCode, Is.EqualTo(0), "c64img.py testvectors failed:\n" + output.Text);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Ignore("python not found (set PYTHON_EXE).");
        }
        cases = LoadCases(vectorsPath);

        string Asm(string relative) => Path.Combine(repoRoot, "asm", relative).Replace('\\', '/');
        File.WriteAllText(asmPath, $@"
.include ""{Asm("helper/zeropage.asm")}""
.include ""{Asm("helper/stack.asm")}""
.include ""{Asm("helper/8bit.asm")}""
Flag_Screen_SetPixel = 1
Flag_Screen_DrawImage = 1
Flag_Screen_SetCellColors = 1
Flag_Screen_RemapCellColors = 1
Flag_Screen_MirrorCells = 1
Flag_Screen_MirrorCellColors = 1
Flag_Screen_SetScrollX = 1
Flag_SpriteCollection_DrawText = 1
GRAPHICS_HIGH = 1
IMAGE_ZX0 = 1
IO_IMAGE_BYTES = 1
Graphics_ColorMatrix = ${Matrix:x4}
Graphics_Bitmap = ${Bitmap:x4}
* = $1000
Harness_Args .fill 8
Harness_DrawImage
    lda #$06                ; the runtime's normal banking: KERNAL in, BASIC out
    sta $01
    lda Harness_Args
    pha
    lda Harness_Args+1
    pha
    lda Harness_Args+3      ; the image's address, 16 bit: high byte first
    pha
    lda Harness_Args+2
    pha
    jsr Screen_DrawImage
    brk
Harness_SetCellColors
    ldx #0
-   lda Harness_Args,x
    pha
    inx
    cpx #6
    bne -
    jsr Screen_SetCellColors
    brk
Harness_RemapCellColors
    ldx #0
-   lda Harness_Args,x
    pha
    inx
    cpx #4
    bne -
    lda #>${Table:x4}
    pha
    lda #<${Table:x4}
    pha
    jsr Screen_RemapCellColors
    brk
Harness_MirrorCells
    lda #$06
    sta $01
    ldx #0
-   lda Harness_Args,x
    pha
    inx
    cpx #4
    bne -
    jsr Screen_MirrorCells
    brk
Harness_MirrorCellColors
    ldx #0
-   lda Harness_Args,x
    pha
    inx
    cpx #4
    bne -
    jsr Screen_MirrorCellColors
    brk
Harness_SetScrollX
    lda Harness_Args
    pha
    jsr Screen_SetScrollX
    brk
Harness_SpriteText          ; args: data, text (addresses, pushed high byte first)
    lda Harness_Args+1
    pha
    lda Harness_Args
    pha
    lda Harness_Args+3
    pha
    lda Harness_Args+2
    pha
    jsr SpriteCollection_DrawText
    brk
Harness_SetPixel
    lda #$06
    sta $01
    lda Harness_Args        ; x, 16 bit
    pha
    lda #0
    pha
    lda Harness_Args+1      ; y, 16 bit
    pha
    lda #1                  ; on
    pha
    lda #3                  ; colorSource
    pha
    jsr Screen_SetPixel_Entry
    brk
; Screen.SetPixel(ulong x, ulong y, bool on, BitmapColorSource colorSource):
; the 16-bit arguments are pushed high byte first.
Screen_SetPixel_Entry
    jmp Screen_SetPixel
.include ""{Asm("C64Graphics.asm")}""
Harness_End
");

        var result = RunProcess(tass, "-o", prgPath, "--long-branch", "--vice-labels", "-l", labelsPath, "--no-monitor", asmPath);
        Assert.That(result.ExitCode, Is.EqualTo(0), "64tass failed:\n" + result.Text);

        labels = new Dictionary<string, int>();
        foreach (var line in File.ReadAllLines(labelsPath))
        {
            var parts = line.Split(' ');
            if (parts.Length >= 3)
                labels[parts[2].TrimStart('.')] = Convert.ToInt32(parts[1], 16);
        }
        Assert.That(labels["Harness_End"], Is.LessThan(Table), "harness code overlaps the test data");
    }

    static (int ExitCode, string Text) RunProcess(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        var text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, text);
    }

    static List<ImageCase> LoadCases(string path)
    {
        var result = new List<ImageCase>();
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            Dictionary<int, byte> Plane(string name) =>
                item.GetProperty(name).EnumerateArray().ToDictionary(e => e[0].GetInt32(), e => (byte)e[1].GetInt32());
            result.Add(new ImageCase
            {
                X = item.GetProperty("x").GetInt32(),
                Y = item.GetProperty("y").GetInt32(),
                Cols = item.GetProperty("cols").GetInt32(),
                Rows = item.GetProperty("rows").GetInt32(),
                Payload = item.GetProperty("payload").EnumerateArray().Select(e => (byte)e.GetInt32()).ToArray(),
                BitmapBytes = Plane("bitmap"),
                MatrixBytes = Plane("matrix"),
                ColourBytes = Plane("colour"),
            });
        }
        return result;
    }

    [SetUp]
    public void LoadHarness()
    {
        emulator = new Emulator();
        emulator.LoadPrg(prgPath);
    }

    int Label(string name) =>
        labels.TryGetValue(name, out var address) ? address : throw new AssertionException($"label {name} missing from the harness");

    void Run(string entry, params byte[] args)
    {
        emulator.SetMemory(Label("Harness_Args"), args);
        emulator.SetProgramCounter(Label(entry));
        var result = emulator.RunUntil(new HashSet<int>(), 20_000_000, out _, out _);
        Assert.That(result, Is.EqualTo(RunResult.Halted), $"{entry} did not finish");
    }

    void Fill(int address, int count, byte value) => emulator.SetMemory(address, Enumerable.Repeat(value, count).ToArray());

    // What is in RAM at an address, whatever ROM is mapped over it.
    byte Ram(int address)
    {
        var port = emulator.GetMemory(1);
        emulator.SetMemory(1, 0x04);
        var value = emulator.GetMemory(address);
        emulator.SetMemory(1, port);
        return value;
    }

    void AssertPlane(string name, int baseAddress, int length, Dictionary<int, byte> expected, byte untouched, byte mask, int caseIndex)
    {
        for (int i = 0; i < length; i++)
        {
            byte want = expected.TryGetValue(i, out var v) ? v : untouched;
            byte got = Ram(baseAddress + i);
            if (((got ^ want) & mask) != 0)
                Assert.Fail($"case {caseIndex}: {name} byte {i} (${baseAddress + i:X4}) is ${got:X2}, expected ${want:X2}" +
                    (expected.ContainsKey(i) ? "" : " (a byte the image must not touch)"));
        }
    }

    [Test]
    public void DrawImage_Decodes_Every_Plane_Exactly_And_Touches_Nothing_Else()
    {
        Assert.That(cases.Count, Is.GreaterThan(8));
        for (int index = 0; index < cases.Count; index++)
            DrawAndCheck(cases[index], cases[index].Payload, ImageData, index);
    }

    // Draws `payload` (stored at `address`) the way case `c` says, and checks
    // every plane. Returns the values $01 had whenever the decoder fetched a
    // stream byte (Image_Lz_GetByte, which every stream read but literal
    // copies goes through).
    HashSet<byte> DrawAndCheck(ImageCase c, byte[] payload, int address, int index)
    {
        emulator = new Emulator();
        emulator.LoadPrg(prgPath);
        Fill(Bitmap, 8000, 0xA5);
        Fill(Matrix, 1000, 0x5A);
        Fill(ColorRam, 1000, 0x05);
        emulator.SetMemory(address, payload);
        emulator.SetMemory(Label("Harness_Args"), (byte)c.X, (byte)c.Y, (byte)(address & 0xFF), (byte)(address >> 8));
        int fetch = Label("Image_Lz_GetByte");
        var ports = new HashSet<byte>();
        emulator.SetProgramCounter(Label("Harness_DrawImage"));
        var halted = false;
        for (long step = 0; step < 20_000_000 && !halted; step++)
        {
            if (emulator.ProgramCounter == fetch)
                ports.Add(emulator.GetMemory(1));
            halted = !emulator.StepOne();
        }
        Assert.That(halted, Is.True, $"case {index}: DrawImage did not finish");

        AssertPlane("bitmap", Bitmap, 8000, c.BitmapBytes, 0xA5, 0xFF, index);
        AssertPlane("matrix", Matrix, 1000, c.MatrixBytes, 0x5A, 0xFF, index);
        // Colour RAM holds 4 bits per cell; the decoder may write junk above them.
        AssertPlane("colour RAM", ColorRam, 1000, c.ColourBytes, 0x05, 0x0F, index);
        Assert.That(emulator.GetMemory(1) & 7, Is.EqualTo(6), $"case {index}: the KERNAL ROM must be banked back in afterwards");
        return ports;
    }

    [Test]
    public void SpriteDrawText_Flips_Up_To_Six_Glyphs_Across_Two_Frames()
    {
        const int Font = 0x0800, Frames = 0x5000, Text = 0x5100;
        var glyphs = Enumerable.Range(0, 1024).Select(i => (byte)(i * 37 + (i >> 8))).ToArray();
        foreach (var text in new[] { new byte[] { 1, 63, 32, 2, 127, 5, 6 }, new byte[] { 9, 8, 7, 4 }, new byte[] { 3 }, new byte[0] })
        {
            emulator = new Emulator();
            emulator.LoadPrg(prgPath);
            emulator.SetMemory(Font, glyphs);
            Fill(Frames, 128, 0xF0);
            emulator.SetMemory(Text, text.Append((byte)0).ToArray());
            int data = Frames + 3 * 5;          // from the sixth pixel row
            Run("Harness_SpriteText", (byte)(data & 0xFF), (byte)(data >> 8), Text & 0xFF, Text >> 8);

            var want = Enumerable.Repeat((byte)0xF0, 128).ToArray();
            for (int c = 0; c < Math.Min(6, text.Length); c++)      // (a seventh is ignored)
                for (int row = 0; row < 8; row++)
                    want[15 + row * 3 + c % 3 + c / 3 * 64] ^= glyphs[text[c] * 8 + row];
            for (int i = 0; i < 128; i++)
                Assert.That(Ram(Frames + i), Is.EqualTo(want[i]), $"text of {text.Length}, byte {i}");
        }
    }

    [Test]
    public void DrawImage_Decodes_Zx0_Planes_As_The_Compiler_Writes_Them()
    {
        // The same images, run through the compiler's re-encoding
        // (Compiler/ImageZx0.cs): contiguous planes become ZX0 where smaller.
        int zx0Planes = 0;
        for (int index = 0; index < cases.Count; index++)
        {
            var payload = Compiler.ImagePayload.Recompress(cases[index].Payload, out int zx0);
            zx0Planes += System.Numerics.BitOperations.PopCount((uint)zx0);
            DrawAndCheck(cases[index], payload, ImageData, index);
        }
        Assert.That(zx0Planes, Is.GreaterThan(5), "the test images must make the compiler pick ZX0 for some planes");
    }

    [Test]
    public void DrawImage_Zx0_Handles_Long_Copies_Far_Offsets_And_Literal_Runs()
    {
        // A full-screen hi-res image: a 3000-byte empty band (copies longer
        // than a page), a block repeated 4000 bytes later (offsets with
        // several high-part bits) and a band of noise (long literal runs).
        var rnd = new Random(3);
        var bitmap = new byte[8000];
        rnd.NextBytes(bitmap);
        Array.Fill(bitmap, (byte)0, 1000, 3000);
        Array.Copy(bitmap, 200, bitmap, 4200, 600);
        var matrix = Enumerable.Range(0, 1000).Select(i => (byte)(0x10 + i / 100)).ToArray();
        var payload = new List<byte> { 0x03 };
        payload.AddRange(LiteralStream(bitmap));
        payload.AddRange(LiteralStream(matrix));
        var zx0Payload = Compiler.ImagePayload.Recompress(payload.ToArray(), out int zx0);
        Assert.That(zx0, Is.EqualTo(0x18));

        var c = new ImageCase
        {
            X = 0, Y = 0, Cols = 40, Rows = 25,
            BitmapBytes = Enumerable.Range(0, 8000).ToDictionary(i => i, i => bitmap[i]),
            MatrixBytes = Enumerable.Range(0, 1000).ToDictionary(i => i, i => matrix[i]),
            ColourBytes = new Dictionary<int, byte>(),
        };
        DrawAndCheck(c, zx0Payload, 0x5000, 0);
    }

    [Test]
    public void DrawImage_Reads_An_Image_Under_The_Io_Area_With_All_Ram_Banked_In()
    {
        // [RawImage(UnderIoArea = true)]: the stream sits at $D000-$DFFF.
        // SimpleEmulator does not model the I/O chips, so what is checked is
        // the banking: every stream byte is fetched with $01 = $04 (RAM
        // everywhere), never with the I/O area (or the KERNAL) in.
        int checkedCases = 0;
        for (int index = 0; index < cases.Count; index++)
        {
            var c = cases[index];
            // A colour RAM plane needs the I/O area. And the emulator's
            // memory is flat: a stream must end below $D800, the colour RAM.
            if ((c.Payload[0] & 4) != 0 || c.Payload.Length > 0x800)
                continue;
            foreach (var payload in new[] { c.Payload, Compiler.ImagePayload.Recompress(c.Payload, out _) })
            {
                var ports = DrawAndCheck(c, payload, 0xD000, index);
                Assert.That(ports, Is.EquivalentTo(new byte[] { 0x04 }), $"case {index}: $01 while reading the stream");
            }
            checkedCases++;
        }
        Assert.That(checkedCases, Is.GreaterThan(1));

        // An image anywhere else is read with the KERNAL out and I/O in.
        var ordinary = DrawAndCheck(cases[0], cases[0].Payload, ImageData, 0);
        Assert.That(ordinary, Is.EquivalentTo(new byte[] { 0x05 }));
    }

    // A c64img.py stream of literal runs only.
    static List<byte> LiteralStream(byte[] data)
    {
        var s = new List<byte>();
        for (int i = 0; i < data.Length; i += 63)
        {
            int n = Math.Min(63, data.Length - i);
            s.Add((byte)n);
            s.AddRange(data.Skip(i).Take(n));
        }
        s.Add(0);
        return s;
    }

    [Test]
    public void Test_Vectors_Exercise_Matches_Skips_And_Long_Offsets()
    {
        // Guards the test itself: the images must make the compressor use
        // every token kind, or the decoder's paths are not all covered.
        bool literal = false, repeat = false, skip = false, shortMatch = false, longMatch = false;
        foreach (var c in cases)
        {
            int planes = c.Payload[0];
            int pos = 1;
            for (int plane = 0; plane < 3; plane++)
            {
                if ((planes & (1 << plane)) == 0)
                    continue;
                while (true)
                {
                    int t = c.Payload[pos++];
                    if (t == 0) break;
                    if (t < 0x40) { literal = true; pos += t; }
                    else if (t < 0x60) repeat = true;
                    else if (t < 0x80) { skip = true; pos++; }
                    else if (t < 0xC0) { shortMatch = true; pos++; }
                    else { longMatch = true; pos += 2; }
                }
            }
            Assert.That(pos, Is.EqualTo(c.Payload.Length));
        }
        Assert.That(new[] { literal, repeat, skip, shortMatch, longMatch }, Is.All.True,
            "literal / repeat / skip / short match / long match");
    }

    [Test]
    public void SetPixel_Keeps_The_Other_Bits_Of_A_Byte_Under_The_Kernal_Rom()
    {
        Fill(Bitmap, 8000, 0);
        Run("Harness_SetPixel", 0, 1);     // multicolour is off in the harness: hi-res bits
        Run("Harness_SetPixel", 5, 1);
        Run("Harness_SetPixel", 7, 1);
        // Without banking the ROM out, each read-modify-write would have
        // started from the ROM's byte at $E001 instead of the bits set so far.
        Assert.That(Ram(Bitmap + 1), Is.EqualTo(0x85));
        Assert.That(emulator.GetMemory(Bitmap + 1), Is.Not.EqualTo(0x85), "the emulator should be showing ROM here again");
        Assert.That(emulator.GetMemory(1) & 7, Is.EqualTo(6));
    }

    [Test]
    public void SetCellColors_Fills_Exactly_The_Rectangle()
    {
        Fill(Matrix, 1000, 0x11);
        Fill(ColorRam, 1000, 0x02);
        Run("Harness_SetCellColors", 37, 22, 3, 3, 0xAB, 0x0C);
        for (int row = 0; row < 25; row++)
            for (int col = 0; col < 40; col++)
            {
                bool inside = col >= 37 && row >= 22;
                Assert.That(emulator.GetMemory(Matrix + row * 40 + col), Is.EqualTo(inside ? 0xAB : 0x11), $"matrix ({col},{row})");
                Assert.That(emulator.GetMemory(ColorRam + row * 40 + col), Is.EqualTo(inside ? 0x0C : 0x02), $"colour RAM ({col},{row})");
            }
    }

    [Test]
    public void SetCellColors_With_An_Empty_Rectangle_Does_Nothing()
    {
        Fill(Matrix, 1000, 0x11);
        Fill(ColorRam, 1000, 0x02);
        Run("Harness_SetCellColors", 5, 5, 0, 3, 0xAB, 0x0C);
        Run("Harness_SetCellColors", 5, 5, 3, 0, 0xAB, 0x0C);
        for (int i = 0; i < 1000; i++)
        {
            Assert.That(emulator.GetMemory(Matrix + i), Is.EqualTo(0x11));
            Assert.That(emulator.GetMemory(ColorRam + i), Is.EqualTo(0x02));
        }
    }

    [Test]
    public void RemapCellColors_Maps_Both_Matrix_Nibbles_And_Colour_Ram()
    {
        var table = new byte[16];
        for (int i = 0; i < 16; i++)
            table[i] = (byte)((i * 7 + 3) & 15);       // a permutation of 0..15
        emulator.SetMemory(Table, table);
        var rnd = new Random(7);
        var matrix = new byte[1000];
        var colour = new byte[1000];
        rnd.NextBytes(matrix);
        rnd.NextBytes(colour);                         // high nibbles: junk, as on the real chip
        emulator.SetMemory(Matrix, matrix);
        emulator.SetMemory(ColorRam, colour);

        Run("Harness_RemapCellColors", 2, 1, 38, 24);
        for (int row = 0; row < 25; row++)
            for (int col = 0; col < 40; col++)
            {
                int i = row * 40 + col;
                bool inside = col >= 2 && row >= 1;
                byte m = matrix[i];
                byte wantM = inside ? (byte)((table[m >> 4] << 4) | table[m & 15]) : m;
                Assert.That(emulator.GetMemory(Matrix + i), Is.EqualTo(wantM), $"matrix ({col},{row})");
                int wantC = inside ? table[colour[i] & 15] : colour[i] & 15;
                Assert.That(emulator.GetMemory(ColorRam + i) & 15, Is.EqualTo(wantC), $"colour RAM ({col},{row})");
            }
    }

    // Reverses a byte's pixels: four multicolour pixel pairs, or eight hi-res bits.
    static byte Reversed(byte b, bool multiColor)
    {
        int r = 0;
        if (multiColor)
            for (int i = 0; i < 4; i++)
                r |= ((b >> (i * 2)) & 3) << (6 - i * 2);
        else
            for (int i = 0; i < 8; i++)
                r |= ((b >> i) & 1) << (7 - i);
        return (byte)r;
    }

    [TestCase(true, 0, 0, 40, 21)]
    [TestCase(false, 0, 0, 40, 21)]
    [TestCase(true, 3, 2, 7, 5)]       // odd width: the middle column stays
    [TestCase(false, 30, 20, 10, 5)]
    [TestCase(true, 38, 24, 2, 1)]
    public void MirrorCells_Copies_The_Left_Half_Reversed_And_Touches_Nothing_Else(bool multiColor, int x, int y, int w, int h)
    {
        var rnd = new Random(11);
        var bitmap = new byte[8000];
        var matrix = new byte[1000];
        var colour = new byte[1000];
        rnd.NextBytes(bitmap);
        rnd.NextBytes(matrix);
        rnd.NextBytes(colour);
        emulator.SetMemory(Bitmap, bitmap);
        emulator.SetMemory(Matrix, matrix);
        emulator.SetMemory(ColorRam, colour);
        emulator.SetMemory(Label("graphics_multicolor_active"), new byte[] { (byte)(multiColor ? 1 : 0) });

        Run("Harness_MirrorCells", (byte)x, (byte)y, (byte)w, (byte)h);

        for (int row = 0; row < 25; row++)
            for (int col = 0; col < 40; col++)
            {
                int i = row * 40 + col;
                bool written = row >= y && row < y + h && col >= x + (w + 1) / 2 && col < x + w;
                int from = written ? row * 40 + (x + (x + w - 1 - col)) : i;
                Assert.That(emulator.GetMemory(Matrix + i), Is.EqualTo(matrix[from]), $"matrix ({col},{row})");
                Assert.That(emulator.GetMemory(ColorRam + i) & 15, Is.EqualTo(colour[from] & 15), $"colour RAM ({col},{row})");
                for (int k = 0; k < 8; k++)
                {
                    byte want = written ? Reversed(bitmap[from * 8 + k], multiColor) : bitmap[i * 8 + k];
                    Assert.That(Ram(Bitmap + i * 8 + k), Is.EqualTo(want), $"bitmap ({col},{row}) byte {k}");
                }
            }
        Assert.That(emulator.GetMemory(1) & 7, Is.EqualTo(6), "the KERNAL ROM must be banked back in afterwards");
    }

    [TestCase(0, 0, 40, 21)]
    [TestCase(5, 3, 9, 4)]
    public void MirrorCellColors_Copies_Colours_And_Leaves_The_Pixels(int x, int y, int w, int h)
    {
        var rnd = new Random(12);
        var matrix = new byte[1000];
        var colour = new byte[1000];
        rnd.NextBytes(matrix);
        rnd.NextBytes(colour);
        Fill(Bitmap, 8000, 0x6C);
        emulator.SetMemory(Matrix, matrix);
        emulator.SetMemory(ColorRam, colour);

        Run("Harness_MirrorCellColors", (byte)x, (byte)y, (byte)w, (byte)h);

        for (int row = 0; row < 25; row++)
            for (int col = 0; col < 40; col++)
            {
                int i = row * 40 + col;
                bool written = row >= y && row < y + h && col >= x + (w + 1) / 2 && col < x + w;
                int from = written ? row * 40 + (x + (x + w - 1 - col)) : i;
                Assert.That(emulator.GetMemory(Matrix + i), Is.EqualTo(matrix[from]), $"matrix ({col},{row})");
                Assert.That(emulator.GetMemory(ColorRam + i) & 15, Is.EqualTo(colour[from] & 15), $"colour RAM ({col},{row})");
            }
        for (int i = 0; i < 8000; i++)
            Assert.That(Ram(Bitmap + i), Is.EqualTo(0x6C), $"bitmap byte {i}");
    }

    [Test]
    public void MirrorCells_With_Nothing_To_Copy_Does_Nothing()
    {
        Fill(Bitmap, 8000, 0x1B);
        Fill(Matrix, 1000, 0x12);
        Run("Harness_MirrorCells", 5, 5, 1, 3);
        Run("Harness_MirrorCells", 5, 5, 4, 0);
        for (int i = 0; i < 8000; i++)
            Assert.That(Ram(Bitmap + i), Is.EqualTo(0x1B));
        for (int i = 0; i < 1000; i++)
            Assert.That(emulator.GetMemory(Matrix + i), Is.EqualTo(0x12));
    }

    [Test]
    public void SetScrollX_Changes_Only_The_Fine_Scroll_Bits()
    {
        emulator.SetMemory(0xD016, new byte[] { 0x18 });
        Run("Harness_SetScrollX", 5);
        Assert.That(emulator.GetMemory(0xD016), Is.EqualTo(0x1D));
        Run("Harness_SetScrollX", 0);
        Assert.That(emulator.GetMemory(0xD016), Is.EqualTo(0x18));
        Run("Harness_SetScrollX", 0xFA);     // only 0-7 means anything
        Assert.That(emulator.GetMemory(0xD016), Is.EqualTo(0x1A));
    }
}
