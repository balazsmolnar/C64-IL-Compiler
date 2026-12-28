using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides;

// Slide 13: the credit for slide 12's game. Catacombs was built by Claude
// Opus 5.5 from one prompt, quoted here whole (grammar corrected), one
// paragraph per press, beside a 1 px cyan quote bar (Rule). The lines are wrapped to
// the body face's real widths (glyph + 1 px), at most 280 px from cell 3:
// they end by pixel 304, the content's right edge; 14 lines and two gaps
// fill the body rows 5-20 exactly.
static class PromptSlide
{
    const uint BodyRows = 16;

    public static Slide Create() => new SimpleSlide
    {
        Elements =
        [
            new Title { Text = "Built by Opus 5.5" },
            new Rule { X = Theme.Left, Y = Theme.BodyTop, Length = BodyRows, Vertical = true, Color = Theme.Accent },
            new Quote
            {
                Lines =
                [
                    "I want you to build Catacombs at the level of cutting-edge",
                    "C64 games. It should be utterly perfect and visually",
                    $"{Theme.Hi}beautiful, with every single thing done at AAA quality,{Theme.Off}from",
                    "textures to anything you can think of. You can modify the",
                    "compiler as you see fit, but those modifications must be",
                    "generic improvements.",
                    "",
                    "Fan out sub-agents and have them tackle each item",
                    "individually, so that the game is utterly perfect. You should",
                    "/loop on each item and have a separate sub-agent check it",
                    "visually to ensure it looks triple-A. That sub-agent should be",
                    $"{Theme.Hi}a really harsh critic,{Theme.Off}and if it doesn't look triple-A, it should",
                    "keep going.",
                    "",
                    $"{Theme.Hi}Don't stop until each sub-agent is utterly wowed{Theme.Off}by the",
                    "quality. /loop until it's utterly perfect. Fan out sub-agents.",
                ],
            },
        ]
    };
}

// Body text (what matters most in Theme.Hi, from the start of a line), one line a row from the top of the body, from the cell
// after the quote bar; an empty line is a gap and a build step (the next
// paragraph comes on the next press). One element for the whole quote: an
// element's Draw is virtual, so it gets no static frame, and each one costs.
sealed class Quote : SlideElement
{
    public required string[] Lines { get; init; }

    public override void Draw()
    {
        uint row = Theme.BodyTop;
        foreach (var line in Lines)
        {
            if (line.Length == 0)
                Deck.Step();
            else
                Text.Draw(Screen.Px(Theme.Left + 1), row, line, Theme.Body);
            row++;
        }
    }
}
