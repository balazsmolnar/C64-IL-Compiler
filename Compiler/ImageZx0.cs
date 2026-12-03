using System;
using System.Collections.Generic;

namespace Compiler;

// Re-encodes the planes of a tools/c64img.py image payload with ZX0 where
// that is smaller (see ILRawAssemblyPass.WriteImageEntry).
//
// c64img.py writes one "LZ with skips" stream per plane: byte-aligned
// tokens, fast to decode, able to skip over cells the image leaves alone.
// For pictures the bit-oriented ZX0 format is 20-30% smaller, but it has no
// skip, so only a plane the image writes in one unbroken run from its first
// byte (a full-width image without transparent cells) can use it. The
// payload's flags byte then gets bit 3 / 4 / 5 (bitmap / matrix / colour
// stream is ZX0) next to bits 0-2 (plane present); Screen_DrawImage in
// asm/C64Graphics.asm picks the decoder per plane.
static class ImagePayload
{
    public const int PlaneBits = 0x07;
    public const int Zx0Shift = 3;

    // Returns the payload with every plane that gets smaller as ZX0
    // re-encoded; zx0Planes = the bits 3-5 it set (0: payload unchanged).
    public static byte[] Recompress(byte[] payload, out int zx0Planes)
    {
        zx0Planes = 0;
        int flags = payload[0];
        var output = new List<byte> { (byte)flags };
        int pos = 1;
        for (int plane = 0; plane < 3; plane++)
        {
            if ((flags & (1 << plane)) == 0)
                continue;
            int start = pos;
            var written = LzDecode(payload, ref pos);
            byte[] data = Contiguous(written);
            byte[] zx0 = data == null ? null : Zx0.Encode(data);
            if (zx0 != null && zx0.Length < pos - start)
            {
                int end = 0;
                if (!Zx0.Decode(zx0, ref end).AsSpan().SequenceEqual(data) || end != zx0.Length)
                    throw new InvalidOperationException("internal error: a ZX0 image stream does not round-trip");
                output.AddRange(zx0);
                zx0Planes |= 1 << (plane + Zx0Shift);
            }
            else
            {
                for (int i = start; i < pos; i++)
                    output.Add(payload[i]);
            }
        }
        if (pos != payload.Length)
            throw new InvalidOperationException("trailing bytes after the last plane");
        output[0] = (byte)(flags | zx0Planes);
        return output.ToArray();
    }

    // The bytes of a plane written as 0, 1, 2, ... n-1 (nothing skipped), or
    // null.
    static byte[] Contiguous(Dictionary<int, byte> written)
    {
        var data = new byte[written.Count];
        for (int a = 0; a < data.Length; a++)
        {
            if (!written.TryGetValue(a, out data[a]))
                return null;
        }
        return data.Length == 0 ? null : data;
    }

    // Model of Image_Lz_Decode (and of c64img.py's lz_decode): address ->
    // byte, address 0 = the image's top-left byte of the plane.
    public static Dictionary<int, byte> LzDecode(byte[] stream, ref int pos)
    {
        var mem = new Dictionary<int, byte>();
        int dst = 0, off = 0;
        while (true)
        {
            int t = stream[pos++];
            if (t == 0)
                return mem;
            if (t < 0x40)
            {
                for (int k = 0; k < t; k++)
                    mem[dst++] = stream[pos++];
            }
            else if (t < 0x60)
            {
                Copy(mem, ref dst, off, (t & 0x1F) + 2);
            }
            else if (t < 0x80)
            {
                dst += ((t & 0x1F) << 8) | stream[pos++];
            }
            else
            {
                int length;
                if (t < 0xC0)
                {
                    length = (t & 0x3F) + 2;
                    off = stream[pos++] + 1;
                }
                else
                {
                    length = (t & 0x3F) + 3;
                    off = stream[pos] | (stream[pos + 1] << 8);
                    pos += 2;
                }
                Copy(mem, ref dst, off, length);
            }
        }
    }

    static void Copy(Dictionary<int, byte> mem, ref int dst, int off, int length)
    {
        for (int k = 0; k < length; k++, dst++)
        {
            if (!mem.TryGetValue(dst - off, out var b))
                throw new InvalidOperationException("an image stream refers to a byte it did not write");
            mem[dst] = b;
        }
    }
}

