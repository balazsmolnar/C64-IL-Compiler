using NUnit.Framework;

namespace Compiler.LanguageTest;

// Zero-page bytes the runtime keeps live must not be among those the BASIC
// ROM's float routines write (SimpleEmulator.Test's RomZeroPageFootprintTests
// lists them). Here: a promoted local (ILMethodPromoteLocalsPass, zp_local0
// and on) stays live across a float compare, whose ROM routine (FCOMP)
// writes $24/$25; zp_local0 was $25.
[TestFixture]
public class ZeroPageCollisionTests
{
    [TestCase(1f, 2f, ExpectedResult = 10u)]
    [TestCase(2f, 1f, ExpectedResult = 5u)]
    [TestCase(-3.5f, -3.5f, ExpectedResult = 5u)]
    public uint FloatCompare_KeepsPromotedLocals(float a, float b)
    {
        uint n = 0;
        for (uint i = 0; i < 5; i++)
        {
            if (a < b)
                n += 2;
            else
                n += 1;
        }
        return n;
    }
}
