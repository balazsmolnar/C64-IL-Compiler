using C64Lib;
using NUnit.Framework;
using Assert = C64TestFramework.Assert;

namespace Compiler.LanguageTest;

// FixedPoint.Scale256/Scale128 as compiled C# calls them; the arithmetic
// itself is covered by SimpleEmulator.Test/GraphicsFillTests.cs.
[TestFixture]
public class FixedPointTests
{
    [TestCase(1000L, 128U, 500L)]
    [TestCase(-1000L, 128U, -500L)]
    [TestCase(32767L, 255U, 32639L)]
    [TestCase(5L, 0U, 0L)]
    public void Scale256(long value, uint fraction, long expected)
    {
        if (FixedPoint.Scale256(value, fraction) != expected)
            Assert.Fail();
    }

    [TestCase(1000L, -64, -500L)]
    [TestCase(-1000L, -127, 992L)]
    [TestCase(-300L, 100, -234L)]
    public void Scale128(long value, int fraction, long expected)
    {
        if (FixedPoint.Scale128(value, fraction) != expected)
            Assert.Fail();
    }
}
