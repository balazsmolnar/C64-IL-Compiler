using NUnit.Framework;

namespace Compiler.LanguageTest;

// IL that looks like a peephole rule's pattern but isn't it: the same shape
// with a different local, parameter or field in a place the rule assumed
// was the same one. (Values stay below 128: int is 8-bit signed here.)
// Each must compile to what it says, not to the fusion
// (ILMethodIncOptimizer, ILMethodBranchIfLessOptimizer,
// ILMethodBranchIfNotEqualOptimizer, ILFieldIncrementOptimizer). Each
// helper calls Touch first: only a leaf method is inlined, and the rules
// these test don't apply to inlined code the same way.
class LookalikeCounter
{
    public static int Calls;

    public static void Touch()
    {
        Calls++;
    }

    public int A;
    public int B;

    // ldarg.0; ldarg.0; ldfld A; ldc.i4.1; add; stfld B -- not A++.
    public void SetBFromA()
    {
        LookalikeCounter.Touch();
        B = A + 1;
    }

    // ldarg.0; ldarg.1; ldfld A; ldc.i4.1; add; stfld A -- not to.A++.
    public static void CopyIncremented(LookalikeCounter to, LookalikeCounter from)
    {
        LookalikeCounter.Touch();
        to.A = from.A + 1;
    }
}

static class LookalikeHelpers
{
    // ldloc a; ldc.i4.1; add; stloc b -- not b++.
    public static int CopyPlusOne(int x)
    {
        LookalikeCounter.Touch();
        int a = x;
        int b = x * 2;
        b = a + 1;
        return a + b * 2;
    }

    // ldloc a; ldc.i4.1; sub; stloc b -- not b--.
    public static int CopyMinusOne(int x)
    {
        LookalikeCounter.Touch();
        int a = x;
        int b = x * 2;
        b = a - 1;
        return a + b * 2;
    }

    // ldloc y; ldc 10; clt; stloc c; ldloc d; brtrue -- branches on d, not
    // on y < 10.
    public static int LessThenOtherFlag(int x, bool flag)
    {
        LookalikeCounter.Touch();
        int y = x;
        bool d = flag;
        bool c = y < 10;
        if (!d)
            return c ? y : y + 20;
        return c ? y + 40 : y + 60;
    }

    // ldloc y; ldc 0; ceq; stloc c; ldloc d; brfalse -- branches on d, not
    // on y == 0.
    public static int EqualThenOtherFlag(int x, bool flag)
    {
        LookalikeCounter.Touch();
        int y = x;
        bool d = flag;
        bool c = y == 0;
        if (d)
            return c ? y + 1 : y + 20;
        return c ? y + 40 : y + 60;
    }

    // ldloc y; ldc 10; clt; stloc c; ldloc c; brtrue -- the pattern itself,
    // but c is read again afterwards, so its store must stay.
    public static int LessKeptForLater(int x)
    {
        LookalikeCounter.Touch();
        int y = x;
        bool c = y < 10;
        if (!c)
            y += 1;
        return c ? y + 40 : y + 60;
    }

    // The same with ==.
    public static int EqualKeptForLater(int x)
    {
        LookalikeCounter.Touch();
        int y = x;
        bool c = y == 0;
        if (c)
            y += 1;
        return c ? y + 40 : y + 60;
    }
}

// The flag arguments are ints: the test harness passes no bools.
[TestFixture]
public class PeepholeLookalikeTests
{
    [TestCase(3, ExpectedResult = 43)]
    [TestCase(30, ExpectedResult = 91)]
    public int ComparisonReadAgainAfterTheBranch(int x)
    {
        return LookalikeHelpers.LessKeptForLater(x);
    }

    [TestCase(0, ExpectedResult = 41)]
    [TestCase(7, ExpectedResult = 67)]
    public int EqualityReadAgainAfterTheBranch(int x)
    {
        return LookalikeHelpers.EqualKeptForLater(x);
    }

    [TestCase(5, ExpectedResult = 17)]
    [TestCase(0, ExpectedResult = 2)]
    public int AddToAnotherLocal(int x)
    {
        return LookalikeHelpers.CopyPlusOne(x);
    }

    [TestCase(5, ExpectedResult = 13)]
    [TestCase(1, ExpectedResult = 1)]
    public int SubtractToAnotherLocal(int x)
    {
        return LookalikeHelpers.CopyMinusOne(x);
    }

    [TestCase(3, 0, ExpectedResult = 3)]
    [TestCase(30, 0, ExpectedResult = 50)]
    [TestCase(3, 1, ExpectedResult = 43)]
    [TestCase(30, 1, ExpectedResult = 90)]
    public int CompareStoredThenBranchOnAnotherFlag(int x, int flag)
    {
        return LookalikeHelpers.LessThenOtherFlag(x, flag != 0);
    }

    [TestCase(0, 0, ExpectedResult = 40)]
    [TestCase(7, 0, ExpectedResult = 67)]
    [TestCase(0, 1, ExpectedResult = 1)]
    [TestCase(7, 1, ExpectedResult = 27)]
    public int EqualStoredThenBranchOnAnotherFlag(int x, int flag)
    {
        return LookalikeHelpers.EqualThenOtherFlag(x, flag != 0);
    }

    [TestCase(ExpectedResult = 5 * 16 + 6)]
    public int FieldSetFromAnotherFieldPlusOne()
    {
        var c = new LookalikeCounter();
        c.A = 5;
        c.B = 0;
        c.SetBFromA();
        return c.A * 16 + c.B;
    }

    [TestCase(ExpectedResult = 6 * 16 + 5)]
    public int FieldSetFromAnotherObjectsFieldPlusOne()
    {
        var to = new LookalikeCounter();
        var from = new LookalikeCounter();
        to.A = 1;
        from.A = 5;
        LookalikeCounter.CopyIncremented(to, from);
        return to.A * 16 + from.A;
    }
}
