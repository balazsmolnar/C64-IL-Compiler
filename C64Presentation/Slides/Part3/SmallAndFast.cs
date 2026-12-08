using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides.Part3;

// Slide 16 (DECK.md): the rule, and what it bought, as two stat tiles (a
// hairline, a figure in the 16 px face, a caption), one per press. The first
// tile is slide 10 again.
static class SmallAndFast
{
    const uint MechanismRow = 17;           // a row under the master's subtitle (row 15)
    const uint RuleRow = 18;
    const uint TileRow = RuleRow + 1;
    const uint CaptionRow = TileRow + 2;
    const uint TileWidth = Theme.ColumnWidth;

    public static Slide Section() => new SimpleSlide
    {
        Elements =
        [
            new SectionElement { Title = "Small and fast", Subtitle = "Pay only for what you use", Icon = C64Address.FromLabel("img_SecChart") },
            new TextElement { X = Theme.Left, Y = MechanismRow, Text = ".weak Flag_X", Face = TextFace.Code, Color = Theme.Muted },
            new HairRule { X = Theme.LeftColumn, Y = RuleRow, Width = TileWidth, Wait = true },
            new TextElement { X = Theme.LeftColumn, Y = TileRow, Text = $"65 {Theme.Arrow} {Theme.Hi}22", Face = TextFace.Heading },
            new TextElement { X = Theme.LeftColumn, Y = CaptionRow, Text = "bytes for the loop" },
            new HairRule { X = Theme.RightColumn, Y = RuleRow, Width = TileWidth, Wait = true },
            new TextElement { X = Theme.RightColumn, Y = TileRow, Text = $"{Theme.Hi}-24%", Face = TextFace.Heading },
            new TextElement { X = Theme.RightColumn, Y = CaptionRow, Text = "Hunchback, same C#" },
        ]
    };
}
