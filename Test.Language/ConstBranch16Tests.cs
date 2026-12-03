using NUnit.Framework;

namespace Compiler.LanguageTest;

// A 16-bit value compared with a constant and branched on
// (ILMethodBranchConstOptimizer's 16-bit rule, branch_*_const16 in
// asm/helper/branch.asm): every compare, with constants and values on both
// sides of a byte boundary and at the ends of the range, where `>` and `<=`
// have a fixed answer.
[TestFixture]
public class ConstBranch16Tests
{
    [TestCase(0u, ExpectedResult = 0b0010_1010)]
    [TestCase(255u, ExpectedResult = 0b0010_1010)]
    [TestCase(256u, ExpectedResult = 0b0010_0110)]
    [TestCase(299u, ExpectedResult = 0b0010_0110)]
    [TestCase(300u, ExpectedResult = 0b0001_0100)]
    [TestCase(301u, ExpectedResult = 0b0010_0101)]
    [TestCase(556u, ExpectedResult = 0b0010_0101)]
    [TestCase(65535u, ExpectedResult = 0b0010_0101)]
    public uint Unsigned_If(ulong a)
    {
        uint r = 0;
        if (a > 300)
            r |= 1;
        if (a < 300)
            r |= 2;
        if (a >= 256)
            r |= 4;
        if (a <= 255)
            r |= 8;
        if (a == 300)
            r |= 16;
        if (a != 300)
            r |= 32;
        return r;
    }

    // The ends of the range: a > 65535 never holds, a <= 65535 always does;
    // 0 at the bottom.
    [TestCase(0u, ExpectedResult = 0b0110)]
    [TestCase(1u, ExpectedResult = 0b1100)]
    [TestCase(65534u, ExpectedResult = 0b1100)]
    [TestCase(65535u, ExpectedResult = 0b1000)]
    public uint Unsigned_Ends(ulong a)
    {
        uint r = 0;
        if (a > 65535)
            r |= 1;
        if (a <= 65534)
            r |= 4;
        if (a <= 0)
            r |= 2;
        if (a >= 1)
            r |= 8;
        return r;
    }

    // Signed: the sign, not the raw bytes, orders the values.
    [TestCase(-32768, ExpectedResult = 0b0010_1010)]
    [TestCase(-301, ExpectedResult = 0b0010_1010)]
    [TestCase(-300, ExpectedResult = 0b0001_1010)]
    [TestCase(-299, ExpectedResult = 0b0010_1010)]
    [TestCase(-1, ExpectedResult = 0b0010_1010)]
    [TestCase(0, ExpectedResult = 0b0010_0100)]
    [TestCase(299, ExpectedResult = 0b0010_0100)]
    [TestCase(300, ExpectedResult = 0b0010_0101)]
    [TestCase(32767, ExpectedResult = 0b0010_0101)]
    public uint Signed_If(long a)
    {
        uint r = 0;
        if (a > 299)
            r |= 1;
        if (a < 0)
            r |= 2;
        if (a >= 0)
            r |= 4;
        if (a <= -1)
            r |= 8;
        if (a == -300)
            r |= 16;
        if (a != -300)
            r |= 32;
        return r;
    }

    [TestCase(-32768, ExpectedResult = 0b0110)]
    [TestCase(-32767, ExpectedResult = 0b1100)]
    [TestCase(32766, ExpectedResult = 0b1100)]
    [TestCase(32767, ExpectedResult = 0b1000)]
    public uint Signed_Ends(long a)
    {
        uint r = 0;
        if (a > 32767)
            r |= 1;
        if (a <= 32766)
            r |= 4;
        if (a <= -32768)
            r |= 2;
        if (a >= -32767)
            r |= 8;
        return r;
    }

    // Loop conditions: the branch back is the compare itself.
    [TestCase(0u, ExpectedResult = 300)]
    [TestCase(299u, ExpectedResult = 300)]
    [TestCase(300u, ExpectedResult = 300)]
    [TestCase(1000u, ExpectedResult = 599)]
    public ulong Unsigned_Loops(ulong a)
    {
        while (a < 300)
            a++;
        ulong b = 600;
        do
            b--;
        while (b > a);
        return b;
    }

    [TestCase(-1000, ExpectedResult = -256)]
    [TestCase(-256, ExpectedResult = -256)]
    [TestCase(5, ExpectedResult = -145)]
    public long Signed_Loops(long a)
    {
        while (a <= -257)
            a++;
        long b = a;
        while (b > -100)
            b -= 50;
        return b;
    }
}
