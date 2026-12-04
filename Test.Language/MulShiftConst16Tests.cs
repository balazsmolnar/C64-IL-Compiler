using NUnit.Framework;

namespace Compiler.LanguageTest;

// x * 2^n on 16-bit values becomes ILMethodMulConstOptimizer's
// #mul_shift_const16: asl/rol pairs up to x*32, and from x*64 on the value
// moved up a byte and shifted back right (asm/helper/arithmetic.asm).
// The results wrap at 16 bits, as everything 16-bit does here.
[TestFixture]
public class MulShiftConst16Tests
{
    [TestCase(3UL, ExpectedResult = 48UL)]
    [TestCase(0x0FFFUL, ExpectedResult = 0xFFF0UL)]
    [TestCase(0x1234UL, ExpectedResult = 0x2340UL)]
    public ulong Times16(ulong a) => a * 16UL;

    [TestCase(3UL, ExpectedResult = 96UL)]
    [TestCase(0x1234UL, ExpectedResult = 0x4680UL)]
    public ulong Times32(ulong a) => a * 32UL;

    [TestCase(1UL, ExpectedResult = 64UL)]
    [TestCase(7UL, ExpectedResult = 448UL)]
    [TestCase(0x03FFUL, ExpectedResult = 0xFFC0UL)]
    [TestCase(0x1234UL, ExpectedResult = 0x8D00UL)]
    [TestCase(0xFFFFUL, ExpectedResult = 0xFFC0UL)]
    public ulong Times64(ulong a) => a * 64UL;

    [TestCase(1UL, ExpectedResult = 128UL)]
    [TestCase(0x01FFUL, ExpectedResult = 0xFF80UL)]
    [TestCase(0x1235UL, ExpectedResult = 0x1A80UL)]
    public ulong Times128(ulong a) => a * 128UL;

    // As the Hunchback sprite frames use it: an 8-bit value widened, plus
    // a base address.
    [TestCase(0u, ExpectedResult = 0x3200UL)]
    [TestCase(7u, ExpectedResult = 0x33C0UL)]
    public ulong FrameAddress(uint frame) => 0x3200UL + frame * 64UL;
}
