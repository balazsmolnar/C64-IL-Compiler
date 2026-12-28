# C64Presentation: the storyboard

The talk, slide by slide: what is on screen, what appears on each press, what
to say, and where every fact comes from. The Slides phase builds from this
file; the Art phase builds the asset list at the end. Owner: Story (see
`DECK-BRIEF.md`).

**Talk:** "C# on the C64", 21 slides, about 12:15, plus questions.
Audience: .NET developers and retro fans. One idea per slide; titles say
something, they don't just label.

## Conventions

- **Screen budget.** 40x25 cells. Body text: at most 36 characters per line,
  at most 11 lines (inside a 1-cell margin, below the title, above the
  footer). Titles: at most 18 characters (a 2x2-cell title font gives 19 in
  38 columns). Code: at most 34 columns, at most 8 lines. Every block marked
  `screen` or `code` below has been counted by script.
- **One mode per raster row.** Multicolour and hi-res are whole-screen
  modes; they can only be mixed by a raster split (`C64.Screen.SetSplit`,
  as Catacombs does): multicolour above the split row, hi-res below it.
  Every slide below says which. Text is always hi-res.
- **Images are drawn whole.** `DrawImage` cannot clip, scale or flip
  (Catacombs/TECH.md); every crop below is its own asset.
- **Charts** list a column budget `label | bar | value` that sums to 38 or
  less. Bars are whole cells, one colour per cell row, one series per row.
- **Text is exact.** What is in a `screen`/`code` block is what goes on the
  slide, line for line. `->` is an arrow: draw it as one if the font has an
  arrow glyph, otherwise leave the two characters.
- **Layouts:** title, section, bullets, two-column, diagram, chart, code,
  image, full-bleed. Diagrams and charts are drawn by the engine (boxes,
  lines, bars and text) unless the asset list says otherwise: that costs
  code, not image memory.
- **Builds.** "Press n" = what appears on the n-th SPACE/fire after the
  slide has drawn. "On entry" = drawn before the first press.
- **Sources.** Commit hashes are in this repo (`git log`); "measured" means
  measured for this storyboard at `5216d06` (method under "Measurements").
  Hardware facts about the C64 itself are from the Commodore 64
  Programmer's Reference Guide.

## Running order

| # | Section | Title | Layout | Time |
|---|---|---|---|---|
| 1 | Hook | C# on the Commodore 64 (picture) | full-screen picture | 0:30 |
| 2 | What it is | 64 KB at 1 MHz | two-column | 0:30 |
| 3 | What it is | It's ordinary C# | code | 0:45 |
| 4 | What it is | What compiles | two-column | 0:40 |
| 5 | How it works | Roslyn does half | diagram | 0:45 |
| 6 | How it works | It starts as C# | code | 0:30 |
| 7 | How it works | One macro per IL | code (build) | 0:45 |
| 8 | How it works | 55 bytes of 6502 | code (build) | 0:35 |
| 9 | How it works | 24 bytes of 6502 | code (build) | 0:30 |
| 10 | How it works | 70 bytes to 24 | chart + code (build) | 0:50 |
| 11 | How it works | (the C64 boot screen) | text screen | 0:45 |
| 12 | Built with this | Built with this | full-bleed + split | 0:35 |
| 13 | Built with this | Built by Opus 5.5 | quote (build) | 0:30 |
| 14 | Hard parts | The hard part | section | 0:10 |
| 15 | Hard parts | GC without a scan | diagram (animated) | 0:45 |
| 16 | Small and fast | Small and fast | section + 2 numbers | 0:30 |
| 17 | Small and fast | 1983 vs C#: 1.5x | picture + split + chart | 0:35 |
| 18 | Testing | Tests run on 6502 | code | 0:40 |
| 19 | Testing | PostSharp swaps it | diagram | 0:50 |
| 20 | Testing | Debug C# on a C64 | diagram | 0:45 |
| 21 | Close | Thank you | title | 0:25 |
| | | | **Total** | **12:15** |

The debugger mock, once a hidden appendix reached with D from the
PostSharp slide, is a regular slide (20) since the integration, by the
user's decision. Twelve slides were cut by the user to fit memory and length,
and a thirteenth ("Borrow, not build", was slide 12) to make room for the
passes slide (then 12, now 9); they are kept at the end under "Cut slides", with their
sources, so any of them can be restored.

There is **no live demo** in the 19-slide talk: its slide is cut, and
switching to VICE without a slide would bring back the time the cut
saved. If the slot allows it, the presenter can still run Demo in VICE
after slide 21, during questions; the cut slide's steps and rehearsal
checks are kept for that.

The story: a hook (this slide is a C# program), what you can and cannot
write, how it works (one loop followed from C# to a running C64), what was
built with it (Catacombs), the hard part (a GC on a 6502), the
optimization payoff (the loop goes from 70 bytes to 24, one measured pass
at a time; a game gets 42% smaller; the port is still 1.5x the 1983
original), proof (tests that run on an emulated
6502), and a callback to slide one that ends on the deck's BYTES FREE.

---

## 1. Hook

### Slide 1 — C# on the Commodore 64

- **Layout:** title, full-screen hi-res picture (no deck chrome).
- **Title:** part of the picture: "C# on the" / "Commodore 64".
- **On screen:** the picture only, then a two-line caption in the 8x8 font
  in the empty area right of the breadbox (cells 21-38, rows 20-21; the
  picture is black there, checked on `art/src/title.c64.png`):

```screen
This slide is
a C# program.
```

- **Visual:** the extra asset **title** (`art/build/title.img`, 40x25,
  hi-res, 1,793 B): "C# on the" in cyan, "Commodore 64", a cyan rule and
  the subtitle, the breadbox (A5) bottom left and a dark-grey card with
  three lines of syntax-coloured C# (`ulong i = 38911;` and a `Console.WriteLine`
  of `$"{i} bytes free"`). It must move out of the `#if
  SCENE_ART || ART_EXTRAS` block in `Assets.cs` (done: embedded under the
  I/O area).
  The subtitle ("Compiling .NET IL to 6502 machine code", Segoe UI 12 px)
  is Segoe's own hinted 1-bit render: drawn like the large lettering (4x,
  scaled down, 50% threshold) the thin tops of C, o, m, p, 6 and 0 fell
  under half coverage and were cut flat.
- **Build:** on entry the picture. Press 1: the caption, typed out one
  character at a time like a C64 `PRINT`, with a cyan block cursor that
  keeps blinking after the full stop until the next press.
