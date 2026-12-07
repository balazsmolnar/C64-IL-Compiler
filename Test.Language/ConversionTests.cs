using NUnit.Framework;

namespace Compiler.LanguageTest;

// float -> int truncates toward zero, as C# does (the ROM's own conversion
// rounds down: asm/helper/float.asm's Float_ToInt), and int -> long copies
// the sign (OpConv_8_16's #conv_i8_16), uint -> long does not.
[TestFixture]
public class ConversionTests
{
    [TestCase(5.5f, ExpectedResult = 5)]
    [TestCase(-5.5f, ExpectedResult = -5)]
    [TestCase(-0.5f, ExpectedResult = 0)]
    [TestCase(-127.9f, ExpectedResult = -127)]
    [TestCase(0f, ExpectedResult = 0)]
    public int FloatToInt(float a) => (int)a;

    // A local widened on its own (ILMethodWiden8To16Optimizer's case)...
    [TestCase(-1, ExpectedResult = -1L)]
    [TestCase(-127, ExpectedResult = -127L)]
    [TestCase(127, ExpectedResult = 127L)]
    public long IntToLong(int a)
    {
        int b = a;
        return b;
    }

    // ...and the result of an operation (#conv_i8_16).
    [TestCase(-3, 2, ExpectedResult = -1L)]
    [TestCase(3, 2, ExpectedResult = 5L)]
    public long SumToLong(int a, int b) => (long)(a + b);

    [TestCase(255u, ExpectedResult = 255L)]
    [TestCase(128u, ExpectedResult = 128L)]
    public long UintToLong(uint a) => a;

    // An array's Length (an int) meeting a uint is widened to long, and must
    // not be taken as negative from 128 on.
    static uint[] array_;

    [TestCase(200u, ExpectedResult = 200u)]
    [TestCase(130u, ExpectedResult = 130u)]
    public uint LoopOverLongByteArray(uint length)
    {
        array_ = new uint[length];
        uint count = 0;
        for (uint i = 0; i < array_.Length; i++)
            count++;
        return count;
    }

    // The demo's table rounding: float -> int -> long.
    [TestCase(-5.02f, ExpectedResult = -5L)]
    [TestCase(79.6f, ExpectedResult = 80L)]
    public long RoundToLong(float value)
    {
        bool negative = value < 0f;
        return (int)(negative ? value - 0.5f : value + 0.5f);
    }
}
