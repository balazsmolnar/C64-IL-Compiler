using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides.Part3;

// Slide 10 (DECK.md): the hello loop of slides 6-9 compiled again with
// three passes switched on one after another, one press each. Every number
// is measured (DECK.md, "Measurements", snippet S3: a scratch compiler with
// the passes switched off): a bar is Program_Main's bytes with this pass and
// the ones above it on; the line under it is the 6502 it changed.
static class PassesSlide
{
    const string K = Theme.Kw, T = Theme.Ty, C = Theme.Com;
    const uint Naive = 65, Frames = 50, Fused = 24, Tos = 22;     // the loop's bytes after each step
    const uint First = 10, Pitch = 3;                             // under a 2-line panel; bar, code, a blank row

    public static Slide Create() => new SimpleSlide
    {
        Elements =
        [
            new Title { Text = "65 bytes to 22" },
            new CodeBlock
            {
                X = Theme.Left, Y = Theme.BodyTop,
                Lines = [$"{K}for {T}(int i = 0; i < 10; i++)", "    Console.WriteLine(\"Hello from C#\");"],
            },
            new PassRow { Row = First, Label = "One macro per IL", Bytes = Naive, Code = $"lda localsStack-1,y {C}; i" },
            new PassRow { Row = First + Pitch, Label = "+ Static frames", Bytes = Frames, Before = Naive, Code = $"lda $53 {C}; i: a zero-page byte", Wait = true },
            new PassRow { Row = First + 2 * Pitch, Label = "+ Fused macros", Bytes = Fused, Before = Frames, Code = $"inc $53 {C}; i++: was 17 B", Wait = true },
            new PassRow { Row = First + 3 * Pitch, Label = "+ Stack top in A", Bytes = Tos, Before = Fused, Code = $"{C}; pha, pla before cmp: gone", Color = Theme.Accent, Wait = true },
        ]
    };
}

// One step of a shrinking routine: its name, a bar of Bytes at 2 px a byte
// (grey; Color for the result), the count a few pixels after the bar's end,
// the saving against Before in cyan, and under the bar a line of 6502 in the
// code face (white; comments `Theme.Com`). Drawn after a press, the name
// fades in, the bar grows, the count and saving appear as it stops, and the
// code line fades in.
//
//     new PassRow { Row = 12, Label = "+ Static frames", Bytes = 18, Before = 43, Code = "lda SF_TOP-511" }
sealed class PassRow : SlideElement
{
    const uint BarColumn = Theme.Left + 11;     // the names before it: 10 cells and a gap
    const ulong BarX = BarColumn * Theme.CellPixels;
    const uint PixelsPerByte = 2;               // 65 B: 130 px (a uint is 8 bits), its count inside the margin
    const ulong CountGap = 6;                   // past the bar's last pixel, so the count clears its cell

    public uint Row { get; init; }
    public required string Label { get; init; }
    public uint Bytes { get; init; }
    public uint Before { get; init; }           // the step above's bytes; 0 = the first step, no saving
    public required string Code { get; init; }
    public Colors Color { get; init; }          // the bar; Auto = Theme.Body
    public Colors CodeColor { get; init; }      // Auto = Theme.Heading (white, as in a code panel)
    public bool Wait { get; init; }

    public override void Draw()
    {
        if (Wait)
            Deck.Step();
        Helper.Text.Draw(Screen.Px(Theme.Left), Row, Label, Theme.Heading);
        Deck.Show();
        bool live = Deck.Live;
        uint length = Bytes * PixelsPerByte;
        ulong y = Screen.Px(Row);
        Deck.Paint(BarColumn, Row, (length + 7) / 8, 1, Theme.Or(Color, Theme.Body), Theme.Background);
        for (uint end = 0; end < length;)       // two cells a frame when live (Wait returns at once on a jump)
        {
            end = live && end + 16 < length ? end + 16 : length;
            Screen.Fill(BarX, y + 1, BarX + end - 1, y + 6);
            if (live)
                Deck.Wait(1);
        }
        // Built at run time from the numbers, so drawn at once (Text.DrawNow),
        // as the bar stops; the code line then fades in.
        ulong countEnd = Helper.Text.DrawNow(BarX + length + CountGap, Row, $"{Bytes} B", Theme.Heading);
        if (Before != 0)
            Helper.Text.DrawNow(Screen.CellAfter(countEnd, 8), Row, $"-{Before - Bytes}", Theme.Accent);
        Deck.Build(onSurface: false);
        Helper.Text.Code(BarColumn, Row + 1, Code, Theme.Or(CodeColor, Theme.Heading), Theme.Background);
    }
}
