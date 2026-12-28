using C64Lib;
using C64Presentation.Helper;

namespace C64Presentation.SlideElements;

// One number that matters: a 1 px Grey2 hairline, under it the figure in the
// 16 px face, under that a Grey3 caption (four rows from Y).
//
//     new StatTile { X = 2, Y = 17, Width = 11, Figure = $"{Theme.Hi}-42%", Caption = "Hunchback size", Wait = true }
sealed class StatTile : SlideElement
{
    public uint X { get; init; }
    public uint Y { get; init; }
    public uint Width { get; init; }
    public required string Figure { get; init; }
    public required string Caption { get; init; }
    public bool Wait { get; init; }

    public override void Draw()
    {
        if (Wait)
            Deck.Step();
        ulong x = Screen.Px(X), y = Screen.Px(Y) + 5;
        Deck.Paint(X, Y, Width, 1, Theme.Muted, Theme.Background);
        Screen.Line(x, y, Screen.Px(X + Width) - 1, y);
        Text.Heading(x, Y + 1, Figure, Theme.Heading);
        Text.Draw(x, Y + 3, Caption, Theme.Body);
    }
}
