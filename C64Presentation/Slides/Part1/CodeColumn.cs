using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides;

// Lines of code in the code face, one a row from Row down, at Column: a
// second column next to a CodeBlock's code (what each line becomes). Color
// is the lines' first colour (Auto = white); Wait makes them a build step.
// An empty line leaves its row as it is.
//
//     new CodeColumn { Column = 17, Row = 6, Lines = ["lda $53", "pha"], Color = Theme.Accent, Wait = true }
sealed class CodeColumn : SlideElement
{
    public required string[] Lines { get; init; }
    public uint Column { get; init; }
    public uint Row { get; init; }
    public Colors Color { get; init; }
    public bool Wait { get; init; }

    public override void Draw()
    {
        if (Wait)
            Deck.Step();
        uint row = Row;
        foreach (var line in Lines)
        {
            if (line.Length != 0)
                Text.Code(Column, row, line, Theme.Or(Color, Theme.Heading));
            row++;
        }
    }
}
