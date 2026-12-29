using System;

namespace C64Lib
{
    // For a double-buffered program (Screen.SwapBuffers) that has outgrown its
    // memory: switches the KERNAL ROM off while the program runs, which
    // gives it the 8 KB of RAM underneath, $E000-$FFFF.
    //
    //     [assembly: KernalRam]
    //
    // The embedded assets ([RawAssembly], [RawImage], ...) go there -- at
    // most 8000 bytes; they are loaded inside the second buffer, which is
    // still empty then, and moved up as the program starts -- and after them
    // the static fields and the heap. What stays below $D000 is the code.
    //
    // Without the KERNAL there is no jiffy clock (C64.Delay), no Disk and no
    // floating point; the compiler says so. An interrupt handler of the
    // program's own is still reached through $0314 with A, X and Y saved, and
    // ends with jmp IrqExit.
    [AttributeUsage(AttributeTargets.Assembly)]
    public class KernalRamAttribute : Attribute
    {
    }
}
