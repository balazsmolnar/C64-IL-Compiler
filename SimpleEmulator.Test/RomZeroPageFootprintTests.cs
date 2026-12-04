using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Compiler;

namespace SimpleEmulator.Test;

// Which zero-page bytes the BASIC ROM routines behind float/MathF (asm/
// helper/float.asm) write, measured: each runs on many operands with zero
// page filled with three different patterns, and every byte that changed is
// recorded. The runtime keeps some bytes live across these calls (the
// evaluation stack pointer, the heap pointer, promoted locals, the float
// operands, the saved return address); none of them may be in the set.
// Three were once (zp_local0 at $25, the interrupt-vector stash at $47 and
// the saved IRQ vector at $52, see asm/helper/zeropage.asm), each found only
// as a corrupted value.
[TestFixture]
public class RomZeroPageFootprintTests
{
    private const int Code = 0x0900, OperandA = 0x0950, OperandB = 0x0960, Out = 0x0970;

    private static readonly float[] Values =
        { 0f, 1f, -1f, 0.5f, 3.14159f, -1234.5f, 1e-10f, 1e10f, 65535f, -0.001f, 7f, 100f };

    // The ROM entry points float.asm calls, each with its calling shape:
    // FAC1 holds operand A (MOVFM) before the call.
    private static readonly Dictionary<string, Func<int, byte[]>> Routines = new()
    {
        ["FADD"] = _ => Call(0xB867, OperandB),
        ["FSUB"] = _ => Call(0xB850, OperandB),
        ["FMULT"] = _ => Call(0xBA28, OperandB),
        ["FDIV"] = _ => Call(0xBB0F, OperandB),
        ["FCOMP"] = _ => Call(0xBC5B, OperandB),
        ["MOVFM"] = _ => Call(0xBBA2, OperandB),
        ["MOVMF"] = _ => new byte[] { 0xA2, Out & 0xFF, 0xA0, Out >> 8, 0x20, 0xD4, 0xBB, 0x00 },
        ["ROUND"] = _ => new byte[] { 0x20, 0x1B, 0xBC, 0x00 },
        ["GIVAYF"] = i => new byte[] { 0xA9, (byte)(i * 37), 0xA0, (byte)(i * 91), 0x20, 0x91, 0xB3, 0x00 },
        ["FOUT"] = _ => new byte[] { 0x20, 0xDD, 0xBD, 0x00 },
        ["SQR"] = _ => new byte[] { 0x20, 0x71, 0xBF, 0x00 },
        ["SIN"] = _ => new byte[] { 0x20, 0x6B, 0xE2, 0x00 },
        ["COS"] = _ => new byte[] { 0x20, 0x64, 0xE2, 0x00 },
    };

    private static byte[] Call(int routine, int operand) =>
        new byte[] { 0xA9, (byte)(operand & 0xFF), 0xA0, (byte)(operand >> 8), 0x20, (byte)(routine & 0xFF), (byte)(routine >> 8), 0x00 };

    private static SortedSet<int> Footprint(string name)
    {
        var written = new SortedSet<int>();
        for (int i = 0; i < Values.Length; i++)
            foreach (byte fill in new byte[] { 0x00, 0xFF, 0xA5 })
            {
                var e = new Emulator();
                for (int a = 0x02; a < 0x100; a++)
                    e.SetMemory(a, fill);
                float a1 = Values[i], b1 = Values[(i * 5 + 3) % Values.Length];
                if (name == "SQR")
                    a1 = Math.Abs(a1);
                e.SetMemory(OperandA, Mflpt.ToBytes(a1));
                e.SetMemory(OperandB, Mflpt.ToBytes(b1));
                e.SetMemory(Code, 0xA9, OperandA & 0xFF, 0xA0, OperandA >> 8, 0x20, 0xA2, 0xBB, 0x00); // MOVFM A
                e.Start(Code);
                var before = Enumerable.Range(0, 0x100).Select(a => e.GetMemory(a)).ToArray();
                e.SetMemory(Code, Routines[name](i));
                e.Start(Code);
                for (int a = 0x02; a < 0x100; a++)
                    if (e.GetMemory(a) != before[a])
                        written.Add(a);
            }
        return written;
    }

    // The bytes the runtime keeps live across a ROM float call, by their
    // names in asm/helper/zeropage.asm.
    private static Dictionary<int, string> LiveAcrossRomCalls()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "asm", "helper", "zeropage.asm")))
            dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "asm/helper/zeropage.asm not found above the test directory");
        var equates = new Dictionary<string, int>();
        foreach (var line in File.ReadAllLines(Path.Combine(dir.FullName, "asm", "helper", "zeropage.asm")))
        {
            var m = Regex.Match(line, @"^(\w+)\s*=\s*\$([0-9a-fA-F]+)\b");
            if (m.Success)
                equates[m.Groups[1].Value] = Convert.ToInt32(m.Groups[2].Value, 16);
        }
        var live = new Dictionary<int, string>();
        void Add(string name, int bytes)
        {
            Assert.That(equates.ContainsKey(name), $"{name} missing from zeropage.asm");
            for (int k = 0; k < bytes; k++)
                if (equates[name] + k < 0x100)
                    live[equates[name] + k] = k == 0 ? name : $"{name}+{k}";
        }
        Add("stackPointer", 1);
        Add("heapPointer", 2);
        Add("zp_tmp1_low", 2);      // the float routine's own return address
        Add("zp_flt_a", 5);
        Add("zp_flt_b", 5);
        foreach (var local in equates.Keys.Where(n => Regex.IsMatch(n, @"^zp_local\d$")))
            Add(local, 1);
        return live;
    }

    [TestCase("FADD")]
    [TestCase("FSUB")]
    [TestCase("FMULT")]
    [TestCase("FDIV")]
    [TestCase("FCOMP")]
    [TestCase("MOVFM")]
    [TestCase("MOVMF")]
    [TestCase("ROUND")]
    [TestCase("GIVAYF")]
    [TestCase("FOUT")]
    [TestCase("SQR")]
    [TestCase("SIN")]
    [TestCase("COS")]
    public void LeavesLiveBytesAlone(string routine)
    {
        var live = LiveAcrossRomCalls();
        var hit = Footprint(routine).Where(live.ContainsKey).Select(a => $"${a:x2} ({live[a]})").ToList();
        Assert.That(hit, Is.Empty, $"{routine} writes bytes the runtime keeps live");
    }

    // The whole measured set, as zeropage.asm quotes it. Also: nothing at
    // $73 and above, so BASIC's CHRGET ($73-$8a) and the rest are untouched.
    [Test]
    public void FootprintIsAsDocumented()
    {
        var all = new SortedSet<int>(Routines.Keys.SelectMany(Footprint));
        var expected = new[] { 0x07, 0x0d, 0x12, 0x47 }
            .Concat(Enumerable.Range(0x22, 9))
            .Concat(Enumerable.Range(0x4e, 5))
            .Concat(Enumerable.Range(0x56, 0x1d));
        Assert.That(all, Is.EquivalentTo(expected));
    }
}
