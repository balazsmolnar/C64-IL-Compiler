using NUnit.Framework;

namespace Compiler.UnitTests;

// String literals go into the generated asm as 64tass .text operands
// (ILStringResourcesPass): a quote inside one is doubled and a control
// character becomes its number, or the line would not assemble.
[TestFixture]
public class StringLiteralTests
{
    [TestCase("Hello", "\"Hello\"")]
    [TestCase("LOAD\"HELLO\",8,1", "\"LOAD\"\"HELLO\"\",8,1\"")]
    [TestCase("a\nb", "\"a\",10,\"b\"")]
    [TestCase("\r\n", "13,10")]
    [TestCase("", "\"\"")]
    public void Literal_Becomes_Tass_Text(string value, string expected)
    {
        Assert.That(ILStringResourcesPass.TassText(value), Is.EqualTo(expected));
    }
}
