using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Compiler.UnitTests;

// Compiler/ImageZx0.cs: the ZX0 encoder against its own model decoder, and
// the payload re-encoding the compiler applies to [RawImage] data. The 6502
// decoder is checked against the same encoder in SimpleEmulator.Test's
// GraphicsImageTests.
[TestFixture]
public class ImageZx0Tests
{
    static byte[] RoundTrip(byte[] data)
    {
        var stream = Zx0.Encode(data);
        int pos = 0;
        var back = Zx0.Decode(stream, ref pos);
        Assert.That(pos, Is.EqualTo(stream.Length), "the decoder must stop exactly at the end marker");
        Assert.That(back, Is.EqualTo(data));
        return stream;
    }

    [Test]
    public void A_Single_Byte()
    {
        RoundTrip(new byte[] { 0x42 });
    }

    [Test]
    public void Random_Bytes_Survive()
    {
        var rnd = new Random(5);
        foreach (int n in new[] { 2, 3, 17, 255, 256, 257, 1000 })
        {
            var data = new byte[n];
            rnd.NextBytes(data);
            RoundTrip(data);
        }
    }

    [Test]
    public void Long_Runs_And_Far_Offsets_Survive_And_Compress()
    {
        // 8000 bytes: a 3000-byte run (gamma lengths past 8 bits), a block
        // repeated 4000 bytes later (offsets needing several high-part
        // bits), and noise around them.
        var rnd = new Random(9);
        var data = new byte[8000];
        rnd.NextBytes(data);
        Array.Fill(data, (byte)0, 500, 3000);
        Array.Copy(data, 3600, data, 7600, 300);
        for (int i = 4000; i < 4400; i++)
            data[i] = (byte)(i % 3 == 0 ? 0x55 : 0xAA);
        var stream = RoundTrip(data);
        Assert.That(stream.Length, Is.LessThan(8000 - 3000 - 300 - 300));
    }

    [Test]
    public void Short_Patterns_Use_Overlapping_Copies()
    {
        var data = Enumerable.Range(0, 600).Select(i => (byte)(i % 7)).ToArray();
        var stream = RoundTrip(data);
        Assert.That(stream.Length, Is.LessThan(20));
    }

    // A c64img.py stream of literal runs only: the worst LZ encoding of data.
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
    public void Recompress_Turns_A_Contiguous_Plane_Into_Zx0_And_Marks_It()
    {
        var bitmap = Enumerable.Range(0, 320).Select(i => (byte)(i % 16 < 8 ? 0x55 : i)).ToArray();
        var matrix = Enumerable.Repeat((byte)0x12, 40).ToArray();
        var payload = new List<byte> { 0x03 };
        payload.AddRange(LiteralStream(bitmap));
        payload.AddRange(LiteralStream(matrix));

        var result = ImagePayload.Recompress(payload.ToArray(), out int zx0);
        Assert.That(zx0, Is.EqualTo(0x18), "both planes are ZX0 now");
        Assert.That(result[0], Is.EqualTo(0x1B));
        Assert.That(result.Length, Is.LessThan(payload.Count));
        int pos = 1;
        Assert.That(Zx0.Decode(result, ref pos), Is.EqualTo(bitmap));
        Assert.That(Zx0.Decode(result, ref pos), Is.EqualTo(matrix));
        Assert.That(pos, Is.EqualTo(result.Length));
    }

    [Test]
    public void Recompress_Leaves_A_Plane_With_A_Skip_Alone()
    {
        // Bitmap plane: 40 literal bytes, skip 100, 40 more -- ZX0 has no skip.
        var data = Enumerable.Repeat((byte)0x33, 40).ToArray();
        var payload = new List<byte> { 0x01 };
        var stream = LiteralStream(data);
        stream.RemoveAt(stream.Count - 1);
        stream.AddRange(new byte[] { 0x60, 100 });
        stream.AddRange(LiteralStream(data));
        payload.AddRange(stream);

        var result = ImagePayload.Recompress(payload.ToArray(), out int zx0);
        Assert.That(zx0, Is.EqualTo(0));
        Assert.That(result, Is.EqualTo(payload.ToArray()));
    }

    [Test]
    public void Recompress_Keeps_The_Lz_Stream_When_It_Is_Not_Larger()
    {
        // "one literal $AA, end" (3 bytes): ZX0 needs at least as many.
        var payload = new byte[] { 0x01, 0x01, 0xAA, 0x00 };
        var result = ImagePayload.Recompress(payload, out int zx0);
        Assert.That(zx0, Is.EqualTo(0));
        Assert.That(result, Is.EqualTo(payload));
    }
}
