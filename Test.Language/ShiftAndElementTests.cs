using NUnit.Framework;

namespace Compiler.LanguageTest;

// Right shifts of signed values are arithmetic (the sign copied in), as in
// C#: #sar_shift_const8/16 for constant counts, #shift_right_signed8 for a
// count known at run time. A byte is promoted to int by C# (Roslyn emits
// the signed shr), but is never negative: it still shifts logically.
// 16-bit values shift left by any constant up to 15, and a shift by a
// count of 0 at run time leaves the value as it is.
[TestFixture]
public class SignedShiftTests
{
    [TestCase(-8, ExpectedResult = -4)]
    [TestCase(-1, ExpectedResult = -1)]
    [TestCase(100, ExpectedResult = 50)]
    [TestCase(-127, ExpectedResult = -64)]
    public int Half(int a) => a >> 1;

    [TestCase(-127, ExpectedResult = -16)]
    [TestCase(127, ExpectedResult = 15)]
    [TestCase(-100, ExpectedResult = -13)]
    public int ShiftBy3Or7(int a) => (a >> 7) + (a >> 3) - (a >> 7);

    [TestCase(-8, 1, ExpectedResult = -4)]
    [TestCase(-127, 7, ExpectedResult = -1)]
    [TestCase(64, 2, ExpectedResult = 16)]
    [TestCase(-5, 0, ExpectedResult = -5)]
    [TestCase(5, 0, ExpectedResult = 5)]
    public int ByVariable(int a, int n) => a >> n;

    [TestCase(200u, 0, ExpectedResult = 200u)]
    [TestCase(200u, 3, ExpectedResult = 25u)]
    public uint UnsignedByVariable(uint a, int n) => a >> n;

    [TestCase(3u, 0, ExpectedResult = 3u)]
    [TestCase(3u, 4, ExpectedResult = 48u)]
    public uint LeftByVariable(uint a, int n) => a << n;

    // (The test framework passes no byte arguments: through a byte field.)
    static byte Byte;

    [TestCase(200u, ExpectedResult = 100)]
    [TestCase(255u, ExpectedResult = 127)]
    public int ByteHalf(uint a)
    {
        Byte = (byte)a;
        return (Byte >> 1) - (Byte >> 2) + (Byte >> 2);
    }

    [TestCase(-1000L, ExpectedResult = -125L)]
    [TestCase(-300L, ExpectedResult = -38L)]
    [TestCase(1000L, ExpectedResult = 125L)]
    public long Long3(long a) => a >> 3;

    [TestCase(-300L, ExpectedResult = -19L)]
    [TestCase(-32768L, ExpectedResult = -2048L)]
    public long Long4(long a) => a >> 4;

    [TestCase(0x1234L, ExpectedResult = 0x12L)]
    [TestCase(-2L, ExpectedResult = -1L)]
    [TestCase(-512L, ExpectedResult = -2L)]
    public long Long8(long a) => a >> 8;

    [TestCase(-4096L, ExpectedResult = -1L)]
    [TestCase(0x7FFFL, ExpectedResult = 7L)]
    [TestCase(-32768L, ExpectedResult = -8L)]
    public long Long12And15(long a) => (a >> 12) + (a >> 15) - (a >> 15);

    [TestCase(0x00ABUL, ExpectedResult = 0xAB00UL)]
    [TestCase(0x1234UL, ExpectedResult = 0x3400UL)]
    public ulong Left8(ulong a) => a << 8;

    [TestCase(0x1234UL, ExpectedResult = 0x4000UL)]
    [TestCase(3UL, ExpectedResult = 0x3000UL)]
    public ulong Left12(ulong a) => a << 12;

    [TestCase(1UL, ExpectedResult = 0x8000UL)]
    [TestCase(2UL, ExpectedResult = 0UL)]
    public ulong Left15(ulong a) => a << 15;

    [TestCase(0x1234UL, ExpectedResult = 0x91A0UL)]
    [TestCase(0xFFFFUL, ExpectedResult = 0xFFF8UL)]
    public ulong Left3(ulong a) => a << 3;

    [TestCase(-3L, ExpectedResult = -48L)]
    public long LongLeft4(long a) => a << 4;
}

// a[i] op= x and a[i]++: Roslyn takes the element's address
// (ElementAddressSupport keeps it as the array and the index).
static class ElementHelpers
{
    public static uint[] Bytes = { 10, 20, 30 };
    public static long[] Words = { 1000, -5, 7 };
    public static int[] Signed = { -3, 4 };

    public static uint Bump(uint i, uint x)
    {
        Bytes[i] += x;
        Bytes[i]++;
        return Bytes[i];
    }
}

[TestFixture]
public class ElementCompoundTests
{
    [TestCase(1u, 5u, ExpectedResult = 26u)]
    [TestCase(2u, 250u, ExpectedResult = 25u)]
    public uint AddAndIncrement(uint i, uint x)
    {
        ElementHelpers.Bytes[1] = 20;
        ElementHelpers.Bytes[2] = 30;
        return ElementHelpers.Bump(i, x);
    }

    [TestCase(0u, 300L, ExpectedResult = 700L)]
    [TestCase(1u, 10L, ExpectedResult = -15L)]
    public long Subtract16(uint i, long x)
    {
        long[] w = { 1000, -5 };
        w[i] -= x;
        return w[i];
    }

    // As an expression: the value stored.
    [TestCase(3u, ExpectedResult = 13u)]
    public uint AsExpression(uint x)
    {
        uint[] a = { 10, 0 };
        uint r = a[0] += x;
        return r + a[1];
    }

    // Postfix: the value before.
    [TestCase(ExpectedResult = 11u)]
    public uint PostIncrementValue()
    {
        uint[] a = { 5 };
        uint before = a[0]++;
        return before + a[0] * 0 + (a[0] == 6 ? 6u : 0u);
    }

    // One inside the other's value.
    [TestCase(ExpectedResult = 14u)]
    public uint Nested()
    {
        uint[] a = { 1, 2 };
        uint[] b = { 10 };
        a[1] += b[0] += a[0];
        return a[1] + a[0] * 0 + (b[0] == 11 ? 1u : 100u);
    }

    // The index is evaluated once.
    [TestCase(ExpectedResult = 7u)]
    public uint IndexOnce()
    {
        uint[] a = { 0, 0, 0 };
        uint k = 0;
        a[++k] += 7;
        return a[1] + a[2] + (k == 1 ? 0u : 100u);
    }

    [TestCase(ExpectedResult = -1)]
    public int SignedShiftAssign()
    {
        int[] s = { -3, 4 };
        s[0] >>= 2;
        return s[0];
    }

    [TestCase(ExpectedResult = 4.5f)]
    public float FloatElement()
    {
        float[] f = { 1.5f, 0f };
        f[0] *= 3f;
        return f[0];
    }
}
