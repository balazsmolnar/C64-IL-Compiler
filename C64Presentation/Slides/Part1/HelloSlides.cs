using C64Lib;
using C64Presentation.Helper;
using C64Presentation.SlideElements;

namespace C64Presentation.Slides;

// Slides 6-9: one loop, all the way down. Its C#, the IL Roslyn makes of it
// next to the 64tass macro the compiler writes for each instruction (i++
// boxed), then the whole loop in 6502: one macro per IL (55 bytes) and as
// the compiler really writes it (24), i++ boxed in both. Slide 10
// (Part3/PassesSlide) shows the passes between the two, slide 11
// (HelloRunSlide) runs it. Every line is the compiler's own output (DECK.md,
// "Measurements", snippet S3): IL from the .dll, the macros from
// Program.asm (the one-per-instruction ones are the `; OPT` lines the
// optimizer replaced), the 6502 from 64tass's listings (the optimizers and
// TopOfStackInA off, then the default build), with the labels
// Program_Main_4/_18 and string_1879048193 renamed LOOP, TEST, STR and the
// zero-page names as their addresses (zp_local0 $53, zp_param0/1_low $30/$32).
//
// IL is violet (.NET), macros cyan (ours), 6502 white. Columns sit on
// multiples of 4 characters, where the 6 px code face meets the 8 px cells.
// A box is the deck's highlight (black on yellow, as on the debugger slide):
// a line box would need an empty row above and below it, and the IL slide
// has none to spare.
static class HelloSlides
{
    const string K = Theme.Kw, T = Theme.Ty;
    const uint Panel = Theme.BodyTop;     // the panels' top row
    const uint Code = Theme.Left + 1;     // the panels' first code column
    const uint Point = 21;                // under the 13-line panel, a row clear of it
    const uint Tile = 11;                 // a stat tile's width: three a row, 12 cells apart

    public static Slide CSharp() => new SimpleSlide
    {
        Elements =
        [
            new Title { Text = "It starts as C#" },
            new CodeBlock
            {
                X = Theme.Left, Y = Panel, Rows = 2,
                Lines =
                [
                    $"{K}for {T}(int i = 0; i < 10; i++)",
                    "    Console.WriteLine(\"Hello from C#\");",
                ],
            },
            new StatTile { X = Theme.Left, Y = 12, Width = Tile, Figure = "2", Caption = "lines of C#" },
            new StatTile { X = Theme.Left + 12, Y = 12, Width = Tile, Figure = $"{Theme.Hi}13", Caption = "IL instructions", Wait = true },
            new StatTile { X = Theme.Left + 24, Y = 12, Width = Tile + 1, Figure = $"{Theme.Hi2}?", Caption = "bytes of 6502", Wait = true },
        ]
    };

    // The IL on entry, the macros on the first press (character 16, cell
    // 3 + 12), i++ boxed on the second: ldloc.0 .. stloc.0, rows 11-14, cells 3-34,
    // past the end of the longest macro.
    public static Slide Macros() => new SimpleSlide
    {
        Elements =
        [
            new Title { Text = "One macro per IL" },
            new CodeBlock
            {
                X = Theme.Left, Y = Panel,
                Lines =
                [
                    "`4ldc.i4.0",
                    "`4stloc.0",
                    "`4br.s TEST",
                    "`4LOOP: ldstr",
                    "`4call WriteLine",
                    "`4ldloc.0",
                    "`4ldc.i4.1",
                    "`4add",
                    "`4stloc.0",
                    "`4TEST: ldloc.0",
                    "`4ldc.i4.s 10",
                    "`4blt.s LOOP",
                    "`4ret",
                ],
            },
            new CodeColumn
            {
                Column = Code + 12, Row = Panel + 1, Color = Theme.Accent, Wait = true,
                Lines =
                [
                    "#stack_push_int8 0",
                    "#zp_pull_value8 zp_local0",
                    "jmp TEST",
                    "#stack_push_pointer STR",
                    "jsr Console_WriteLine",
                    "#zp_push_value8 zp_local0",
                    "#stack_push_int8 1",
                    "#add8",
                    "#zp_pull_value8 zp_local0",
                    "#zp_push_value8 zp_local0",
                    "#stack_push_int8 10",
                    "#branch_less8 LOOP",
                    "#sf_exit 0, []",
                ],
            },
            new Highlight { X = Code, Y = Panel + 6, Width = 32, Height = 4, Ink = Colors.Black, Paper = Theme.Accent2, Wait = true },
            new TextElement { X = Theme.Left, Y = Point, Text = "64tass macros: the 6502 stack is IL's", Color = Theme.Accent, Wait = true },
        ]
    };

    // The whole loop in three columns: up to WriteLine, i++, the test.
    // Columns at cells 3, 20 and 27 (one colour each); the box is
    // cells 19-25. The 6502 on entry, i++ boxed on the first press.
    const uint Col2 = Code + 17, Col3 = Code + 24, Box = Code + 16, BoxWidth = 7;

    public static Slide Full() => Listing(
        "55 bytes of 6502", 13,
        ["lda #0", "pha", "pla", "sta $53", "jmp TEST", "LOOP: lda #>STR", "pha", "lda #<STR", "pha", "jsr Console_WriteLine"],
        ["lda $53", "pha", "lda #1", "pha", "pla", "sta $32", "pla", "clc", "adc $32", "pha", "pla", "sta $53"],
        ["TEST: lda $53", "pha", "lda #10", "pha", "pla", "sta $30", "pla", "sec", "sbc $30", "bvc +", "eor #$80", "+ bmi LOOP", "rts"],
        12,
        new TextElement { X = Theme.Left, Y = Point, Text = "i++: 4 macros, 12 instructions, 17 bytes", Color = Theme.Accent });

    public static Slide Optimized() => Listing(
        "24 bytes of 6502", 7,
        ["lda #0", "sta $53", "LOOP: lda #>STR", "pha", "lda #<STR", "pha", "jsr Console_WriteLine"],
        ["inc $53"],
        ["TEST: lda $53", "eor #$80", "cmp #$8A", "bcc LOOP", "rts"],
        1,
        new StatTile { X = Theme.LeftColumn, Y = 16, Width = Theme.ColumnWidth, Figure = $"55 {Theme.Arrow} {Theme.Hi}24", Caption = "bytes for the loop", Wait = true },
        new StatTile { X = Theme.RightColumn, Y = 16, Width = Theme.ColumnWidth, Figure = $"17 {Theme.Arrow} {Theme.Hi}2", Caption = "bytes for i++: one inc" });

    static Slide Listing(string title, uint rows, string[] start, string[] increment, string[] test, uint boxed, params SlideElement[] point)
    {
        SlideElement[] listing =
        [
            new Title { Text = title },
            new CodeBlock { X = Theme.Left, Y = Panel, Rows = rows, Lines = start },
            new CodeColumn { Column = Col2, Row = Panel + 1, Lines = increment },
            new CodeColumn { Column = Col3, Row = Panel + 1, Lines = test },
            new Highlight { X = Box, Y = Panel + 1, Width = BoxWidth, Height = boxed, Ink = Colors.Black, Paper = Theme.Accent2, Wait = true },
        ];
        return new SimpleSlide { Elements = [.. listing, .. point] };
    }
}
