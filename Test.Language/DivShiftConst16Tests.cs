using NUnit.Framework;

namespace Compiler.LanguageTest;

// 16-bit unsigned x / 2^n and x >> n by a constant: shifts
// (asm/helper/arithmetic.asm's div_shift_const16); from 2^8 on the high byte
// moves down and shifts on its own.
[TestFixture]
public class DivShiftConst16Tests
{
    [TestCase(0x1234UL, ExpectedResult = 0x0123UL)]
    [TestCase(0xFFFFUL, ExpectedResult = 0x0FFFUL)]
    public ulong Div16(ulong a) => a / 16UL;

    [TestCase(0x1234UL, ExpectedResult = 0x12UL)]
    [TestCase(0x00FFUL, ExpectedResult = 0UL)]
    [TestCase(0xFF00UL, ExpectedResult = 0xFFUL)]
    public ulong Div256(ulong a) => a / 256UL;

    [TestCase(0x1234UL, ExpectedResult = 0x01UL)]
    [TestCase(0xFFFFUL, ExpectedResult = 0x0FUL)]
    public ulong Div4096(ulong a) => a / 4096UL;

    [TestCase(0x8000UL, ExpectedResult = 1UL)]
    [TestCase(0x7FFFUL, ExpectedResult = 0UL)]
    public ulong Div32768(ulong a) => a / 32768UL;

    [TestCase(0x1234UL, ExpectedResult = 0x048DUL)]
    public ulong ShiftRight2(ulong a) => a >> 2;

    [TestCase(0x1234UL, ExpectedResult = 0x0048UL)]
    [TestCase(0xFFFFUL, ExpectedResult = 0x03FFUL)]
    public ulong ShiftRight6(ulong a) => a >> 6;

    [TestCase(0xABCDUL, ExpectedResult = 0xABUL)]
    public ulong ShiftRight8(ulong a) => a >> 8;

    [TestCase(0xABCDUL, ExpectedResult = 0x02UL)]
    public ulong ShiftRight14(ulong a) => a >> 14;

    // The demo's biased signed scaling: floor(value / 256) for a signed long.
    [TestCase(-300L, ExpectedResult = -2L)]
    [TestCase(300L, ExpectedResult = 1L)]
    [TestCase(-1L, ExpectedResult = -1L)]
    public long BiasedShift8(long value) => (long)((ulong)(value + 32768) / 256UL) - 128;
}
