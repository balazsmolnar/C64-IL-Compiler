using NUnit.Framework;

namespace Compiler.LanguageTest;

// Loops whose first test is known at compile time
// (ILMethodLoopEntryOptimizer drops their `jmp TEST` and falls into the
// body): every comparison it handles, nested loops, `continue` (which
// still goes through the test), a body that changes the counter, and the
// cases it must leave alone (a loop that runs zero times, a variable
// bound). Each counts the iterations; Compiler.UnitTests/
// LoopEntryOptimizerTests.cs checks which jumps go.
[TestFixture]
public class LoopEntryTests
{
    [TestCase(ExpectedResult = 10u)]
    public uint Less()
    {
        uint n = 0;
        for (int i = 0; i < 10; i++)
            n++;
        return n;
    }

    [TestCase(ExpectedResult = 45u)]
    public uint Counter_Values()
    {
        uint sum = 0;
        for (int i = 0; i < 10; i++)
            sum += (uint)i;
        return sum;
    }

    [TestCase(ExpectedResult = 10u)]
    public uint Greater_Counting_Down()
    {
        uint n = 0;
        for (int i = 10; i > 0; i--)
            n++;
        return n;
    }

    [TestCase(ExpectedResult = 8u)]
    public uint Less_Or_Equal()
    {
        uint n = 0;
        for (int i = 0; i <= 7; i++)
            n++;
        return n;
    }

    [TestCase(ExpectedResult = 6u)]
    public uint Not_Equal()
    {
        uint n = 0;
        for (int i = 3; i != 9; i++)
            n++;
        return n;
    }

    [TestCase(ExpectedResult = 32u)]
    public uint Nested()
    {
        uint n = 0;
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 8; x++)
                n++;
        return n;
    }

    [TestCase(ExpectedResult = 5u)]
    public uint Continue()
    {
        uint n = 0;
        for (int i = 0; i < 10; i++)
        {
            if ((i & 1) == 0)
                continue;
            n++;
        }
        return n;
    }

    [TestCase(ExpectedResult = 5u)]
    public uint Body_Changes_The_Counter()
    {
        uint n = 0;
        for (int i = 0; i < 10; i++)
        {
            i++;
            n++;
        }
        return n;
    }

    [TestCase(ExpectedResult = 0u)]
    public uint Runs_Zero_Times()
    {
        uint n = 0;
        for (int i = 5; i < 3; i++)
            n++;
        return n;
    }

    [TestCase(0u, ExpectedResult = 0u)]
    [TestCase(3u, ExpectedResult = 3u)]
    public uint Variable_Bound(uint count)
    {
        uint n = 0;
        for (uint i = 0; i < count; i++)
            n++;
        return n;
    }
}
