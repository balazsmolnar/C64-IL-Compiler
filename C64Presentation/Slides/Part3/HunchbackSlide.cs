using C64Lib;
using C64Presentation.Helper;

namespace C64Presentation.Slides.Part3;

// Slide 17 (DECK.md): the Hunchback port next to the 1983 original it was
// ported from. A full-width band of the port at full resolution (multicolour,
// above a raster split; art/presentation_art.py, shot_hunchback: a guard's
// pike up as Quasimodo runs past), the verdict under it, then on a press the
// two programs' sizes, code and data together. Every number is measured
// (DECK.md, slide 17's sources).
//
// The bars are drawn here, not with BarChart or ButterflyChart: neither is
// in the deck otherwise, and either would cost more than this whole slide.
sealed class HunchbackSlide : Slide
{
    const uint Split = 15;                  // the picture's 15 rows; hi-res below
    const uint HeadingRow = Split + 1;      // the 16 px face: rows 16-17
    const uint BarRow = HeadingRow + 3;     // the original, then the port
    const uint BarColumn = Theme.Left + 8;  // the labels before it: 7 cells and a gap
    const ulong BarX = BarColumn * Theme.CellPixels;
    // 160 px (20 cells) = the port, 26,672 bytes; the original to scale.
    const ulong Original = 104, Port = 160;

    public static Slide Create() => new HunchbackSlide();

    public override void Present()
    {
        Deck.KeepEmptyFrom(Theme.BodyBottom);
        Deck.Picture(C64Address.FromLabel("img_ShotHunchback"), 0, 0, Split);
        Text.CenterHeading(0, Screen.Px(Screen.Columns), HeadingRow, "1983 vs C#: 1.5x");
        Master.Footer();
        Deck.Step();
        Bar(BarRow, "1983", Original, "17,408", Theme.Body);
        Bar(BarRow + 2, "C# port", Port, "26,672", Theme.Accent);
    }

    // A label, a 6 px bar `length` pixels long, its byte count after it.
    static void Bar(uint row, string label, ulong length, string bytes, Colors color)
    {
        Text.Draw(Screen.Px(Theme.Left), row, label, Theme.Body);
        Deck.Paint(BarColumn, row, (uint)((length + 7) / 8), 1, color, Theme.Background);
        ulong y = Screen.Px(row);
        Screen.Fill(BarX, y + 1, BarX + length - 1, y + 6);
        Text.Draw(Screen.CellAfter(BarX + length, 4), row, bytes, Theme.Heading);
    }
}
