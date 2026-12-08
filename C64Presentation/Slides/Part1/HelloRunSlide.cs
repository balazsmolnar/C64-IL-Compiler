using C64Lib;
using C64Presentation.Helper;

namespace C64Presentation.Slides;

// Slide 11: the loop of slides 6-10 run, on the C64's own text screen, the
// way it looks in VICE (checked against a screenshot of the real program):
// the boot screen with its blinking cursor; first press, LOAD"HELLO",8,1
// typed and loaded; second press, RUN typed and the ten lines printed;
// then READY. and the cursor until the slide ends.
//
// What the C64 prints is written hidden (blue on blue) before the screen is
// shown, and printing turns a row light blue; a typed line is written
// hidden when typing starts (the cursor blinks on an empty cell before),
// then turned light blue a cell at a time, the cursor (the cell reversed)
// on the one being typed.
sealed class HelloRunSlide : Slide
{
    const Colors Paper = Colors.Blue;
    const Colors Ink = Colors.LightBlue;
    const ulong TextScreen = 0x0400;
    const ulong ColorRam = 0xD800;
    const uint Columns = Screen.Columns;
    const uint Reverse = 0x80;            // a screen code's reversed copy
    const uint Space = 32;

    const uint Load = 6;                  // rows (the boot text is on 1, 3 and 5)
    const uint Searching = 8, Loading = 9, LoadReady = 10;
    const uint Run = 11, Output = 12, Lines = 10, RunReady = 23, LastCursor = 24;
    const string LoadCommand = "LOAD\"HELLO\",8,1";

    const uint FramesPerKey = 5;
    const uint BlinkFrames = 20;

    public static Slide Create() => new HelloRunSlide();

    public override void Present()
    {
        ScreenBytes.Fill(TextScreen, Space);
        ScreenBytes.Fill(ColorRam, (uint)Paper);
        C64.Screen.Write(4, 1, "**** COMMODORE 64 BASIC V2 ****", Ink);
        C64.Screen.Write(1, 3, "64K RAM SYSTEM  38911 BASIC BYTES FREE", Ink);
        C64.Screen.Write(0, 5, "READY.", Ink);
        C64.Screen.Write(0, Searching, "SEARCHING FOR HELLO", Paper);
        C64.Screen.Write(0, Loading, "LOADING", Paper);
        C64.Screen.Write(0, LoadReady, "READY.", Paper);
        for (uint i = 0; i < Lines; i++)
            C64.Screen.Write(0, Output + i, "HELLO FROM C#", Paper);
        C64.Screen.Write(0, RunReady, "READY.", Paper);
        Deck.TextScreen(Ink, Paper);

        if (!Blink(Load))
            return;
        Type(Load, LoadCommand);
        Show(Searching, 25);
        Show(Loading, 75);
        Show(LoadReady, 0);
        if (!Blink(Run))
            return;
        Type(Run, "RUN");
        for (uint i = 0; i < Lines; i++)
            Show(Output + i, 1);
        Show(RunReady, 0);
        Blink(LastCursor);
    }

    // The cursor blinks at the start of `row` until "advance" is pressed;
    // false when a jump is pending instead. Waits for the key's release
    // unless it is the slide's last wait (the Presenter does that).
    static bool Blink(uint row)
    {
        uint frames = 0;
        bool lit = true;
        while (!KeyBoard.AdvancePressed())
        {
            C64.Screen.SetChar(0, row, lit ? Space | Reverse : Space, Ink);
            Deck.Wait(1);
            if (++frames < BlinkFrames)
                continue;
            frames = 0;
            lit = !lit;
        }
        C64.Screen.SetChar(0, row, Space, Ink);
        if (KeyBoard.Jumping || row == LastCursor)
            return !KeyBoard.Jumping;
        while (KeyBoard.AdvancePressed() && !KeyBoard.Jumping)
            Deck.Wait(1);
        return !KeyBoard.Jumping;
    }

    // Types `text` at the start of `row` (written hidden, then shown a
    // character at a time), then RETURN.
    static void Type(uint row, string text)
    {
        C64.Screen.Write(0, row, text, Paper);
        uint length = (uint)text.Length;
        ulong cell = TextScreen + (ulong)row * Columns;
        for (uint x = 0; x < length; x++)
        {
            uint ch = C64.GetMemory(cell, x);
            C64.Screen.SetChar(x, row, ch | Reverse, Ink);
            Deck.Wait(FramesPerKey);
            C64.Screen.SetChar(x, row, ch, Ink);
        }
        C64.Screen.SetChar(length, row, Space | Reverse, Ink);
        Deck.Wait(FramesPerKey * 2);           // RETURN
        C64.Screen.SetChar(length, row, Space, Ink);
    }

    // Turns `row` light blue after `frames` frames.
    static void Show(uint row, uint frames)
    {
        Deck.Wait(frames);
        C64.FillMemory(ColorRam + (ulong)row * Columns, (uint)Ink, Columns);
    }
}
