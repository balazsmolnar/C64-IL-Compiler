using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides.Part3;

// Slide 16 (DECK.md): the rule, and what the compiler bought within it, as
// three stat tiles, one per press: slide 9's loop with every pass off and
// on, a whole game's size and a 3D demo's speed, both with their C# unchanged.
static class SmallAndFast
{
    const uint TileRow = 17;                // two rows under the master's subtitle (row 15)
    const uint Width = 11, Pitch = 12;      // three tiles across the content

    public static Slide Section() => new SimpleSlide
    {
        Elements =
        [
            new SectionElement { Title = "Small and fast", Subtitle = "Pay only for what you use", Icon = C64Address.FromLabel("img_SecChart") },
            new StatTile { X = Theme.Left, Y = TileRow, Width = Width, Figure = $"70 {Theme.Arrow} {Theme.Hi}24", Caption = "bytes, the loop", Wait = true },
            new StatTile { X = Theme.Left + Pitch, Y = TileRow, Width = Width, Figure = $"{Theme.Hi}-42%", Caption = "game, same C#", Wait = true },
            new StatTile { X = Theme.Left + 2 * Pitch, Y = TileRow, Width = Width + 1, Figure = $"{Theme.Hi}+30%", Caption = "3D fps, same C#", Wait = true },
        ]
    };
}