// ZX0 (Einar Saukas' format, version 2 layout) with an optimal parse, after
// the reference compressor. One difference: the offset's high part is stored
// as plain Elias gamma bits, not inverted (the inversion only speeds up the
// Z80 decoder). The stream, as Image_Zx_Decode reads it:
//
//   bits come MSB first from "bit bytes", each placed in the stream where
//   its first bit is needed; Elias gamma: value = 1, then while the next bit
//   is 0: value = value * 2 + next bit.
//   The first block is literals, without a leading flag bit. After that:
//     after literals:  0 -> copy from the last offset, 1 -> new offset
//     after a copy:    0 -> literals,                  1 -> new offset
//   literals:        gamma length, then the bytes
//   last offset:     gamma length
//   new offset:      gamma hi (= (offset - 1) / 128 + 1; 256 = end of stream),
//                    a byte ((offset - 1) % 128) * 2 + b, where b is the
//                    first bit of gamma (length - 1)
//   The last offset starts at 1. A copy reads from (destination - offset),
//   forwards, so it may overlap what it writes.
static class Zx0
{
    const int InitialOffset = 1;
    const int MaxOffset = 32640;

    sealed class Block
    {
        public readonly int Bits, Index, Offset;
        public readonly Block Chain;
        public Block(int bits, int index, int offset, Block chain)
        {
            Bits = bits;
            Index = index;
            Offset = offset;
            Chain = chain;
        }
    }

    static int GammaBits(int value)
    {
        int bits = 1;
        while (value > 1)
        {
            bits += 2;
            value >>= 1;
        }
        return bits;
    }

    // Block.Index: the last input byte the block covers; Offset 0 = literals.
    static Block Optimize(byte[] input)
    {
        int n = input.Length;
        int window = Math.Min(n, MaxOffset);
        var lastLiteral = new Block[window + 1];
        var lastMatch = new Block[window + 1];
        var matchLength = new int[window + 1];
        var optimal = new Block[n];
        var bestLength = new int[n + 2];
        bestLength[2] = 2;
        lastMatch[InitialOffset] = new Block(-1, -1, InitialOffset, null);

        for (int index = 0; index < n; index++)
        {
            int bestLengthSize = 2;
            int maxOffset = Math.Max(1, Math.Min(index, window));
            for (int offset = 1; offset <= maxOffset; offset++)
            {
                if (index != 0 && index >= offset && input[index] == input[index - offset])
                {
                    // copy from the last offset
                    if (lastLiteral[offset] != null)
                    {
                        int length = index - lastLiteral[offset].Index;
                        int bits = lastLiteral[offset].Bits + 1 + GammaBits(length);
                        lastMatch[offset] = new Block(bits, index, offset, lastLiteral[offset]);
                        if (optimal[index] == null || optimal[index].Bits > bits)
                            optimal[index] = lastMatch[offset];
                    }
                    // copy from a new offset
                    if (++matchLength[offset] > 1)
                    {
                        if (bestLengthSize < matchLength[offset])
                        {
                            int bits = optimal[index - bestLength[bestLengthSize]].Bits + GammaBits(bestLength[bestLengthSize] - 1);
                            do
                            {
                                bestLengthSize++;
                                int bits2 = optimal[index - bestLengthSize].Bits + GammaBits(bestLengthSize - 1);
                                if (bits2 <= bits)
                                {
                                    bestLength[bestLengthSize] = bestLengthSize;
                                    bits = bits2;
                                }
                                else
                                {
                                    bestLength[bestLengthSize] = bestLength[bestLengthSize - 1];
                                }
                            } while (bestLengthSize < matchLength[offset]);
                        }
                        int len = bestLength[matchLength[offset]];
                        int newBits = optimal[index - len].Bits + 8 + GammaBits((offset - 1) / 128 + 1) + GammaBits(len - 1);
                        if (lastMatch[offset] == null || lastMatch[offset].Index != index || lastMatch[offset].Bits > newBits)
                        {
                            lastMatch[offset] = new Block(newBits, index, offset, optimal[index - len]);
                            if (optimal[index] == null || optimal[index].Bits > newBits)
                                optimal[index] = lastMatch[offset];
                        }
                    }
                }
                else
                {
                    // literals
                    matchLength[offset] = 0;
                    if (lastMatch[offset] != null)
                    {
                        int length = index - lastMatch[offset].Index;
                        int bits = lastMatch[offset].Bits + 1 + GammaBits(length) + length * 8;
                        lastLiteral[offset] = new Block(bits, index, 0, lastMatch[offset]);
                        if (optimal[index] == null || optimal[index].Bits > bits)
                            optimal[index] = lastLiteral[offset];
                    }
                }
            }
        }
        return optimal[n - 1];
    }

