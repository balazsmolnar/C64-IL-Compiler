using NUnit.Framework;

namespace Compiler.LanguageTest;

// "float local = parameter/local;" must copy all 5 bytes of the float.
// ILMethodSetVariableOptimizer's #copy_var fusion copies one byte, and once
// took floats too (they are not 16-bit): only the exponent moved.
[TestFixture]
public class FloatCopyTests
{
    [TestCase(20u, ExpectedResult = 20u)]
    [TestCase(3u, ExpectedResult = 3u)]
    public uint ParameterToLocal(uint a) => Copy(a * 1.5f, 2f);

    [TestCase(7u, ExpectedResult = 14u)]
    public uint LocalToLocal(uint a)
    {
        float x = a * 2f;
        float y = x;
        return (uint)y;
    }

    private static uint Copy(float scale, float divisor)
    {
        float c = scale;
        c = c / 1.5f;
        return (uint)(c * divisor / divisor);
    }
}
