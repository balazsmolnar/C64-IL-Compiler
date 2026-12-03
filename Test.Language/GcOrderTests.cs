using System;
using NUnit.Framework;
using Assert = C64TestFramework.Assert;

namespace Compiler.LanguageTest;

// GC.Collect sorts the live objects by heap address before it compacts them
// (asm/GC.asm). A new object takes the lowest free handle but the highest
// address, so after objects die and new ones take their handles, handle
// order and address order disagree: these collections must still move every
// object down intact.

class GcBox
{
    public uint Id;
    public uint A;
    public uint B;

    public GcBox(uint id)
    {
        Id = id;
        A = id + 100;
        B = id + 200;
    }
}

[TestFixture]
public class GcOrderTests
{
    static void Check(GcBox box, uint id)
    {
        Assert.AreEqual(box.Id, id);
        Assert.AreEqual(box.A, id + 100);
        Assert.AreEqual(box.B, id + 200);
    }

    [Test]
    public void Compaction_Keeps_Objects_Whose_Handles_Are_Out_Of_Address_Order()
    {
        var b1 = new GcBox(1);
        var b2 = new GcBox(2);
        var b3 = new GcBox(3);
        var b4 = new GcBox(4);
        var b5 = new GcBox(5);
        var b6 = new GcBox(6);

        // the first three die: their handles, the lowest, are free again
        b1 = null;
        b2 = null;
        b3 = null;
        GC.Collect();

        // these take those handles, at the end of the heap
        var n1 = new GcBox(7);
        var n2 = new GcBox(8);
        var n3 = new GcBox(9);
        b5 = null;                  // and a gap in the middle
        GC.Collect();
        Check(b4, 4);
        Check(b6, 6);
        Check(n1, 7);
        Check(n2, 8);
        Check(n3, 9);

        // b5's handle again, last in the heap; n2 dies in between
        var n4 = new GcBox(10);
        n2 = null;
        GC.Collect();
        Check(b4, 4);
        Check(b6, 6);
        Check(n1, 7);
        Check(n3, 9);
        Check(n4, 10);
    }
}