    public static byte[] Encode(byte[] input)
    {
        if (input.Length == 0)
            throw new ArgumentException("nothing to compress", nameof(input));
        var blocks = new List<Block>();
        for (var b = Optimize(input); b != null && b.Index >= 0; b = b.Chain)
            blocks.Add(b);
        blocks.Reverse();

        var writer = new BitWriter();
        int previous = -1, lastOffset = InitialOffset;
        bool afterLiterals = false;
        foreach (var block in blocks)
        {
            int length = block.Index - previous;
            if (block.Offset == 0)
            {
                if (previous >= 0)
                    writer.Bit(false);
                writer.Gamma(length);
                for (int i = previous + 1; i <= block.Index; i++)
                    writer.Byte(input[i]);
                afterLiterals = true;
            }
            else if (afterLiterals && block.Offset == lastOffset)
            {
                writer.Bit(false);
                writer.Gamma(length);
                afterLiterals = false;
            }
            else
            {
                writer.Bit(true);
                writer.Gamma((block.Offset - 1) / 128 + 1);
                writer.Byte((byte)(((block.Offset - 1) % 128) << 1));
                writer.Backtrack();
                writer.Gamma(length - 1);
                lastOffset = block.Offset;
                afterLiterals = false;
            }
            previous = block.Index;
        }
        writer.Bit(true);
        writer.Gamma(256);
        return writer.ToArray();
    }

    sealed class BitWriter
    {
        readonly List<byte> output = new();
        int bitIndex, bitMask;
        bool backtrack;

        public void Byte(byte value) => output.Add(value);

        // The next bit goes into bit 0 of the byte just written.
        public void Backtrack() => backtrack = true;

        public void Bit(bool value)
        {
            if (backtrack)
            {
                if (value)
                    output[^1] |= 1;
                backtrack = false;
                return;
            }
            if (bitMask == 0)
            {
                bitMask = 0x80;
                bitIndex = output.Count;
                output.Add(0);
            }
            if (value)
                output[bitIndex] |= (byte)bitMask;
            bitMask >>= 1;
        }

        public void Gamma(int value)
        {
            int i = 2;
            while (i <= value)
                i <<= 1;
            i >>= 1;
            while ((i >>= 1) > 0)
            {
                Bit(false);
                Bit((value & i) != 0);
            }
            Bit(true);
        }

        public byte[] ToArray() => output.ToArray();
    }

    // Model of Image_Zx_Decode: the bytes a stream writes; pos = just past
    // the stream afterwards.
    public static byte[] Decode(byte[] stream, ref int pos)
    {
        var output = new List<byte>();
        int mask = 0, bits = 0, lastOffset = InitialOffset;
        bool backtrack = false;
        int p = pos;

        bool Bit()
        {
            if (backtrack)
            {
                backtrack = false;
                return (stream[p - 1] & 1) != 0;
            }
            if (mask == 0)
            {
                mask = 0x80;
                bits = stream[p++];
            }
            bool b = (bits & mask) != 0;
            mask >>= 1;
            return b;
        }
        int Gamma()
        {
            int value = 1;
            while (!Bit())
                value = (value << 1) | (Bit() ? 1 : 0);
            return value;
        }
        void Copy(int length)
        {
            for (int k = 0; k < length; k++)
                output.Add(output[output.Count - lastOffset]);
        }

        while (true)
        {
            int length = Gamma();                           // literals
            for (int k = 0; k < length; k++)
                output.Add(stream[p++]);
            if (!Bit())
            {
                Copy(Gamma());                              // last offset
                if (!Bit())
                    continue;
            }
            while (true)                                    // new offset
            {
                int hi = Gamma();
                if (hi == 256)
                {
                    pos = p;
                    return output.ToArray();
                }
                lastOffset = (hi - 1) * 128 + (stream[p++] >> 1) + 1;
                backtrack = true;
                Copy(Gamma() + 1);
                if (!Bit())
                    break;
            }
        }
    }
}
