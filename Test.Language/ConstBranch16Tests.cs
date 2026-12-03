using NUnit.Framework;

namespace Compiler.LanguageTest;

// A 16-bit value compared with a constant and branched on
// (ILMethodBranchConstOptimizer's 16-bit rule, branch_*_const16 in
// asm/helper/branch.asm): every compare, with constants and values on both
// sides of a byte boundary and at the ends of the range, where `>` and `<=`
// have a fixed answer.
// Called methods (a static frame: the value has a fixed address) and static
// fields: branch_mem_const16 reads them in place (ConstBranchFusion).
static class ConstBranch16Helpers
{
    public static ulong Field;
    public static long SignedField;

    public static uint Unsigned(ulong a)
    {
        uint r = 0;
        if (a > 300)
            r |= 1;
        if (a < 256)
            r |= 2;
        if (a == 300)
            r |= 4;
        if (a != 1)
            r |= 8;
        if (a <= 65535)
            r |= 16;
        if (a > 65535)
            r |= 32;
        return r;
    }

    public static uint Signed(long a)
    {
        uint r = 0;
        if (a > -2)
            r |= 1;
        if (a <= -300)
            r |= 2;
        if (a >= 256)
            r |= 4;
        if (a < 0)
            r |= 8;
        if (a <= 32767)
            r |= 16;
        return r;
    }
}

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

    [TestCase(0u, ExpectedResult = 0b01_1010)]
    [TestCase(1u, ExpectedResult = 0b01_0010)]
    [TestCase(256u, ExpectedResult = 0b01_1000)]
    [TestCase(300u, ExpectedResult = 0b01_1100)]
    [TestCase(301u, ExpectedResult = 0b01_1001)]
    [TestCase(65535u, ExpectedResult = 0b01_1001)]
    public uint StaticFrame_Unsigned(ulong a) => ConstBranch16Helpers.Unsigned(a);

    // (a second caller: a method called from one place is inlined)
    [TestCase(300u, ExpectedResult = 0b01_1100)]
    public uint StaticFrame_Unsigned_Again(ulong a) => ConstBranch16Helpers.Unsigned(a);

    [TestCase(-32768, ExpectedResult = 0b1_1010)]
    [TestCase(-300, ExpectedResult = 0b1_1010)]
    [TestCase(-299, ExpectedResult = 0b1_1000)]
    [TestCase(-2, ExpectedResult = 0b1_1000)]
    [TestCase(-1, ExpectedResult = 0b1_1001)]
    [TestCase(255, ExpectedResult = 0b1_0001)]
    [TestCase(256, ExpectedResult = 0b1_0101)]
    [TestCase(32767, ExpectedResult = 0b1_0101)]
    public uint StaticFrame_Signed(long a) => ConstBranch16Helpers.Signed(a);

    [TestCase(0, ExpectedResult = 0b1_0001)]
    public uint StaticFrame_Signed_Again(long a) => ConstBranch16Helpers.Signed(a);

    [TestCase(255u, ExpectedResult = 0b010)]
    [TestCase(300u, ExpectedResult = 0b100)]
    [TestCase(556u, ExpectedResult = 0b001)]
    public uint StaticField_Unsigned(ulong a)
    {
        ConstBranch16Helpers.Field = a;
        uint r = 0;
        if (ConstBranch16Helpers.Field > 300)
            r |= 1;
        if (ConstBranch16Helpers.Field <= 255)
            r |= 2;
        if (ConstBranch16Helpers.Field == 300)
            r |= 4;
        return r;
    }

    [TestCase(-300, ExpectedResult = 0b110)]
    [TestCase(-1, ExpectedResult = 0b010)]
    [TestCase(0, ExpectedResult = 0b101)]
    public uint StaticField_Signed(long a)
    {
        ConstBranch16Helpers.SignedField = a;
        uint r = 0;
        if (ConstBranch16Helpers.SignedField >= 0)
            r |= 1;
        if (ConstBranch16Helpers.SignedField < 0)
            r |= 2;
        if (ConstBranch16Helpers.SignedField != -1)
            r |= 4;
        return r;
    }

    // An expression on the left: pushed, then compared (branch_*_const16).
    [TestCase(0u, 0u, ExpectedResult = 0b0010_1010)]
    [TestCase(200u, 100u, ExpectedResult = 0b0001_0100)]
    [TestCase(256u, 0u, ExpectedResult = 0b0010_0110)]
    [TestCase(300u, 1u, ExpectedResult = 0b0010_0101)]
    [TestCase(65535u, 0u, ExpectedResult = 0b0010_0101)]
    public uint Expression_Unsigned(ulong a, ulong b)
    {
        uint r = 0;
        if (a + b > 300)
            r |= 1;
        if (a + b < 300)
            r |= 2;
        if (a + b >= 256)
            r |= 4;
        if (a + b <= 255)
            r |= 8;
        if (a + b == 300)
            r |= 16;
        if (a + b != 300)
            r |= 32;
        return r;
    }

    [TestCase(-300, 0, ExpectedResult = 0b0001_1010)]
    [TestCase(-1, 0, ExpectedResult = 0b0010_1010)]
    [TestCase(0, 0, ExpectedResult = 0b0010_0100)]
    [TestCase(200, 100, ExpectedResult = 0b0010_0101)]
    [TestCase(32767, 0, ExpectedResult = 0b0010_0101)]
    public uint Expression_Signed(long a, long b)
    {
        uint r = 0;
        if (a + b > 299)
            r |= 1;
        if (a + b < 0)
            r |= 2;
        if (a + b >= 0)
            r |= 4;
        if (a + b <= -1)
            r |= 8;
        if (a + b == -300)
            r |= 16;
        if (a + b != -300)
            r |= 32;
        return r;
    }

    [TestCase(65535u, 0u, ExpectedResult = 0b1000)]
    [TestCase(0u, 0u, ExpectedResult = 0b0110)]
    public uint Expression_Ends(ulong a, ulong b)
    {
        uint r = 0;
        if (a + b > 65535)
            r |= 1;
        if (a + b <= 65534)
            r |= 4;
        if (a + b <= 0)
            r |= 2;
        if (a + b >= 1)
            r |= 8;
        return r;
    }
}