- **As built:** the caption is in the code face (the deck's fixed-pitch
  face, 6 px a character: it matches the code card), from cell 20 (under
  the bubble's tail) on rows 20-21, line 1 Grey3, line 2 white. It is drawn once under black
  x-expanded sprites that step right with the cursor, so nothing is
  redrawn while it types (`Slides/Part1/TitleSlide.cs`; sprites from
  `art/slides/make_caret.py`). Slide 12's picture is embedded: the deck
  needs no disk.
- **Say:** "Before anything else: what you are looking at is not
  PowerPoint. This slide is a C# program, compiled to 6502 machine code and
  running on a Commodore 64. The rest of the talk is how."
- **Sources:** this deck (`C64Presentation/`, C#); the picture:
  `C64Presentation/art/ART.md` ("Extras": `title.img`, 40x25, hires,
  1793 bytes).

## 2. What it is

### Slide 2 — 64 KB at 1 MHz

- **Layout:** two-column, all hi-res: picture left, facts right.
- **Title:** `64 KB at 1 MHz` (14)
- **On screen (right column, cells 20-38, 19 wide):**

```screen
64 KB RAM
1 MHz 6510 CPU
A, X, Y: 8 bits
256-byte stack
320x200, 16 colours
```

- **Visual:** asset **A5**, a hi-res (two colours per cell) pixel-art
  Commodore 64 breadbox, in the left column (cells 1-18, rows 7-14).
- **On screen (under both, white, after the facts):**

```screen
Everything that follows is fitting C# into that.
```

- **Build:** on entry the picture. Presses 1-5: one fact each. Press 6:
  the closing line (the Say's point, on screen so the empty bottom half
  carries it).
- **Say:** "This is the target: 64 kilobytes, one megahertz, three 8-bit
  registers and a 256-byte hardware stack. Everything that follows is about
  fitting C# into that."
- **Sources:** Commodore 64 Programmer's Reference Guide (memory map, 6510,
  VIC-II modes). PAL clock is 0.985 MHz, hence "~1 MHz" in the first
  draft; the slide says "1 MHz" because `~` is the deck fonts' arrow
  glyph (the title rounds the same way).

### Slide 3 — It's ordinary C#

- **Layout:** code (hi-res), two text lines below.
- **Title:** `It's ordinary C#` (16)
- **On screen (code, 9 rows: the one exception to the 8-line rule, for
  idiomatic braces; the panel is rows 5-15, the two text lines rows 17
  and 19, which still fits above the footer). The code face is 6 px a
  character, so a 36-cell panel holds 45 columns:**

```code
class Star(uint speed)
{
    public uint X { get; private set; }
    public void Move() => X += speed;
}
--------------------------------------
Star[] sky = [new(1), new(2)];
foreach (var star in sky)
    star.Move();
```

- **On screen (text, below the code):**

```screen
Primary constructors, properties, [a, b]
C64Lib: the C64 as a C# API
```

- **Visual:** code in a panel with the theme's code background. Colour
  can only change on an 8 px cell edge while the code face is 6 px wide,
  so only `class`, `public uint`, `public void` and `foreach` are cyan:
  keywords that cannot start and end on an edge stay white, and no
  bracket or semicolon is ever in a keyword colour; a thin rule (the dashed row above) between the class
  (lines 1-5) and the three statements, with a small grey label `in Main`
  at the right end of the first statement.
- **Build:** on entry the class. Press 1: the rule and the statements.
  Presses 2-3: one text line each.
- **Say:** "A primary constructor, an auto-property with a private setter,
  an expression-bodied method, a collection expression with target-typed
  new, foreach. Normal, current C#. C64Lib gives you the screen, sprites,
  sound and joystick as C# calls; its methods are empty stubs that the
  compiler maps to 6502 routines."
- **Sources:** this exact code (the primary-constructor version) was
  compiled by the constructor-support work (merged before `ee8ec86`),
  assembled by 64tass and run in VICE, where it prints `2` (`sky[1].X`);
  see snippet S2 under "Measurements". C64Lib stubs: CLAUDE.md ("What this
  is").
- **Not used, on purpose:**
  - Top-level statements fail to link: they compile to a method named
    `<Main>$`, and 64tass reports "not defined symbol 'Program_Main'". So
    the statements sit in a `Main` method.
### Slide 4 — What compiles

- **Layout:** two-column (hi-res).
- **Title:** `What compiles` (13)
- **On screen (left, cells 1-18):**

```screen
WORKS
classes, virtuals
arrays, strings
string interpolation
float, Func<T>
GC.Collect()
```

- **On screen (right, cells 21-38):**

```screen
COMPILE ERROR
generics
interfaces
struct, double
try, throw, LINQ
```

- **Visual:** "WORKS" heading in light green, "COMPILE ERROR" in light
  red, each with a 1 px rule of its colour under it; thin vertical rule
  between the columns, from the headings to the right column's last item. Interpolation is written out in words: the deck
  fonts have no `"` glyph. Below both columns, a
  real error in the code face, light red, its hint light green (rows 18-20):

```code
Game.cs(7): error C64003: A local variable of
type 'double' is not supported.
hint: Use float, the C64's native 5-byte format.
```

- **Build:** on entry the headings. Press 1: left column. Press 2: right
  column. Press 3: the error.
- **Say:** "You get classes with virtual methods, arrays, strings, floats
  and a garbage collector. You don't get generics, interfaces, structs
  or exceptions. The compiler tells you so with an error and a hint,
  never by producing wrong code."
  (The error: the compiler's output for `double half = angle / 2;` on line 7
  of a `Game.cs`, without its trailing "(in Program.Main)".)
  ("constructor logic" was dropped from the right column once constructor
  support landed: slide 3's primary constructor compiles.)
- **Sources:** works: `Compiler/Diagnostics.cs` ("Only your own code,
  C64Lib.*, MathF.Sin/Cos/Sqrt, Console.Write/WriteLine(string),
  GC.Collect(), Func<T>.Invoke(), numeric ToString() and the string basics
  (+, Length, PadLeft) are available"); virtual/abstract methods:
  `Test/VirtualMethodTest.cs`; string interpolation: `Test/StringInterpolationTests.cs`;
  float: `Test/FloatTests.cs`. Errors: generics `Compiler/ILMethodCodePass.cs`
  ("The generic method ... is not supported"); interfaces
  `Compiler/Operands/OperandBase.cs` ("Interfaces are not supported yet");
  struct, double, try/throw `Compiler/Diagnostics.cs` (`Describe`: "A
  struct (user-defined value type)", "double-precision floating point",
  "try/catch/finally", "The 'throw' statement"); LINQ and the rest of the
  class library: C64002 ("a call into the .NET class library ... with no
  C64 implementation"). Codes and hints: CLAUDE.md ("Unsupported C# is a
  compile error").

## 3. How it works

### Slide 5 — Roslyn does half

- **Layout:** diagram (hi-res).
- **Title:** `Roslyn does half` (16)
- **On screen:** only the labels of the diagram. Box labels: `C#`,
  `IL .dll`, `.asm`, `.prg`, `VICE`, `C64`. Arrow labels (small text):
  `dotnet build`, `Compiler.exe`, `64tass`. Caption under `Compiler.exe`:
  `54 passes`.
- **Visual (as built):** a snake on three slots (box columns 2, 16 and
  31, boxes 7 cells wide and 3 high, arrows with the label above). Row A
  (rows 6-8): box "C#", arrow "dotnet build", box "IL .dll", both
  violet (.NET: Roslyn's half); then the arrow "Compiler.exe" runs over
  the empty third slot and turns down, with "54 passes" under its label in
  the accent colour. Row B (rows 12-14), right to left: box ".asm", arrow
  "64tass", box ".prg", both cyan (our half). Under .prg, two short
  arrows to two small boxes side by side, "VICE" and "C64" (yellow: where
  it runs). The colours follow the deck's palette (violet = C#/.NET, cyan =
  this project) rather than the first draft's light green for .asm. The
  halves are labelled: a 1 px violet rule under C# and IL with `Roslyn`
  under it (built with press 1), and a cyan rule under the compiler
  arrow's span with `ours: 54 passes` under it (press 2), in place of a
  separate `54 passes` caption.
- **Build:** on entry the C# box. Press 1: arrow + IL box (Roslyn's half).
  Press 2: arrow + "54 passes" + .asm box. Press 3: arrow + .prg box.
  Press 4: VICE and C64 boxes.
- **Say:** "Roslyn does the C# half for free. Our compiler only ever sees
  IL: 54 passes read it, model it, rewrite it until nothing changes, and
  write 64tass assembly that becomes a .prg for VICE or the real machine."
- **Sources:** CLAUDE.md ("What this is", "Build & run");
  `tools/compile-and-assemble.bat`. 54 = `new IL...` pass constructions in
  `Compiler/Program.cs` (`grep -oE "new IL\w+\("`; 46 at `5216d06`, 54
  at `3607965`).
  Rewriting to a fixpoint: comment in `Compiler/Program.cs` above
  `ILFieldIncrementOptimizer` ("the optimizer set below runs to a fixpoint
  (see ILCodePass)").

### Slides 6-11 — one loop, all the way down

Six slides follow one ten-line loop from C# to a C64 screen: its source,
the IL and the macro for each instruction, the whole loop in 6502 as one
macro per instruction (55 bytes) and as the compiler writes it (24), the
passes between the two, and the program running. `i++` is boxed on slides
7-9 (the deck's highlight, black on yellow: a line box would need an empty
row above and below it, and slide 7's 13-line panel has none to spare).
Every line of code on them is the compiler's own output for snippet S3
(see "Measurements"); only the labels are renamed (`Program_Main_4` ->
`LOOP`, `Program_Main_18` -> `TEST`, `string_1879048193` -> `STR`) and
the zero-page names shown as their addresses (`zp_local0` `$53`,
`zp_param0_low` `$30`, `zp_param1_low` `$32`). Slides 6-9 are
`Slides/Part1/HelloSlides.cs`, 10 `Slides/Part3/PassesSlide.cs` (with its
`PassRow`), the run `HelloRunSlide.cs`.

### Slide 6 — It starts as C#

- **Layout:** code (hi-res).
- **Title:** `It starts as C#` (15)
- **On screen (code, 2 lines):**

```code
for (int i = 0; i < 10; i++)
    Console.WriteLine("Hello from C#");
```

- **On screen (three stat tiles, row 12):** `2` lines of C#, `13` IL
  instructions (cyan), `?` bytes of 6502 (yellow; slides 8 and 9 answer it).
- **Build:** on entry the code and the first tile. Presses 1-2: the others.
- **Say:** "Here is the program we will follow all the way down: a loop
  that prints a line ten times. Console.WriteLine is one of the few .NET
  calls the compiler maps itself, to the C64's own print routine. Roslyn
  turns it into thirteen IL instructions; from there it's ours."
- **Sources:** snippet S3; the IL from the built `Hello.dll` (13
  instructions, `ldc.i4.0` to `ret`). Console.Write/WriteLine(string):
  `Compiler/Diagnostics.cs` ("Only Console.Write and Console.WriteLine
  with a single string argument are supported"), `asm/system.asm`.

### Slide 7 — One macro per IL

- **Layout:** code (hi-res): one 13-line panel, IL left, macros right.
- **Title:** `One macro per IL` (16)
- **On screen (code, 13 lines):**

```code
ldc.i4.0        #stack_push_int8 0
stloc.0         #zp_pull_value8 zp_local0
br.s TEST       jmp TEST
LOOP: ldstr     #stack_push_pointer STR
call WriteLine  jsr Console_WriteLine
ldloc.0         #zp_push_value8 zp_local0
ldc.i4.1        #stack_push_int8 1
add             #add8
stloc.0         #zp_pull_value8 zp_local0
TEST: ldloc.0   #zp_push_value8 zp_local0
ldc.i4.s 10     #stack_push_int8 10
blt.s LOOP      #branch_less8 LOOP
ret             #sf_exit 0, []
```

- **On screen (under the panel, accent):** `64tass macros: the 6502 stack
  is IL's`
- **Visual:** the IL in violet (.NET), the macros in cyan (ours), from
  character 16 (cell 15).
- **Build:** on entry the IL. Press 1: the macros. Press 2: `i++`
  (`ldloc.0` to `stloc.0` and their macros, rows 11-14) boxed. Press 3:
  the line under the panel.
- **Say:** "IL is a stack machine: push zero, store it in i, push i, push
  one, add, store. The first translation is one 64tass macro per IL
  instruction, and that works because the 6502 has a stack too: values
  being computed live on it. i already has a zero-page byte of its own.
  Keep an eye on i++: these four."
- **Sources:** snippet S3's `Program.asm`: the macros the optimizer
  replaced are kept there as `; OPT` comments, which are exactly this
  column (with `jmp`, `jsr` and `#sf_exit`, which it kept). Local
  promotion to zero page (`zp_local0`) and static frames (`#sf_exit`) are
  already on; this is the default build before the peephole optimizers.

### Slide 8 — 55 bytes of 6502

- **Layout:** code (hi-res): one panel, the loop's 6502 in three columns
  (up to `WriteLine`, `i++`, the test), at cells 3, 20 and 27.
- **Title:** `55 bytes of 6502` (16)
- **On screen (code, 13 rows):**

```code
lda #0                   lda $53   TEST: lda $53
pha                      pha       pha
pla                      lda #1    lda #10
sta $53                  pha       pha
jmp TEST                 pla       pla
LOOP: lda #>STR          sta $32   sta $30
pha                      pla       pla
lda #<STR                clc       sec
pha                      adc $32   sbc $30
jsr Console_WriteLine    pha       bvc +
                         pla       eor #$80
                         sta $53   + bmi LOOP
                                   rts
```

- **On screen (under the panel, accent):** `i++: 4 macros, 12
  instructions, 17 bytes`
- **Build:** on entry the code and the line. Press 1: the middle column
  (`i++`) boxed, cells 19-25.
- **Say:** "And a macro is just 6502. Here's the whole loop, one macro per
  IL instruction: fifty-five bytes. i++ is this column: twelve instructions,
  seventeen bytes, mostly pushing a value and pulling it straight back."
- **Sources:** the 64tass listing of snippet S3 with the optimizers and
  TopOfStackInA off (see "Measurements"): `$1314-$134A`, 55 bytes;
  `$1326-$1336` is i++, 17 bytes. The test's `sec` to `eor #$80` (five
  bytes more than the `cmp` that was here before) makes the signed
  comparison right over the whole range of an `int`.

### Slide 9 — 24 bytes of 6502

- **Layout:** as slide 8, the same three columns.
- **Title:** `24 bytes of 6502` (16)
- **On screen (code, 7 rows):**

```code
lda #0                   inc $53   TEST: lda $53
sta $53                            eor #$80
LOOP: lda #>STR                    cmp #$8A
pha                                bcc LOOP
lda #<STR                          rts
pha
jsr Console_WriteLine
```

- **On screen (two stat tiles, row 16):** `55 -> 24` bytes for the loop,
  `17 -> 2` bytes for i++: one inc. The panel is only as tall as its code.
- **Build:** on entry the code. Press 1: `inc $53` boxed. Press 2: the tiles.
- **Say:** "And this is what the compiler really writes. i++ is one inc.
  The comparison with ten doesn't touch the stack, and i starts below
  ten, so there is no jump to the test on the way in. Same loop,
  twenty-four bytes: less than half." (If asked about `eor #$80`: an int is
  -128 to 127, and flipping the top bit of both sides makes one unsigned
  `cmp` right for all of them.)
- **Sources:** the 64tass listing of the default build of snippet S3:
  `$1314-$132B`, 24 bytes.

### Slide 10 — 70 bytes to 24

- **Layout:** chart + code (hi-res): the loop's C# in a code panel (rows
  5-8), then four steps on rows 10, 13, 16 and 19, one `PassRow` each.
- **Title:** `70 bytes to 24` (14)
- **On screen:**

```screen
One macro per IL   70 B
lda localsStack-1,y ; i
+ Static frames    55 B -15
lda $53 ; i: a zero-page byte
+ Fused macros     26 B -29
inc $53 ; i++: was 17 B
+ Stack top in A   24 B -2
; pha, pla before cmp: gone
```

- **Visual (as built):** each step: the pass name in white (cells 2-11;
  `+`: each pass comes on top of the ones above), a bar 6 px high from
  cell 13 at 2 px a byte (70 B = 140 px), the byte count after the bar in
  white and the saving in cyan, both built from the numbers; under the
  bar the 6502 it changed in the code face, white, its comment Grey3.
  Bars Grey3, the result's cyan.
- **Build:** on entry the code and step 1 (70 B). Presses 1-3: one pass
  each: its name fades in, its bar grows from the left, its count and
  saving appear as the bar stops, then its code line fades in.
- **Say:** "Here is the same loop with the compiler's passes switched on
  one at a time; every number is measured, the same compiler with the
  other passes off. One macro per IL instruction, with i on the locals
  stack: 70 bytes. Static frames give i a fixed byte in zero page: 55,
  the code of slides 7 and 8. The optimizer then fuses macros it
  knows: push i, push one, add, store i is one inc; comparing with a
  constant needs no stack; i starts at zero, so the jump to the test
  goes: 26. And top of stack in A keeps the value in the accumulator:
  24. Close to what you would write by hand."
- **Sources:** snippet S3 compiled by a scratch copy of the compiler that
  can switch passes off (see "Measurements"): 70 with static frames off
  (`C64_STATIC_FRAMES=0`) and local promotion, the fusing optimizers and
  TopOfStackInA off; 55 with static frames on; 26 with the optimizers on
  too (TopOfStackInA still off); 24 the default build. The code lines are
  from the same listings: 70 B reads i as `lda localsStack-1+0,y` (after
  `ldy stackPointer`) and ends with `jmp Method_Leave_1`; 55 B as `lda
  zp_local0` ($53); 26 B has `inc zp_local0` for i++ (17 bytes before,
  slide 8), no `jmp` into the test, and `eor #$80` / `cmp #$8a` with a
  `pha`/`pla` before it; 24 B is the default build, `Program_Main` =
  `$1314-$132B`.

### Slide 11 — (the C64 boot screen)

- **Layout:** the C64's own text screen: light blue border, blue
  background, light blue ROM font; no deck chrome, no title.
- **On screen (on entry):**

```screen
    **** COMMODORE 64 BASIC V2 ****

 64K RAM SYSTEM  38911 BASIC BYTES FREE

READY.
```

  with the blinking cursor under READY.
- **Build:** press 1: `LOAD"HELLO",8,1` typed (5 frames a key), then
  `SEARCHING FOR HELLO`, `LOADING` (1.5 s), `READY.`. Press 2: `RUN`
  typed, ten `HELLO FROM C#` lines, a blank line, `READY.` and the
  cursor, blinking until the slide ends.
- **As built:** `Deck.TextScreen` switches to character mode and back:
  the text screen at $0400 is also the deck's colour save buffer, so the
  slide cuts in and out instead of fading. What the C64 prints is written
  blue on blue before the screen is shown and turned light blue to print;
  typed lines are written hidden when typing starts and shown a cell at a
  time, the cursor being the reversed cell.
- **Say:** "And this is it running: load it, run it. Ten lines, from C#,
  on a Commodore 64. (It is a slide, of course; the real one looks the
  same.)"
- **Sources:** the real program (snippet S3) in VICE: autostarted, it
  shows exactly these lines (screenshot checked line for line, case
  included: Console_WriteLine prints lowercase letters as capitals in the
  default character set, `asm/system.asm`). 38911: the C64's own boot
  message.

## 4. Built with this

### Slide 12 — Built with this

- **Layout:** full-bleed + split: asset A1 in multicolour on rows 0-20,
  split at row 21, a hi-res band below. **No deck chrome** (no footer,
  slide number or progress bar). Row 21 stays empty and black (the first
  line under a split must be blank); the title and two lines use rows
  22-24.
- **Title:** `Built with this` (15), in the 8x8 font (the band has no
  room for the large font), accent colour, as a lower third: the title on
  row 23 at the left, after a short arrow (rows 22-24, column 2) pointing
  up at the picture; the two lines on rows 22 and 24 from column 18, so
  every line keeps 16 px of leading.
- **On screen (rows 22 and 24):**

```screen
Catacombs: 4,621 lines of C#
61 rooms, 6,440 bytes still free
```

- **Visual:** the whole of A1 (Catacombs room with the skeleton guardian,
  torches lit). The arrow in the left margin points up at the split line.
- **Alive (as built):** the picture is that room without characters,
  rendered by Catacombs' own `art/room_art.py` (room (5,3): moss theme,
  doors north, west and south, a puddle; `art/slides/make_room.py`, embedded
  as `img_Room`). Over it, until the last press: the torches flicker
  (Catacombs' four flame frames, a random one on alternating torches every
  fourth frame), and three of the game's characters move as hardware
  sprites with the game's frames and colours: the adventurer walks across
  the front, the skeleton guardian paces in the doorway (only as near as
  y 140, so the adventurer always passes in front), a bat flits along
  the torch-lit band between the torches (black on orange, x 96-224). The facts fade in on presses 1-2 while it runs; the
  sprites are hidden before the fade-out.
- **Build:** on entry the picture and the title. Presses 1-2: one line
  each.
- **Say:** "The biggest thing built with it so far: Catacombs, a dungeon
  crawler. Every line of game logic is C#, and this very screen shows one
  of its tricks: the room is multicolour, the text below it hi-res,
  switched by a raster interrupt, which is one C# call."
- **Sources:** 4,621: `wc -l Catacombs/*.cs` at `3607965`. 61 rooms: floor
  cells in `Catacombs/Maze.cs` `Grid` (12x12, nonzero = floor), counted.
  6,440: `$CC00` - the heap's start (`heap` = `$B2D8` in the labels of a
  build at `3607965`), the quantity Catacombs/TECH.md describes under
  "Free memory". Game logic is C#: Catacombs/AAA-BRIEF.md
  ("Gameplay state lives in C#"); its `RawAssembly` blocks hold only data
  tables, checked at `5216d06`. The split: Catacombs/TECH.md ("Raster
  split", `SetSplit(21, ScreenMode.Bitmap)`, "Keep the first pixel line
  of the lower part ... empty"). Picture: `art/ART.md` (A1 from
  `MONSTERROOM_12.png`).

## 5. The hard part

### Slide 13 — Built by Opus 5.5

- **Layout:** quote (hi-res): a 1 px cyan bar down the left of the body
  (cell 2, rows 5-20, a vertical `Rule`) and the prompt in white body text
  from cell 3, one line a row, wrapped to the face's real widths (at most
  280 px, so every line ends by pixel 304): 14 lines and two paragraph gaps
  fill rows 5-20 exactly.
- **Title:** `Built by Opus 5.5` (17)
- **On screen (the user's prompt for Catacombs, grammar corrected):**

```quote
I want you to build Catacombs at the level of cutting-edge C64 games. It
should be utterly perfect and visually beautiful, with every single thing
done at AAA quality, from textures to anything you can think of. You can
modify the compiler as you see fit, but those modifications must be
generic improvements.

Fan out sub-agents and have them tackle each item individually, so that
the game is utterly perfect. You should /loop on each item and have a
separate sub-agent check it visually to ensure it looks triple-A. That
sub-agent should be a really harsh critic, and if it doesn't look
triple-A, it should keep going.

Don't stop until each sub-agent is utterly wowed by the quality. /loop
until it's utterly perfect. Fan out sub-agents.
```

- **Build:** on entry the first paragraph; presses 1 and 2: the second and
  the third.
- **Emphasis:** body grey, with `beautiful, with every single thing done at
  AAA quality`, `a really harsh critic` and `Don't stop until each sub-agent
  is utterly wowed` in cyan.
- **As built:** `Slides/Part1/PromptSlide.cs`, one `Quote` element for all
  the lines (an empty line is a gap and a build step): every element's
  `Draw` is virtual, so it gets no static frame and each element costs; the
  slide is about 1,210 bytes, 750 of them the text.
- **Say:** "And the credit for that game goes to Claude: Opus 5.5 built it,
  from this one prompt. Including the compiler changes it needed, as long
  as they were generic."
- **Sources:** the prompt as the user gave it (grammar corrected at the
  user's request).

### Slide 14 — The hard part

- **Layout:** section (hi-res).
- **Title:** `The hard part` (13)
- **On screen:**

```screen
A garbage collector, on a 6502
```

- **Visual:** the section master: the `sec_chip` icon (6x6 cells, rows
  3-8) on the content's left edge, the title in the 32 px face (rows
  10-13) under it, the line above as the Grey3 subtitle (row 15).
- **Build:** on entry everything.
- **Say:** "One thing C# takes for granted that a 6502 does not have: a
  garbage collector."
- **Sources:** agenda of slide 15.

- **As built** (`Slides/Part2/HardPartsSlide.cs`): the section master
  (`Master.Section`). History: it had a row of topic icons (A6) with a
  word under each, `objects`, `GC`, `strings & floats`, shrinking as their
  slides were cut; with "Borrow, not build" gone only `GC` was left, so the
  row became the subtitle, and the section number (`05`, from an old
  seven-section outline that meant nothing in the 16-slide talk) went
  from the master: the icon now stands where the number was, over the
  title, so the slide reads icon, title, subtitle with nothing missing.

### Slide 15 — GC without a scan

- **Layout:** diagram (hi-res, animated: the existing GarbageCollectorSlide
  logic on the new theme).
- **Title:** `GC without a scan` (17)
- **On screen (right side, labels that light up per phase):**

```screen
1 Roots: counted
2 Mark: follow references
3 Sort by address
4 Slide down: compact
```

- **Visual:** the existing animation: six object boxes in a row (1 and 3
  are roots, cyan), a heap strip below, a small mark stack. Marked objects
  turn orange, dead ones fade to black, then the heap blocks slide left to
  close the gaps (new: the compaction step, which today's slide skips).
- **Build:** on entry the objects. Each press advances the animation one
  step (as today); the phase label lights up as its phase starts.
- **Say:** "Every store of a reference into a local, a parameter or a
  static field updates a count, so the roots are known without scanning
  the stack. References between objects are traced; then the live objects
  are sorted by address and slid down. It runs only when you call
  GC.Collect()."
- **Sources:** `asm/GC.asm` (`GC_Collect`: `trackObjects`,
  `fillSortTable`, `quicksort`, `sweepAndCompact`); root counting:
  `asm/helper/heap.asm` (`stsfld`: `dec`/`inc objTableRootCount`),
  `asm/helper/localsStack.asm` (`locals_pull_param_8`),
  `asm/helper/stack.asm` (`stack_pull_int_ref`, `deref`); heap-to-heap
  references traced, not counted: `asm/helper/object.asm` (comment above
  `NewObjArrayInitL`); only on an explicit call: `Compiler/Diagnostics.cs`
  ("Only GC.Collect() is supported") and
  `Compiler/ILMethodCachedFieldAccessPass.cs` ("This GC only ever moves an
  object via an explicit GC.Collect() call").

- **As built** (`GcSlide.cs`, critic round 1): one press per phase (4), the steps inside a phase paced (0.4 s). Objects in a 3x2 grid on the left (id, references), `root` in cyan under 1 and 3; the four phase labels on the right, the current one white; the mark stack as a line of ids; the heap below, labelled `heap`, in address order 3, 1, 6, 4, 2, 5. Traced = yellow bar, marked = cyan bar, card and heap block alike (text on the cards stays white). Sort: the stack line becomes the sort table, `1 3 4 5` (handle order) rewritten as `3 1 4 5` (address order), the moved ids in yellow. Slide down: 2 and 6 dim, `2 -> 6 -> 2: a dead cycle` replaces the table, they fade out, the live blocks slide left cell by cell.

## 6. Small and fast

### Slide 16 — Small and fast

- **Layout:** section (hi-res).
- **Title:** `Small and fast` (14)
- **On screen:**

```screen
Pay only for what you use
70 -> 24  bytes, the loop
-42%      game, same C#
+30%      3D fps, same C#
```

- **Visual (as built):** the section master: the chart icon (6x6 cells,
  rows 3-8) on the content's left edge, the title in the 32 px face (rows
  10-13), line 1 as the subtitle (row 15). Lines 2-4 are three stat tiles
  side by side (`StatTile`, 11 cells each): a 1 px Grey2 rule (row 17), the
  figure in the 16 px face (rows 18-19), a Grey3 caption (row 20).
- **Build:** on entry line 1. Presses 1-3: a tile each.
- **Say:** "One rule for every optimization and feature: a program that does
  not use it pays nothing. Within that rule the compiler got much tighter:
  the loop went from 70 bytes to 24, Hunchback, a full game, got 42%
  smaller, and the demo's cube runs 30% more frames a second, both with
  their C# unchanged."
- **Sources:** CLAUDE.md ("Pay only for what you use", "`.weak Flag_X`",
  "an unrelated change must leave its segment sizes identical"). 70 -> 24:
  slide 10. -42%: Hunchback's source of `1e1a44e`, program bytes 36,847
  with that commit's compiler and library -> 21,257 with those of
  `3607965` (-42.3%). (The game itself has changed since: `60ab6ef`,
  `c344cfc`; so not slide 17's figure.) Both under "Measurements".
  +30%: the rotating cube of `Demo` (`Demo/RotatingCube.cs`, unchanged since
  `2750be7`), frames per second on a PAL C64 in VICE, from the jiffy clock at
  every `SwapBuffers` over its first ten-second turn: 11.04 with the compiler
  and library before `ecccf2a`, 14.40 at `3607965`.

## 7. Testing

### Slide 17 — 1983 vs C#: 1.5x

- **Layout:** picture + split (multicolour rows 0-14, hi-res below), as
  slide 12; no title row: the heading sits under the picture.
- **Heading:** `1983 vs C#: 1.5x` (16), centred, 16 px face, rows 16-17.
- **On screen (the bars; `label | bar | bytes`, code and data together):**

```screen
1983     [=========      ] 17,408
C# port  [===============] 26,672
```

- **Visual (as built,** `Slides/Part3/HunchbackSlide.cs`**):** a band of
  the port's screen at full resolution, 40x15 multicolour cells
  (`shot_hunchback`, 463 bytes, art/presentation_art.py
  `hunchback_thumb`): char rows 3-17, from the bell tower to the pits,
  without the score panel and the ground; a guard thrusts his pike up as
  Quasimodo runs past. Under the split the heading, then one pair of bars
  from cell 10 on rows 19 and 21, 6 px high, scaled so the port (26,672) is
  160 px; the original's bar Grey3, the port's cyan; labels Grey3 from
  cell 2, byte counts white after the bars. Column budget: label 7 | gap
  1 | bar 20 | count 6 = 34. An earlier version split code and data into
  two pairs; one total reads better, and the split is said.
  The bars are drawn by the slide itself: BarChart or ButterflyChart are
  not otherwise in the deck, and ButterflyChart alone is 1,810 bytes,
  more than the deck had left.
- **Build:** on entry the picture, the heading and the footer. Press 1:
  the bars.
- **Say:** "Hunchback, Ocean's 1983 game, ported to C#.
  The original is hand-written 6502: 17 kilobytes, code and data. The C#
  port: 27. Where does it go? Not the data: graphics, tables and text are
  the same size (9,979 and 9,476). It's the code: well over twice the
  hand-written assembly (7,429 and 17,196). A stack
  machine pushes everything, and a C# `ulong` is 16 bits where the
  original used a byte. Every optimization in this compiler chips away at
  that bar, and every one of them had to be proven correct, which brings
  us to the tests."
- **Sources:** the original: the byte-exact disassembly of the 1983
  release (`Original\*.asm`, CBM prg Studio project, not in this repo),
  whose memory map fills $3C00-$7FFF = 17,408 bytes: the sections of
  Main.asm (code) 7,429, Memory.asm (sprites 3,968, characters 1,728,
  title screen 1,606, tables 1,907, text 766) 9,979. The port:
  `Hunchback\measure.bat` (re-measured at `3607965`), the 64tass listing
  (`prg\dump.asm`): bytes on `.` lines (instructions, runtime included)
  17,196, on `>` lines (data, the 13-byte BASIC line included) 9,476;
  26,672 in all, 1.53x 17,408, shown as 1.5x. The picture: `art/src/shots/HUNCHBACK_PITS_9.png`
  (the PITS scene build, see presentation_art.py).

### Slide 18 — Tests run on 6502

- **Layout:** code (hi-res), three text lines below.
- **Title:** `Tests run on 6502` (17)
- **On screen (code, 6 lines):**

```code
[TestCase(5, ExpectedResult = 6)]
int TestIncrement(int value)
{
    var a = value;
    return ++a;
}
```

- **On screen (text):**

```screen
NUnit finds it, runs it, reports it
5 goes in via $09E0
6 comes back at $2C
The body never runs as .NET
```

- **Visual (as built):** the code panel shows the C# exactly as written.
  The code face changes colour only on a cell edge (every 4 characters) and
  a cell has one colour, so `5` and `6` keep the code's colour and get a
  1 px underline instead; `var` and `return` are cyan, and `int` stays
  white in both places (as a parameter type it can't start on a cell edge).
  The two numbers lead text lines 2 and 3 in the accent colour (the same
  two numbers travel through the next slide). A small NUnit-style green
  tick beside `[TestCase]` on the last press.
- **Build:** on entry the code. Presses 1-4: one text line each; the tick
  with the fourth.
- **Say:** "An ordinary NUnit test case: 5 in, 6 expected. But the method
  body is compiled to 6502 with the rest of the test project. When NUnit
  calls it, the call is intercepted: the 5 is written into emulated
  memory, and the 6 is read back from address $2C."
- **Sources:** `Test/ArithmeticTests.cs` `TestIncrement` (lines 10-18 at
  `5216d06`): its first `[TestCase]` only, and the `public` modifier left
  out for width. `$09E0`: `CopyMethodArgumentsToEmulator`
  (`ARGUMENTS_ADDRESS = 0x9e0`, the argument count there, the arguments
  after it); `$2C`: `RETURN_VALUE_ADDRESS = 0x2c` read by
  `EmulatorArgumentMarshaling.ReadReturnValue` into `args.ReturnValue`
  (`C64TestFramework/RunInEmulatorAspect.cs`). CLAUDE.md (`C64TestFramework`,
  `Test/`: "the test method body is actually compiled to 6502 and executed
  on the emulator, not run as normal C#").

### Slide 19 — PostSharp swaps it

- **Layout:** diagram (hi-res): a numbered flow, a timeline down the left.
- **Title:** `PostSharp swaps it` (18)
- **On screen:**

```screen
1 Load prg/unittest.prg
2 Method -> $09FE, arguments -> $09E0
3 Run from $1000
4 $20: 0 pass, $FF fail, $FE fault
5 Message at $2E/$2F, value at $2C
Over 1,000 test cases, all on 6502
```

  (Not "~1,040": `~` is the arrow glyph in the deck's fonts, and the count
  keeps growing.)

- **Visual (as built):** the steps as a timeline: each step's number in
  cyan on a thin Grey2 rail down the left margin, its text after it, one
  step every 2 rows. Each group has a Grey3 header row above it with a
  coloured dot: violet `RunInEmulatorAspect.OnInvoke` (row 5) over steps
  1-3 (rows 7, 9, 11), green `CopyResultFromEmulator` (row 14) over
  steps 4-5 (rows 16, 18); headers and step texts start on column 4, a
  cell clear of the rail. The last line on row 21 in the accent colour. (The
  integration cut the memory strip: the address chips and their dotted
  leaders, to fit memory; the addresses stay in the step texts.)
- **Build:** on entry step 1. Press 1: steps 2-3. Press 2: steps 4-5.
  Press 3: the last line.
- **Say:** "PostSharp weaves an aspect into every test method at build
  time. It loads the compiled test program into SimpleEmulator, our
  own 6502 emulator, writes the method's address and arguments into
  memory, runs it, and reads back one result byte: zero passes, otherwise
  the message pointer becomes the NUnit failure. The return value, our 6,
  comes back from $2C. Every green test passed on an emulated 6502."
- **Sources:** `C64TestFramework/RunInEmulatorAspect.cs` at `5216d06`:
  `OnInvoke` (InitEmulator, CopyMethodArgumentsToEmulator,
  `emulator.Start(0x1000)`, CopyResultFromEmulator); `InitEmulator`
  (`SetMemory(0x09fe, GetMethodAddress(...))`, `LoadPrg(... ".prg")`);
  `CopyMethodArgumentsToEmulator` (`ARGUMENTS_ADDRESS = 0x9e0`, count byte
  first); `CopyResultFromEmulator` (`GetMemory(0x20)`, `FAULT_RESULT =
  0xFE` with the code in `$2E`, a nonzero result fails with
  `GetMessage`, `RETURN_VALUE_ADDRESS = 0x2c`). `$FF` and the message
  pointer at `$2E/$2F`: the comment in the same method ("Distinct from
  Assert_Fail's $FF, whose $2E/$2F is a message pointer") and CLAUDE.md.
  Assembly-wide weaving: `Test/assembly.cs` (`[assembly:
  RunInEmulatorAspect(AttributeTargetTypes = "Compiler.Test.*", ...)]`);
  PostSharp at build time: CLAUDE.md ("Running the full test suite").
  Over 1,000: the cases NUnit runs at `3607965`: 595 in `Test/`, 150 in
  `Test.Runtime/`, 299 in `Test.Language/`, 1,044 in all. Three compiled
  test programs exist (`prg/unittest.prg` for `Test/`,
  `prg/unittest_runtime.prg` for `Test.Runtime/`,
  `prg/unittest_language.prg` for `Test.Language/`, named by `[assembly: UnitTestProgram(...)]`, CLAUDE.md);
  the slide shows the first.

### Slide 20 — Debug C# on a C64

With the live demo cut, this mock is the only place the talk shows
debugging. It was a hidden appendix (D from the PostSharp slide); the user made it
a regular slide, just before the close, at the integration.

- **Layout:** diagram (hi-res): a mock of the VS Code debugger, drawn by
  the engine, feature list on the right.
- **Title:** `Debug C# on a C64` (17)
- **On screen (right column, cells 20-38):**

```screen
Breakpoints on
C# lines
F10, F11, Shift+F11
Locals, fields,
arrays, hover
Edit a value
Registers and
6502 disassembly
```

- **Visual:** left (cells 1-18, rows 4-21): a VS Code mock in the theme's
  greys. An editor panel (rows 4-13) with four real lines of
  `Demo/RotatingCube.cs` in the 8x8 font (each at most 18 columns):
  `public void Step()`, `{`, `  BuildBasis();`, `  long bcx = cx_;`.
  A red dot in the gutter and a yellow line highlight on
  `long bcx = cx_;`. Below it a Variables panel (rows 15-21) listing, all at the top
  level (the extension flattens `this`'s fields in, no `this` node):
  `cx_` 10, `camZ_` 606, `velX_` 4, `angleY_` 1: the demo's own values the
  second time it stops there (`Start()` sets angle 0, velX 4, zOffset 0 and
  velZ 6; one step on, `cx_` = `SinY[1]` = 64 * sin 9 degrees = 10 and
  `camZ_` = 600 + 6). A small breadbox-blue square in the corner labelled `VICE`
  with a thin line to the highlighted row (the stop). As built: the
  editor's caption is the file name, the `VICE` tag sits in that tab row,
  a light-blue elbow runs down the panel's right side to the stop line,
  and the breakpoint dot sits in a one-cell gutter left of the code. A
  regular content slide: number and progress bar in the footer.
- **Build:** on entry the editor. Press 1: the red dot. Press 2: the
  yellow stop line and the `VICE` link. Press 3: the Variables panel.
  Presses 4-7: the feature lines in pairs.
- **Say:** "And when it goes wrong, you debug it as C#. Set a breakpoint in
  VS Code, press F5: the program is built, started in VICE, and stops on
  your line. Step over, into and out, look at locals and object fields,
  even change a value and continue. Only the innermost method's locals are
  shown; that's the current limit."
- **Sources:** `vscode-extension/README.md` at `5216d06`: "What works"
  (gutter breakpoints, "Step over (F10), step into (F11), step out
  (Shift+F11)", Variables with locals, parameters and `this`'s fields,
  expandable objects/arrays, "Editing a value ... in either test mode or a
  live VICE session", "Registers and disassembly", "Watch panel, Debug
  Console, and hover tooltips"), "Debugging a whole program on VICE"
  ("build a C64 program (`Demo`, `Hunchback` or `C64Presentation`), run it
  on a real VICE and stop at breakpoints in its C# source"; "Limits:
  locals are only resolved for the innermost method"). Launch configs:
  `.vscode/launch.json` ("Debug Demo on VICE", "Debug Hunchback on VICE",
  type `c64vice`). The code lines: `Demo/RotatingCube.cs` lines 176, 177, 178 and 187
  (the lines between them left out).
  Commits: `57d05fe` (step-debugger for unit tests, CLI + VS Code DAP),
  `950600a` (object/array inspection, registers, disassembly), `a3ade3f`
  (watch, hover), `98c2604` (run a program on VICE from VS Code and stop
  at breakpoints), `ac88e7f` (step-over/step-out, editable locals).

## 8. Close

### Slide 21 — Thank you

- **Layout:** title (hi-res, plus sprites).
- **Title:** `Thank you` (9)
- **On screen:** the number line in the large title font (at most 18
  characters, e.g. `NNNN BYTES FREE`, in capitals and without a thousands
  comma like the C64's own boot screen, "38911 BASIC BYTES FREE"), the
  rest in the 8x8 font:

```screen
21 slides of C#, and still
NNNN BYTES FREE
github.com/balazsmolnar/C64-IL-Compiler
```

- **Visual (as built):** the C# and Commodore logo sprites settle side by
  side above the title, C# on the left as on the cover. "Thank you" in the
  32 px face on rows 7-10; "21 slides of C#, and still" on row 12; "NNNN
  BYTES FREE" centred in the 32 px face in the accent colour, rows 14-17;
  the URL on one line, small and grey, on row 21. The count-up has a fixed
  3-cell slot per digit; a changed digit is a block of ready tiles
  (`art/digits/make_digits.py`, 960 bytes) copied with `DrawTiles`, so it
  replaces the old one in place and no frame shows a digit half drawn or
  missing (about 15 steps, 3 frames apart). A 2-cell gap before "BYTES
  FREE" fits up to 4 digits; a 5-digit number puts "BYTES FREE" under it
  in the 16 px face (rows 18-19). The sprites hide as the slide fades out.
- **Build:** on entry the title and the URL. Press 1: line 1. Press 2:
  the number, counting up from 0 to its value in about a second; the talk
  ends on it.
- **Say:** "Remember slide one, 'this slide is a C# program'? So were the
  other twenty. A C64 boots with 38911 BASIC BYTES FREE; after all of
  them, this deck still has this many. Thank you."
- **Required output of the Slides phase:** the real number, measured on
  the final build and put on this slide; the deck is not done while the
  slide says N,NNN. It is the free memory **before the heap**: the
  Catacombs/TECH.md "Free memory" formula with no heap reserve, so it is
  not a judgement call. Run `C64Presentation\measure.bat`; free = $CC00 -
  the heap's start (`heap` in `prg\presentation.labels`). The heap starts
  at the program's end (`Sprite_InitData`: the last `Data:` line ends
  further on, with the sprite frames that are moved under the I/O area at
  startup and whose space the tables and heap then reuse) + 56 (tables
  and string buffers without `DrawText`; 1,080 with it) + the static frames
  not in zero page (the compiler's "Static frames: ..., N bytes", less the
  "M in zero page"), as in TECH.md's worked
  example. Write it without a comma, as the boot screen does. Report it
  with the commit it was measured on. Slide 12's Catacombs figure (6,440)
  is the same quantity ("left for more code, assets and the heap").
- **As measured with the stat tiles and the real error on slide 4**, the
  compiler of `3607965`: heap `$C4B2`: **1870 BYTES FREE** (2203 before
  them). The whole deck runs through in the AUTO
  scene without a fault; `heapPointer` - `heap`, sampled all through that
  run, peaks at about 700 bytes.
- **As measured with the prompt slide (13) added and
  `ILMethodLoopEntryOptimizer` in the compiler**: program end `$C7D0`,
  + 56 + 26, heap `$C822`: 990 bytes free (951 before that pass,
  which dropped ten loop-entry jumps, 30 bytes; 983 before the footer
  read its two numbers into locals, `Helper/Master.cs`, 7 bytes). It fits because the
  under-I/O data (sprite frames, then the cover) now loads as far as it
  goes below the program, $0810-$0FFF, and only the rest at its end
  (`Compiler/Templates/ProgramEntry.asm`, `IO_LOAD_LOW_BYTES` /
  `IO_LOAD_HIGH_BYTES`): before, all 1,216 bytes of frames went after the
  program, which then had to end by $CC00 - 1,216. The whole deck runs
  through in the AUTO scene without a fault.
- **As measured with `i++` boxed and the loop's whole 6502 on two slides
  (8 and 9, replacing "Macros are 6502")**: program end `$C330`, + 56 +
  26, heap `$C382`: 2174 bytes free.
- **With the passes slide moved to slide 9 for the hello loop** (and "50
  bytes to 25" dropped): program end `$C09F`, + 56 + 26, heap `$C0F1`:
  2831 bytes free.
- **With slides 6-10 first added (the hello loop, replacing "IL is a
  stack" and "Add costs 43 bytes")**: program end `$C313`, + 56 + 26
  (static frames not in zero page), heap `$C365`: 2203 bytes free.
  Before them, after the faster shape fills (238 bytes), the program
  ended at `$B99F` (4624 free). The five slides cost 2,411 bytes more
  than the two they replaced: about
  1,300 of strings (the code is every line of it), the rest their
  elements and the text-screen slide. The heap peak below was measured
  before them; their own objects are a few small arrays.
- **Before that, with the static frames in zero page**: program end
  `$B8B1`, + 56 + 25 (the static frames that do not fit in zero page; 60
  of the 85 do), heap `$B902`: **4862 BYTES FREE** (1,493 more than the
  3369 measured with the Hunchback slide (13): program end `$BE4A`, + 56
  + 85, heap `$BED7`. For that one the
  runtime got 1,020 bytes smaller first: a smaller GC, shared routine
  endings, unused routines no longer linked; then this slide added its
  463-byte picture and its code; then the compiler saved 482 more: empty
  library calls dropped, the last argument byte passed in A). Before, with the passes slide (and without "Borrow, not
  build"): program end `$C4B4`, + 56 + 85 (static frames), heap `$C541`:
  **1727 BYTES FREE** (four digits, so "BYTES FREE" stays on the number's
  row). At the integration it was 1402 (heap `$C686`). The deck's heap
  peaks at 530 bytes (slide 20, the debugger mock; the passes slide 509 before its
  rows became four `PassRow`s, fewer objects since), inside that with
  1,197 bytes to spare. Measured in VICE on the AUTO scene build
  of the whole deck: a remote-monitor breakpoint on
  `KeyBoard_WaitForAdvance` (each build step and the end of each slide)
  and on `GC_Collect` (before each slide), reading `heapPointer` ($FB/$FC)
  minus `heap` each time (`.debug-tmp` harness, not checked in). The old
  peak, about 640 bytes, was the Borrow slide's.
- **Sources:** this project (`C64Presentation/`); `git remote -v`;
  Catacombs/TECH.md (free-memory formula). "38911 BASIC BYTES FREE": the
  C64's power-on screen (Commodore 64 Programmer's Reference Guide).

---

## Cut slides (kept for reference)

Cut by the user to fit memory and length. Their text, visuals and sources
are kept so a slide can be restored; nothing here is built.

### Cut — 43 bytes to 12 (was slide 12, then 15)

**Cut.** Replaced by slide 9, the same slide for the hello loop
(65 bytes to 25), when the passes moved into "How it works".

- **Layout:** chart + code (hi-res): the C# on top, then a waterfall of
  four bars, one per compiler step, each with the real 6502 it changed
  under it.
- **Title:** `43 bytes to 12` (14)
- **On screen (code, 1 line, 41 columns in the 6 px code face):**

```code
static uint Add(uint a, uint b) => a + b;
```

- **On screen (the steps; `label | bar | bytes`, then the code line):**

```screen
One macro per IL   [43 B]
  #locals_push_value8, #add8
+ Static frames    [18 B  -25]
  lda SF_TOP-511   ; no prologue
+ Stack top in A   [14 B  -4]
  ; pha, pla x2: gone
+ Operand fusion   [12 B  -2]
  lda SF_TOP-511   ; a: no pha/pla
```

- **Visual (as built,** `Slides/Part3/PassesSlide.cs`**):** the C# in a
  code panel (rows 5-7), coloured as on slides 6-7. The steps on rows 9, 12,
  15 and 18, each three rows, one `PassRow` each: the pass name in white
  (cells 2-11; `+` on rows 2-4: each pass comes on top of the ones above),
  a bar 6 px high from cell 13 at 4 px a byte (43 B = 172 px, the
  longest), the byte count 6 px after the bar's last pixel in white and
  the saving one cell on in cyan, both built from the numbers (`$"{Bytes}
  B"`, `$"-{Before - Bytes}"`); under the bar, the 6502 in the code face,
  white, with its comment in Grey3 (`Theme.Com`). Column budget: label 10
  | gap 1 | bar 22 | count 3 = 36. Bars Grey3, the result's cyan. The
  first code line is cyan (macros, as on slide 7); the top-of-stack line
  is only a comment, what the pass removed.
- **Build:** on entry the code and step 1 (43 B). Presses 1-3: one pass
  each: its name fades in, its bar grows from the left, its count and
  saving appear as the bar stops, then its code line fades in.
- **Say:** "Here is a one-line Add, with the passes switched on one
  at a time; every number is measured, the same compiler with the other
  passes off. One macro per IL instruction: 43 bytes. Static frames give a
  and b fixed addresses, so the prologue that copied them into the locals
  stack is gone: 18. Top of stack in A keeps a value in the accumulator
  from the instruction that makes it to the one that uses it, and two
  push-pull pairs vanish: 14. Operand fusion, the newest, loads each
  operand straight to where the add wants it, b to zero page and a into A:
  12 bytes, six instructions. Close to hand-written, for one method. And
  for a whole game?"
- **Prepared answer** ("I'd write that in 8 bytes"): "Yes: `lda a / clc /
  adc b / rts` is 8 bytes with absolute addresses. We spend 4 more copying
  b to zero page, and the caller does the two stores either way. 12 is
  close to hand-written; 43 was not."
- **Sources:** snippet S1, compiled with the compiler of this commit, once
  per step, the passes switched off as in "Measurements" ("Passes, one at
  a time"): `Program_Add`'s bytes in the 64tass listing. 43: static frames
  off (`C64_STATIC_FRAMES=0`), TopOfStackInA and
  ILMethodIntOperandFusionOptimizer removed. 18: static frames on. 14:
  and TopOfStackInA. 12: and operand fusion, i.e. the default build. The
  code lines are from the same listings: 43 B emits
  `#locals_push_value8_ky 1` / `2`, `#add8` (here without `_ky`); 18 B reads `lda SF_TOP-511+0` and ends in `rts` instead of
  the 14-byte prologue and `jmp Method_Exit_4`; 14 B has two `pha`/`pla`
  pairs fewer; 12 B loads a straight into A (no `pha`/`pla` around b's
  load): `lda SF_TOP-512 / sta zp_param1_low / lda
  SF_TOP-511 / clc / adc zp_param1_low / rts`. Mechanisms: `18bb09d`
  (static frames), `21e84ec` (top of stack in A), `fc86ecb` and `5d479b9`
  (int operand fusion; the 16-bit half is the newest).

### Cut — Borrow, not build (was slide 11)

**Cut.** Removed to make room for the passes slide (12), with its
file `Slides/Part2/BorrowSlide.cs` (and `ColumnRule`, `BuildStep`, which
only it used); slide 9's `strings & floats` topic went with it.

- **Layout:** two-column (hi-res).
- **Title:** `Borrow, not build` (17)
- **On screen (left, cells 1-18):**

```screen
STRINGS
Zero-terminated bytes
Not on the heap
a + b: one 40-byte buffer
```

- **On screen (right, cells 21-38):**

```screen
FLOATS
C64's 5-byte format
Math: BASIC ROM routines
Sin, Cos, Sqrt
```

- **Visual:** column headings in the accent colour; a thin vertical rule
  between the columns. Under each list a byte diagram: left `C` `6` `4`  `0`  (the 0 hollow), captioned `'C64' in memory`; right `exp` `m1`  `m2` `m3` `m4`, captioned `one float: 5 bytes`.
- **Build:** on entry the headings. Press 1: left column, then its diagram. Press 2: right
  column, then its diagram.
- **Say:** "A string is just zero-terminated bytes, and
  concatenation writes into one small buffer. A float is the C64's own
  5-byte format, so the BASIC ROM that is in every C64 does the maths."
- **Sources:** strings: `asm/helper/stringops.asm` header ("raw
  null-terminated character bytes", "stringops_buffer's fixed 40-byte
  size"); not reference counted: `Compiler/TypeExtensions.cs`
  (`IsReferenceCounted`: string -> false). Floats:
  `Compiler/TypeExtensions.cs` ("Native C64 MFLPT format", 5 bytes);
  BASIC ROM routines: `asm/helper/floatBanking.asm`; Sin/Cos/Sqrt:
  `Compiler/Diagnostics.cs` ("MathF.Sin/Cos/Sqrt").

- **As built** (`BorrowSlide.cs`, critic round 1): headings in the 16 px face; each item on one line (two engine bullet lists, 2 rows apart), a byte diagram under each: `Zero-terminated bytes`, `Not on the heap`, `a + b: one 40-byte buffer` / `C64's 5-byte format`, `Math: BASIC ROM routines`, `Sin, Cos, Sqrt`.

### Cut — References: 1 byte (was slide 10)

**Cut.** Not in the 16-slide talk (cut at the integration, to fit memory).

- **Layout:** diagram (hi-res).
- **Title:** `References: 1 byte` (18)
- **On screen:**

```screen
A reference is a 1-byte handle
255 objects; handle 0 is null
Handle -> table -> heap address
Full: ?OUT OF MEMORY ERROR
```

- **Visual:** the old MemoryLayoutSlide, redrawn on the theme: an object
  table (rows "1", "2", "...", "255"; columns HEAP PTR, SIZE, REFS, ROOTS,
  VTABLE) in cyan across rows 4-11, and a heap strip in yellow across rows
  13-15 with blocks "1", "3", "2", "5" and "FREE". Arrows from row 1's
  and row 2's HEAP PTR down to their blocks. The four text lines in rows
  17-20. Nothing overlaps the footer row (today the slide counter
  overwrites the heap).
- **Build:** on entry the table header. Press 1: rows 1, 2, 255. Press 2:
  the heap strip and the two arrows. Press 3: the four text lines
  together.
- **Say:** "A reference is one byte: an index into seven 256-byte tables
  holding each object's address, size, reference fields, root count and
  vtable. So a program can have 255 live objects, and moving an object
  only changes one table entry."
- **Sources:** 1-byte reference: `Compiler/TypeExtensions.cs`
  (`GetStorageBytes()` returns 1 for classes); tables:
  `asm/helper/objectTables.asm` ("The 7x256-byte object/GC tables";
  `objTableSize`, `objTableReferences`, `objTableRootCount`, ...); handle
  0 = null: `asm/GC.asm` (`trackObjects`: "mark NULL"); faults "out of
  memory" and "too many objects": commit `3f3d760` and
  `asm/helper/fault.asm` (header: "?<MESSAGE> ERROR", red border;
  `Runtime_FaultMsg0 .text "OUT OF MEMORY"`).

- **As built** (`ReferencesSlide.cs`, critic round 1): table rows 1 and 2 only (the engine critic's table), Grey2 pointer arrows (row 1 from left of its value down the empty first cell, row 2 down from right of its value), heap strip rows 12-14 labelled `heap`, block widths 5, 3, 4, 3 (the table's sizes); text lines 1, 3, 4 on rows 16, 18, 20, and line 2 as a stat card right of them: `255 objects` / `handle 0 is null`.

### Cut — int is 8 bits (was slide 10)

**Cut.** Not in the 16-slide talk.

- **Layout:** two-column (hi-res): type table on top, code and error below.
- **Title:** `int is 8 bits` (13)
- **On screen (type table):**

```screen
int, uint     8 bits
long, ulong  16 bits
float        5 bytes
double       error
```

- **On screen (code + error):**

```code
for (uint i = 0; i < 700; i++)
```

```screen
error C64006: The constant 700
does not fit in 8 bits ... so it
would become 188.
```

- **Visual:** the error in light red with a thin red bar on its left, like
  an IDE error panel. The literal `700` underlined in the code line.
- **Build:** on entry the type table. Press 1: the code line. Press 2:
  "188" appears beside it in grey ("what it used to do"). Press 3: the
  error panel.
- **Say:** "int is 8 bits, because that is what the CPU has. A loop bound
  of 700 used to become 188 without a word; since October it is a compile
  error with the C# line number."
- **Sources:** sizes: `Compiler/TypeExtensions.cs` `GetStorageBytes()`
  (string/long/ulong 2, float 5, otherwise 1); double:
  `Compiler/Diagnostics.cs` (`Ldc_r8`: "double-precision floating point
  (double)", hint "Use float"). 700 -> 188: commit `4173f55` ("uint is
  8-bit here: 700 silently became 188"). C64006: commit `93f2aa3`
  (2026-10-28); the message is the compiler's own output for the line
  above (compiled for this storyboard), shortened with "...": full text
  "The constant 700 does not fit in 8 bits: int and uint are 8-bit values
  on the C64 (0..255, or -128..127), so it would become 188."

### Cut — Our tests lied (was slide 11)

**Cut.** Not in the 16-slide talk.

- **Layout:** bullets (hi-res).
- **Title:** `Our tests lied` (14)
- **On screen:**

```screen
The new error found, in our code:
i < 256 loops that ran 0 times
new uint[256]: an empty array
This deck: Wait(500) waited 244
```

- **Visual:** each of lines 2-4 with "256", "256" and "500" struck
  through in grey and the real value ("0", "0", "244") after it in light
  red. Line 1 in the secondary colour.
- **Build:** on entry line 1. Presses 1-3: one line each.
- **Say:** "The day C64006 went in, it failed our own build. Test loops that
  were meant to cover every byte never ran, a test array was empty, and
  this very deck waited 244 where the code said 500. Green tests
  had been testing nothing."
- **Sources:** commit `93f2aa3` message: "C64Presentation
  KeyBoard.WaitForKeys: Delay.Wait(500) always waited 244"; "i < 256
  loops that ran zero times (DivConstRoutineTests, ShiftConstTests ...)";
  "RandomTests' new uint[256] (an empty array)". Arithmetic: 256 & 255 =
  0; 500 & 255 = 244.

### Cut — Frames share bytes (was slide 12)

**Cut.** Not in the 16-slide talk.

- **Layout:** diagram (hi-res).
- **Title:** `Frames share bytes` (18)
- **On screen:**

```screen
Deep calls overflow 256 bytes
Fix: frames at fixed addresses
Never-concurrent calls share
Catacombs: 118 of 125 methods
in 39 bytes of frames
```

- **Visual:** left half: a call tree, Main at the top, children Update and
  Draw, Update's child Move, Draw's child Hud (boxes 6 cells wide). Right
  half: an address strip 4 cells wide, 8 high, labelled "StaticFrames",
  with whole-cell coloured blocks showing where each frame lives: Main at
  the top; Update and Draw on the SAME rows (drawn as alternating
  outlines, one colour per cell); Move and Hud again sharing rows below.
  Caption under the tree: "illustration".
- **Build:** on entry line 1 with a red overflow arrow over a full stack
  icon. Press 1: line 2 and the tree. Press 2: line 3 and the address
  strip (frames slide into place). Press 3: lines 4-5 in the accent
  colour.
- **Say:** "A 256-byte locals stack overflows silently on a deep call
  chain. Now every method that can't recurse gets a frame at a fixed
  address, and methods that are never active at the same time share the
  same bytes: Catacombs fits 118 of its 125 methods into 39 bytes."
- **Sources:** silent overflow: Catacombs/AAA-BRIEF.md ("Deep call chains
  overflow the 256-byte locals stack silently"); static frames, "overlaid
  along the call graph", not for recursive, virtual or delegate-reachable
  methods: commit `18bb09d`; instance methods and references: `421df94`.
  118 of 125 and 39 bytes: Catacombs build output at `5216d06` ("Static
  frames: 118 of 125 methods (9 callee-pulls), 39 bytes") and
  Catacombs/TECH.md ("39 bytes of static frames").

### Cut — Hide under the ROM (was slide 16)

**Cut.** Not in the 16-slide talk.

- **Layout:** diagram (hi-res): memory map left, text right.
- **Title:** `Hide under the ROM` (18)
- **On screen (right column, cells 20-38):**

```screen
Bitmap under the
KERNAL ROM
Sprites under I/O
Frees 9.4 KB
Pictures packed:
8,400 -> 2,118 B
```

- **Visual:** a vertical memory bar, 8 cells wide, rows 4-21, $0000 at the
  bottom, $FFFF at the top, address labels left of it (cells 1-6, bar in
  cells 8-15), and "not to scale" in small grey text under it. Six
  segments, each a whole number of cell rows, one colour each:
  `$0000` zero page, 6502 stack (grey, 1 row); `$0800` runtime tables
  (grey, 1 row); `$1000-$CBFF` program + heap (blue, 9 rows); `$CC00`
  screen colours (cyan, 1 row); `$D000` I/O, "64 sprite frames" under it
  (violet, 2 rows); `$E000-$FF3F` bitmap, "under ROM" (yellow, 4 rows).
- **Build:** on entry the bar without the top two segments. Press 1:
  `$E000` bitmap + text lines 1-2. Press 2: `$D000` sprites + line 3.
  Press 3: line 4 (accent). Press 4: lines 5-6.
- **Say:** "Hi-res graphics need 8 KB of bitmap, so it goes into the RAM
  hidden under the KERNAL ROM, and the sprite shapes go under the I/O
  chips. That frees 9.4 KB for code; pictures are stored compressed."
- **Sources:** Catacombs/TECH.md: memory map table; "High layout itself
  ... about 110; frees 9.4 KB"; "the tech demo's dithered 40x21 backdrop
  is 8400 -> 2118 bytes"; CLAUDE.md ("Graphics memory layout"). $0000-$07FF
  zero page and 6502 stack ($0100): C64 Programmer's Reference Guide.

### Cut — 39 bytes to 12 (was slide 18)

**Cut.** Not in the 16-slide talk.

- **Layout:** code (hi-res): a mini bar chart, the code, three lines.
- **Title:** `39 bytes to 12` (14)
- **On screen (code, 7 lines):**

```code
Program_Add         ; 12 bytes
  lda SF_TOP-512    ; b
  sta zp_param1_low
  lda SF_TOP-511    ; a
  clc
  adc zp_param1_low
  rts               ; sum in A
```

- **On screen (text, under the code):**

```screen
Static frame: no prologue
Caller stores args: lda, sta
Result comes back in A
```

- **Visual:** a two-bar mini chart above the code. Column budget: label 7
  ("before ", "after  ") | bar 26 | value 5 (" 39 B", " 12 B") = 38. Scale
  1.5 bytes per cell: before = 26 cells (grey), after = 8 cells (accent).
- **Build:** on entry the before bar. Press 1: the after bar and the code.
  Presses 2-4: one text line each.
- **Say:** "Remember 39 bytes? Same Add, today's compiler. The arguments sit at fixed
  addresses, the caller writes them with plain loads and stores, and the
  result never touches the stack: six instructions."
- **Prepared answer** ("I'd write that in 8 bytes"): "Yes: `lda a / clc /
  adc b / rts` is 8 bytes with absolute addresses. We spend 4 more copying
  b to zero page, and the caller does the two stores either way. 12 is
  close to hand-written; 39 was not."
- **Sources:** snippet S1 compiled with today's defaults at `5216d06`:
  `Program.asm` and the 64tass listing (`Program_Add` at `$17B0-$17BB`:
  `ad 15 18 / 85 32 / ad 16 18 / 18 / 65 32 / 60`, 12 bytes). `SF_TOP-511`
  is `Ldarg_0` (a), `SF_TOP-512` is `Ldarg_1` (b), per the compiler's
  `; OPT` comments. Call sites: `lda score / sta SF_TOP-511 / lda #5 / sta
  SF_TOP-512 / jsr Program_Add / sta score`. 39 bytes: slide 7.
  Mechanisms: `18bb09d` (static frames, result in A/X), `421df94` (direct
  call-site copies), `21e84ec` (top of stack in A). Hand-written size:
  6502 opcode sizes (lda/adc absolute 3 bytes, clc and rts 1 byte each).

### Cut — Hunchback: -24% (was slide 19)

**Cut.** Not in the 16-slide talk.

- **Layout:** chart (hi-res): two horizontal bars and a caption line.
- **Title:** `Hunchback: -24%` (15)
- **On screen:**

```screen
Same game, same C#: -8,690 B
```

- **Visual:** column budget: label 7 ("Oct 17 ", "Oct 31 ") | bar 22 |
  value 9 (" 36,847 B", " 28,157 B") = 38. Scale: 22 cells = 36,847 B, so
  Oct 31 = 17 cells (16.8 rounded). Bars on cell rows 7-8 (Oct 17, grey)
  and 10-11 (Oct 31, accent). Cells 18-22 of the Oct 31 row (the
  difference) outlined with a dashed border, "-8,690 B" centred under
  them on row 12. The caption line on row 15.
- **Build:** on entry the "Oct 17" bar. Press 1: the "Oct 31" bar grows
  from zero. Press 2: the dashed gap, its label and the caption.
- **Say:** "Hunchback's source didn't change in these two weeks; only the
  compiler did. The same game got a quarter smaller, and its code segment
  a third."
- **Sources:** measured (see "Measurements"): Hunchback program bytes
  (sum of the `Data:` segments `Hunchback/measure.bat` prints) at
  `1e1a44e` (2026-10-17, just before `0e32d14`) = 13 + 3,247 + 5,760 +
  27,827 = 36,847; at `5216d06` (2026-10-31) = 13 + 3,479 + 5,760 + 18,905
  = 28,157; -23.6%. The main code segment alone: 27,827 -> 18,905 (-32%,
  speaker only). Hunchback's source is unchanged since then: `git log
  --since=2026-10-10 -- Hunchback/` shows only `0726949` (a .csproj
  build-order line).

### Cut — No single winner (was slide 20)

**Cut.** Not in the 16-slide talk.

- **Layout:** chart (hi-res): horizontal bars, two rows per optimization.
- **Title:** `No single winner` (16)
- **On screen (row labels):**

```screen
Object arrays
Static frames
Exit tails
Top of stack
Static arrays
Skip Y reload
++ on statics
Logic + const
```

- **Visual:** column budget: label 14 | bar 18 | value 6 = 38. Each
  optimization takes two cell rows: Hunchback's bar (blue) on the first,
  Catacombs' bar (orange) on the second; the label sits on the first row.
  Scale: 18 cells = 3,420 B (190 B per cell, rounded to whole cells; a
  value under 95 B gets no bar, only its number). 8 x 2 = 16 rows (rows
  4-19), a legend "Hunchback / Catacombs, bytes saved" on row 3, and the
  footnote `each at its own commit` in grey on row 21.

  | Row | Hunchback | cells | Catacombs | cells | Source |
  |---|---|---|---|---|---|
  | Object arrays | 3,357 | 18 | 0 | 0 | `7235df6` |
  | Static frames | 2,304 | 12 | 1,818 | 10 | measured |
  | Exit tails | 1,983 | 10 | 2,579 | 14 | `0e32d14` |
  | Top of stack | 824 | 4 | 1,168 | 6 | `21e84ec` |
  | Static arrays | 0 | 0 | 616 | 3 | `f140b7c` |
  | Skip Y reload | 311 | 2 | 495 | 3 | `93ab351` |
  | ++ on statics | 28 | 0 | ~340 | 2 | `465b9d1` |
  | Logic + const | 85 | 0 | 326 | 2 | `34a08e9` |

- **Build:** on entry the labels and legend. Press 1: all Hunchback bars
  grow together. Press 2: all Catacombs bars.
- **Say:** "Which optimization pays depends on the program: Hunchback
  builds object arrays, so the array table wins there; Catacombs indexes
  static arrays, so that wins there. The structural changes, frames and
  exit tails, pay everywhere. That's why we measure on two real games."
  (The one-line mechanisms, if asked: exit tails turn each 17-byte
  epilogue into a 3-byte jmp; skip Y reload saves 2 bytes per access; top
  of stack in A drops pha/pla pairs, 400 -> 2 in Hunchback; logic + const
  makes `x & c` 4 bytes instead of 10; object arrays become one table and
  one call.)
- **Sources:** each figure is the commit message of the listed commit
  (`465b9d1`: "Catacombs shrinks by about 340 bytes, Hunchback's main
  segment by 28"; `f140b7c`: "Hunchback unchanged"; `7235df6`: "Catacombs
  and Demo unchanged", Hunchback "net -3357 B"). Static frames: measured at
  `5216d06`, main segment with `C64_STATIC_FRAMES=0` vs default: Hunchback
  21,209 -> 18,905, Catacombs 39,383 -> 37,565. The figures were taken on
  different bases, so they do not add up to the merge totals of `bbdf2f5`
  (Hunchback -6,396 B, Catacombs -3,312 B). Mechanisms: `0e32d14` ("a
  17-byte epilogue ... now a 3-byte jmp"), `93ab351` ("2 bytes and 3
  cycles each"), `21e84ec` ("Boundary pairs: Hunchback 400 -> 2"),
  `34a08e9` ("4 bytes instead of 10"), `7235df6` ("one #newObjArrayInit
  call").

### Cut — Worst frame: -19% (was slide 21)

**Cut.** Not in the 16-slide talk.

- **Layout:** chart (hi-res): bars against a full-frame outline.
- **Title:** `Worst frame: -19%` (17)
- **On screen:**

```screen
Catacombs, raster lines per frame
-49 lines
```

- **Visual:** column budget: label 7 ("before ", "after  ") | bar 26 |
  value 5 (" 257", " 208") = 38. The bar area is an outline 26 cells wide
  = 311 raster lines (one PAL frame as the commit counts it), ticked every
  50 lines. Filled bars, whole cells (12 lines per cell): before = 21
  cells (257 lines, grey), after = 17 cells (208 lines, accent). Cells
  18-21 of the "after" row outlined dashed with "-49 lines" under them.
  The empty part of the outline is labelled "free for the game".
- **Build:** on entry the outline and the "before" bar. Press 1: the
  "after" bar. Press 2: the dashed gap and "-49 lines".
- **Say:** "Smaller code is faster code here. Catacombs' worst frame went
  from 257 to 208 of the frame's 311 raster lines: 49 lines, almost a
  fifth, handed back to the game."
- **Sources:** merge commit `bbdf2f5`: "VICE worst frame 257 -> 208 of 311
  lines". -49 = 257 - 208; -19% = 49 / 257 = 19.1%. The deck uses only
  this VICE worst-frame figure. Speaker extras: `21e84ec` top of stack in
  A "9404 -> 8491 cycles/frame (-9.7%)"; `4aae54e` division by a constant
  "About 40% fewer cycles than Divide16Core".

### Cut — Line to address (was slide 24)

**Cut.** Not in the 16-slide talk.

- **Layout:** diagram (hi-res): a five-step pipeline, top to bottom.
- **Title:** `Line to address` (15)
- **On screen:**

```screen
PDB: C# line -> IL offset
Compiler: a label per line
debugmap.txt: line -> label
64tass .labels: label -> address
VICE monitor: break there
Debug build: bigger, less optimized
```

- **Visual:** five stacked boxes (cells 1-30, two rows each), joined by
  down-arrows; the box colours follow the pipeline slide (violet for IL,
  cyan for the compiler, light green for asm/64tass, yellow for VICE).
  Line 6 in grey below the boxes, as a footnote.
- **Build:** on entry box 1. Presses 1-4: one box each. Press 5: line 6.
- **Say:** "Nothing magic: the compiler reads the PDB's sequence points,
  puts a label on the first instruction of every C# line, and writes a
  map. 64tass turns labels into addresses, and the debugger sets VICE
  breakpoints over its binary monitor. A debug build keeps those labels,
  so it skips the optimizations that would merge lines, and it's bigger."
- **Sources:** `Compiler/ILMethodDebugLabelPass.cs` (comment: "Reads the
  portable PDB ... for each non-hidden sequence point, gives the matching
  ILOperation ... a label"; runs only when `EmitDebugInfo` is set);
  `Compiler/ILDebugMapPass.cs` (writes `debugmap.txt`, format `LINE
  <methodLabel> <label> <sourceFile> <line>` and `LOCAL ...`; "resolved to
  an address afterward by reading the .labels file 64tass produces");
  `Compiler/DebugMap.cs` (`DebugSequencePoint`, `DebugLocal`);
  `TestDebugger/ViceMonitorClient.cs` ("Client for VICE's binary remote
  monitor (x64sc -binarymonitor ...)"); `TestDebugger/ProgramCompiler.cs`
  (a debug copy into `asm/<name>_debug`). Debug builds bigger: static
  frames off in debug builds (`18bb09d`: "debug builds keep dynamic
  frames"), labels block top-of-stack pairing (`21e84ec`: "Labels block
  pairing, so with EmitDebugInfo every step point still has the value on
  the stack"); measured: Catacombs' debug build ends at `$B6FA` against
  `$AEB2` for the normal build (2,120 bytes more).

### Cut — Change it live (was slide 25)

**Cut.** Not in the 16-slide talk.

- **Layout:** bullets (hi-res checklist), shown while the presenter works
  on the PC.
- **Title:** `Change it live` (14)
- **On screen:**

```screen
1 Run: a cube on light blue
2 Edit one line, build, run
3 Breakpoint in Step(), F5
4 velX_ = 0, F9, F5
```

- **Visual:** dark "demo" variant of the theme, a blinking cursor block
  after the last visible line. Each item gets a tick when done.
- **Build:** on entry the title. Presses 1-4: one item each (the presenter
  switches to the PC between presses).
- **Program: Demo** (the rotating cube). Why this one: the demo is about
  the toolchain, not a game. Demo is small (611 lines of C#, so the code
  on screen is readable), it is a documented debugger target with a ready
  launch config ("Debug Demo on VICE"), a one-line edit changes the whole
  screen, and its float fields make a good thing to inspect and edit.
  Catacombs is not a documented debugger target, and its walk to a
  guardian costs stage time.
- **Run:**
  **One VICE window at a time:** close VICE at the end of every step
  before starting the next one, so the audience never sees a stale cube
  and the debugger never attaches to the wrong machine.
  1. `dotnet build Demo\Demo.csproj`, then `Demo\run.bat`: the cube spins
     and drifts on a light-blue background. Close VICE.
  2. In `Demo/Program.cs` change `SetBackgroundColor(Colors.LightBlue)` to
     `SetBackgroundColor(Colors.Black)`; `dotnet build Demo\Demo.csproj`;
     `Demo\run.bat`: the same cube on black. (`run.bat` alone does not
     rebuild the C#: it only compiles the existing `bin\debug\demo.dll`,
     and Demo.csproj has no post-build step.) Close VICE.
  3. In VS Code open `Demo/RotatingCube.cs`, set a breakpoint on line 136
     (`float bcx = cx_;`), F5 with "Debug Demo on VICE": VICE starts and
     stops there. In Variables, `this`'s fields are listed directly at the
     top level next to the locals (`bcx`, `cx_`, `velX_`, `cosAy_`, ...):
     point at them, hover `cx_` in the editor, F10 once.
  4. Double-click `velX_` (4) in Variables and set it to 0. Press F9 on
     line 136 to remove the breakpoint (it is in `Step()`, which runs
     every frame, so F5 alone would stop again at once), then F5: the
     cube stops drifting sideways and only bounces up and down. Stop the
     session (closing it kills VICE).
- **Time budget (3:30):** run 0:35, edit + build + run 0:45, debugger
  start and stop 1:05, edit a value + F9 + F5 0:45, closing VICE between
  steps and spare 0:20. Measured with this
  exact edit at `5216d06`: `dotnet build Demo\Demo.csproj` 2.5 s, the
  compile-to-6502 + 64tass step (`Demo\measure.bat`, the step `run.bat`
  runs before VICE) 0.5 s; the generated code then pushes colour 0
  (black) before `jsr Screen_SetBackgroundColor`.
- **Must-pass rehearsal checks:**
  1. "After the edit and rebuild, the background is black." If not, the
     C# wasn't rebuilt.
  2. "The breakpoint at `RotatingCube.cs:136` is hit on VICE; after
     setting `velX_` to 0, F9 and F5, the program runs on without stopping
     again and the sideways drift stops." If it fails, cut steps 3-4 and
     items 3-4 from the slide; never switch programs on stage.
  3. "Only one VICE window is open at any moment of the demo": close
     VICE after steps 1 and 2, and check that the debug session's VICE
     closes when the session stops.
- **Say:** "Edit, build, run, debug: the loop you already know. Change one
  line of C#, the C64 changes; stop on a C# line, change a field, and the
  cube obeys."
- **Sources:** `Demo/Program.cs` (`SetBackgroundColor(Colors.LightBlue)`);
  `Demo/RotatingCube.cs` (line 136 `float bcx = cx_;`; `velX_ = 4f` line
  104; `centerX_ = centerX_ + velX_;` line 184); `wc -l Demo/*.cs` = 611;
  `Demo/Demo.csproj` (no post-build target); `.vscode/launch.json` ("Debug
  Demo on VICE"); `vscode-extension/README.md` (editing a float in a live
  VICE session; "Set a breakpoint in e.g. `Demo/Program.cs` or
  `Demo/RotatingCube.cs`"; `this`'s fields "flattened in directly, no
  'this.' prefix needed"; "closing the session (kills VICE)"). Step() runs
  every frame: `Demo/Program.cs` (`for (;;) { cube.Step(); }`).

### Cut — Four lessons (was slide 26)

**Cut.** Not in the 16-slide talk.

- **Layout:** bullets (hi-res).
- **Title:** `Four lessons` (12)
- **On screen:**

```screen
Structure beats peepholes
Measure on real programs
Make silent bugs loud
Play the game, too
```

- **Visual:** each line with a small accent bar on the left; nothing else.
  (Kept as its own slide on purpose: the talk still ends on slide 27's
  number, not on these bullets.)
- **Build:** on entry the title. Presses 1-4: one line each.
- **Say (one sourced line each):**
  1. "Static frames saved 2,304 bytes in Hunchback; unrolled shifts saved
     41."
  2. "The object-array table saved 3,357 bytes in one game and nothing in
     the other."
  3. "One new error message found tests that had never tested anything."
  4. "A branch bug that our tests missed was found because Catacombs' health
     bar hung after a killing blow; the tests came after."
- **Sources:** 1: measured static frames (slide 20) vs `4173f55`
  ("Catacombs -81 bytes, Hunchback -41"). 2: `7235df6` (Hunchback net
  -3,357 B; "Catacombs and Demo unchanged"). 3: `93f2aa3` (slide 11). 4:
  `eefca0b` ("Catacombs' encounter health bar hung after the killing
  blow"; "Test.Runtime/GreaterBranchEqualityTests ... (7 failed before the
  fix)").

---

## Measurements

Figures marked "measured" were taken for this storyboard; reproduce them
like this (all paths literal, scratch under `.debug-tmp\`).

- **Hunchback before/after (slide 16).** The source of `1e1a44e` in both.
  Before: as below, 36,847. After: that commit's `Hunchback/` in a worktree
  with `C64Lib/`, `asm/` and `Compiler/` of `3607965`: 13 + 2,292 + 5,760 +
  13,192 = 21,257; it runs in VICE (title screen checked). Part of it is
  dead code: 18 of its 97 methods are no longer compiled in.
- **Hunchback, first two weeks (the cut slide "Hunchback: -24%").** HEAD `5216d06`: build
  `Hunchback\Hunchback.csproj`, run `Hunchback\measure.bat`, add the
  `Data:` lengths: 13 + 3,479 + 5,760 + 18,905 = 28,157. Before: `git
  archive 1e1a44e` into `.debug-tmp\old`, build its `Compiler` and
  `Hunchback`, run its `Hunchback\measure.bat`: 13 + 3,247 + 5,760 +
  27,827 = 36,847. Loaded program end `$A35A` -> `$8080`.
- **Static frames on/off (cut slide "No single winner").** At `5216d06`, `C64_STATIC_FRAMES=0`
  then default: Hunchback main segment 21,209 -> 18,905 (-2,304);
  Catacombs main segment 39,383 -> 37,565 (-1,818).
- **Snippet S1 (the cut slides "43 bytes to 12", "IL is a stack", "Add costs 43 bytes").** A C64Lib program:

  ```
  static uint score, bonus;
  static uint Add(uint a, uint b) => a + b;
  static void Main()
  {
      score = Add(score, 5);
      bonus = Add(bonus, score);
      score = Add(score, bonus);
      C64.Screen.Write(0, 0, score.ToString());
  }
  ```

  Three call sites so that `Add` is not inlined. Compiled with
  `Compiler.exe` (default, then `--no-static-frames`) and assembled with
  64tass `--list`. Default: `Program_Add` = `$17B0-$17BB`, 12 bytes.
  `--no-static-frames`: `$17B0-$17D6`, 39 bytes, plus the shared
  `Method_Exit_4`.
- **Passes, one at a time (the cut slide "43 bytes to 12").** Snippet S1 again, at the
  commit of the passes slide, compiled by a scratch copy of `Compiler/`
  (under `.debug-tmp`, not checked in) whose only change is an environment
  variable `C64_SKIP` naming passes to leave out: `Program.cs` drops them
  from the pass list (also inside `ILCodePass`), and `ILMethodEmitPass`
  skips `TopOfStackInA.Apply` when it names `TopOfStackInA`. Static frames
  by the compiler's own `C64_STATIC_FRAMES`. Assembled with 64tass
  `--list`; `Program_Add`'s bytes are `Program_Main`'s address minus its
  own. All eight combinations (F = static frames, T = top of stack in A,
  U = int operand fusion):

  | F | T | U | bytes |
  |---|---|---|---|
  | off | off | off | 43 |
  | off | on | off | 41 |
  | off | off | on | 39 |
  | off | on | on | 39 (`--no-static-frames` alone: the old slide 7's first figure) |
  | on | off | off | 18 |
  | on | on | off | 14 |
  | on | off | on | 14 |
  | on | on | on | 12 (the default) |

  Slide 9 takes the path 43 -> F 18 -> T 14 -> U 12, the biggest step
  first and each pass on top of the one before; every intermediate is a
  real build. (The other order, U first, gives 43 -> 39 -> 14 -> 12.)
- **Snippet S3 (slides 6-10).** A C# console project referencing
  `C64Lib` (scratch, under `.debug-tmp\Hello`), `Optimize` true:

  ```
  for (int i = 0; i < 10; i++)
      Console.WriteLine("Hello from C#");
  ```

  in `static void Main()`. Compiled with `Compiler.exe <dll> asm\hello
  asm\hello.asm program` at `3607965`, assembled with
  64tass `--list`: `Program_Main` = `$1314-$132B`, 24 bytes (22 before the
  signed comparison was made right over the whole range of an `int`,
  `8c37209`: `eor #$80`). The
  one-macro-per-instruction version: the same with the optimizers and
  TopOfStackInA below switched off: `$1314-$134A`, 55 bytes, i++ at `$1326-$1336` (17). The IL from the built dll. Run in
  VICE (`tools\vice-launch.ps1`, `tools\vice-capture.ps1`): the boot
  text, `LOAD"HELLO",8,1` ... `READY.`, ten `HELLO FROM C#`, `READY.`.
  Passes one at a time (slide 9): a scratch copy of `Compiler/` under
  `.debug-tmp\CompilerSkip2` (not checked in) reads `C64_SKIP`, a list of
  pass class names: `ILCodePass` drops those setup and optimizer passes,
  `ILMethodEmitPass` skips `ConstBranchFusion`, `DirectOperands`,
  `ResolvedObjects` and `TopOfStackInA` when named. `Program_Main`'s bytes = the string
  label after it minus `Program_Main`. Optimizers =
  `ILMethodIncOptimizer, ILMethodSetVariableOptimizer, ConstBranchFusion,
  ILMethodIntOperandFusionOptimizer, ILMethodCompareConstOptimizer,
  ILMethodBranchIfLessOptimizer, ILMethodBranchConstOptimizer,
  ILMethodLoopEntryOptimizer, DirectOperands, ResolvedObjects`:

  | static frames | optimizers | TopOfStackInA | bytes |
  |---|---|---|---|
  | off | off | off | 70 (`ILMethodPromoteLocalsPass` off too; 62 with it) |
  | on | off | off | 55 |
  | off | on | off | 33 |
  | off | on | on | 31 |
  | on | on | off | 26 |
  | on | off | on | 47 |
  | on | on | on | 24 (the default) |

  With static frames on, `ILMethodPromoteLocalsPass` makes no difference
  (i is in a zero-page frame either way); with them off it would give i
  its zero-page byte already in the first step, so it is off there.
- **Snippet S2 (slide 3).** A C64Lib project (`LangVersion` latest):

  ```
  class Star
  {
    public uint X { get; set; }
    public uint Dx { get; init; }
    public void Move() => X += Dx;
  }

  class Program
  {
      static void Main()
      {
          Star[] sky = [new() { Dx = 1 },
                        new() { Dx = 2 }];
          foreach (var s in sky) s.Move();
          C64.Screen.Write(0, 0, sky[1].X.ToString());
          for (;;) { }
      }
  }
  ```

  Built with the compiler at `70da6e5` (presentation-modern), compiled
  (static frames: 6 of 6 methods), assembled (`$1000-$1920`) and run in
  VICE (`tools\vice-launch.ps1 -KeepOthers`, then
  `tools\vice-capture.ps1`): `2` in the top-left corner. (The verified
  file had `class Star {` on one line; the brace on its own line is
  whitespace only.) Variants tried
  the same way: `X { get; private set; }` with `Speed { get; init; }`
  also prints `2`; the primary-constructor version (`class Star(uint
  speed)`, `[new(1), new(2)]`) failed with C64004 at that point; the
  same statements as top-level statements fail to link ("not defined
  symbol 'Program_Main'"). Since constructor support landed, the
  primary-constructor version with `X { get; private set; }` (the one
  slide 3 now shows) compiles and prints `2` in VICE (checked by the
  constructor-support work).
- **C64006 text (slide 4's "Every error has a code and a hint"; was the cut slide 10).** The same compiler on `for (uint i = 0; i <
  700; i++) n++;` prints `error C64006: The constant 700 does not fit in 8
  bits: int and uint are 8-bit values on the C64 (0..255, or -128..127), so
  it would become 188.`
- **Debug build size (cut slide "Line to address").** `Compiler.exe
  Catacombs\bin\Debug\catacombs.dll asm\catacombs_debug
  asm\catacombs_debug.asm program debug`, then 64tass: last segment
  `$1BF6-$B6FA`, against `$1BF6-$AEB2` for the normal build.
- **Live demo rebuild (cut slide "Change it live").** With the background edit in
  `Demo/Program.cs`: `dotnet build Demo\Demo.csproj` 2.5 s,
  `Demo\measure.bat` 0.5 s (compiler already built); the generated code
  then has `#stack_push_int8 0` before `jsr Screen_SetBackgroundColor`.
  The edit was reverted afterwards.

---

## Asset list (for the Art builder)

Budget: 18 KB of compressed images in total. Everything not listed here is
drawn by the engine (diagrams and charts below cost code, not image
memory). Sizes in 8x8 cells; bytes are the real compressed sizes from
`art/ART.md`. Multicolour images are only ever shown above a raster split
or full-screen; everything that shares rows with text is hi-res.

### Images still needed

| ID | What | Cells | Mode | Bytes | Slides | Status |
|---|---|---|---|---|---|---|
| title | Full-screen title: "C# on the Commodore 64", rule, subtitle, breadbox, C# code card | 40x25 | hi-res | 1,718 | 1 | built (extra); embedded under the I/O area |
| A1 | Catacombs room with the skeleton guardian, lit torches, no HUD | 40x21 | multicolour, split at 21 | 3,755 | 8 | built |
| A5 | Commodore 64 breadbox | 18x8 | hi-res | 377 | 2 | built |
| A6 | Six icons: chip "8", stack, object, GC arrows, `"A"`, picture frame | 3 x 3x3 | hi-res, pixels only | 0 | -- | built; none in the deck since slide 9 lost its topic row (`icon_gc`, `icon_string` stay declared for the art review build) |
| -- | C# and Commodore logos | sprites | -- | 0 (reuse) | 16 | existing `sprites.asm` |

Total: **5,850 bytes** of the 18 KB budget.

### No longer needed (can be undeclared)

| ID | What | Bytes saved | Why |
|---|---|---|---|
| A2 | Catacombs title screen | 2,748 | the full-screen Catacombs slide is gone |
| A3 | "Bone Warden" encounter | 2,570 | the Catacombs numbers are folded into slide 8 |
| A6 (3 of 6) | `icon_int8`, `icon_stack`, `icon_bitmap` | 219 | their hard-part slides are cut |

The other built extras stay optional. The pipeline cards would suit slide
5 if the engine's own boxes look plainer (`ArtScene.Pipeline(top)`, 40x14
cells, 1,260 bytes for the six cards, the compiler card, the arrow and the
elbow).

### Engine-drawn diagrams and charts (all hi-res)

If one of these cannot be drawn by the engine, the fallback is a hi-res
image of the same size (line art compresses well: about 0.3-0.8 KB each).

| ID | Slide | Size (cells) | Content |
|---|---|---|---|
| D1 | 5 Roslyn does half | 38x12 | 5 boxes in a snake + 2 small target boxes, labelled arrows, "54 passes" |
| D2 | 7 Add costs 43 bytes | 30x11 | two vertical stacks, the Y pointer, the "pla, sta" arrow |
| C5 | 12 43 bytes to 12 | 36x11 | 4 bars (172, 72, 56, 48 px), names, counts and a code line each |
| D3 | cut: Our tests lied | 36x4 | strike-through on three numbers, replacement values |
| D4 | cut: Frames share bytes | 38x10 | call tree + "StaticFrames" address strip with shared rows |
| D5 | 10 References: 1 byte | 38x12 | object table (4 rows x 6 columns) + heap strip + 2 arrows |
| D6 | 11 GC without a scan | 38x18 | the existing animated GC scene, plus the compaction step |
| D7 | cut: Hide under the ROM | 16x18 | vertical memory map, 6 segments, "not to scale" |
| D8 | 15 PostSharp swaps it | 38x16 | six-step flow, two group boxes, address strip |
| D9 | slide 9, Debug C# on a C64 | 18x18 | VS Code mock: editor with breakpoint dot and stop line, Variables panel (top-level `bcx`, `cx_`, `velX_`, `cosAy_`), `VICE` tag |
| D10 | cut: Line to address | 30x12 | five stacked boxes with down-arrows |
| C1 | cut: 39 bytes to 12 | 38x2 | 2 bars: 26 and 8 cells |
| C2 | cut: Hunchback: -24% | 38x6 | 2 bars: 22 and 17 cells, dashed gap |
| C3 | cut: No single winner | 38x19 | 8 items x 2 bars (cells in the slide's table), legend, footnote |
| C4 | cut: Worst frame: -19% | 38x6 | 26-cell outline (311 lines), bars of 21 and 17 cells |
