# "C# on the Commodore 64": the story of the talk

About twelve minutes, 21 slides, for .NET developers and retro fans. The deck is
itself a C# program running on a C64, and the talk keeps coming back to that.
Keys: SPACE steps a build, N jumps to the next slide, B goes back one.
Per-slide detail (exact text, builds, sources) is in `DECK.md`.

## The arc

**Hook, then what it is, then how it works, then proof it is real, then a
callback.** The audience first learns that the slides are the demo. They then
learn what C# can and cannot do on this machine, and how the compiler gets
there, in a story that follows one loop from C# down to a C64 screen, from 70
bytes to 24 one compiler pass at a time. Catacombs shows it works at scale. A garbage collector on a 6502 is the
hard part. Tests and a debugger show it is real engineering. The closing slide
answers the opening one.

## Act 1: the hook (slide 1, 0:30)

**C# on the Commodore 64.** The cover is a picture: the title, a breadbox
C64 and a speech bubble of C# that prints the C64's own boot number
(`ulong i = 38911; Console.WriteLine($"{i} bytes free");`). A
caption types itself out like a BASIC `PRINT`: *"This slide is a C# program."*

The first thing said is that this is not PowerPoint. What you are looking at
was compiled from C# to 6502 machine code and is running on a Commodore 64. The
rest of the talk is how.

## Act 2: what it is (slides 2-4, 1:55)

**2. 64 KB at 1 MHz.** The target, one fact per press: 64 KB RAM, a 1 MHz CPU,
8-bit registers, a 256-byte stack, 320x200 in 16 colours. Everything that
follows is fitting C# into that.

**3. It's ordinary C#.** A primary constructor, a property with a private
setter, an expression-bodied method, a collection expression, `foreach`. It is
current C#, not a dialect. C64Lib exposes the screen, sprites, sound and
joystick as C# calls, which the compiler maps to 6502 routines.

**4. What compiles.** WORKS: classes and virtuals, arrays, strings,
interpolation, floats, `Func<T>`, `GC.Collect()`. COMPILE ERROR: generics,
interfaces, structs, `double`, `try`/`throw`, LINQ. The slide
ends on a real one, in the compiler's own words: line, code and hint. It never
produces wrong code.

## Act 3: how it works (slides 5-11, 4:40)

**5. Roslyn does half.** A diagram builds across the slide: C# to IL by
`dotnet build` (Roslyn's half, violet), then 54 compiler passes of ours (cyan)
down to 6502 assembly, 64tass and a `.prg` that runs in VICE or on the real
machine.

**6. It starts as C#.** One loop, followed all the way down:
`for (int i = 0; i < 10; i++) Console.WriteLine("Hello from C#");`. Roslyn
makes 13 IL instructions of it.

**7. One macro per IL.** The IL, then the 64tass macro the compiler writes for
each instruction, `i++`'s four boxed. The naive translation works because the
6502 has a stack too.

**8. 55 bytes of 6502.** The whole loop, one macro per instruction, in 6502:
55 bytes. `i++` is boxed: twelve instructions, 17 bytes, mostly pushing a
value and pulling it straight back.

**9. 24 bytes of 6502.** The same loop as the compiler really writes it, in
the same three columns: 24 bytes, `i++` one boxed `inc`.

**10. 70 bytes to 24.** How 55 became 24: the loop with the compiler's passes
switched on one at a time, all numbers measured:

| Step | Bytes | Saved | What changed |
|---|---|---|---|
| One macro per IL | 70 | | i on the locals stack: `lda localsStack-1,y` |
| + Static frames | 55 | -15 | i gets a zero-page byte: `lda $53` |
| + Fused macros | 26 | -29 | `i++` is one `inc $53`; the comparison without the stack; no `jmp` into the test |
| + Stack top in A | 24 | -2 | the last `pha`/`pla` pair gone |

**11. The C64 boot screen.** The deck switches to the C64's own blue text
screen: `LOAD"HELLO",8,1`, `RUN`, ten lines of HELLO FROM C#. A simulation, line
for line what the real program shows in VICE.

## Act 4: built with this (slides 12-13, 1:05)

**12. Built with this.** Catacombs, a dungeon crawler written in C#: 4,621
lines, 61 rooms, 6,440 bytes still free. The screen is alive: torches
flicker, an adventurer walks across the room, a skeleton guardian paces in the
doorway and a bat flaps by. The room is multicolour, the text below it is
hi-res, and a raster interrupt switches between them, which is one C# call.

**13. Built by Opus 5.5.** The credit: Claude Opus 5.5 built Catacombs from
one prompt, quoted whole, a paragraph per press: AAA quality, sub-agents
for every part, each checked by a harsh critic, and no stopping until they
are wowed.

## Act 5: the hard part (slides 14-15, 0:55)

**14. The hard part.** A section slide: *a garbage collector, on a 6502.*

**15. GC without a scan.** An animation, one phase per press:
1. Roots are counted, because every store of a reference updates a count.
2. Mark: follow references.
3. Sort by address, `1 3 4 5` becoming `3 1 4 5`.
4. Slide down: a dead cycle, `2 -> 6 -> 2`, is dimmed, then the live blocks
   slide left to close the gaps.

It runs only when you call `GC.Collect()`.

## Act 6: small and fast (slides 16-17, 1:05)

**16. Small and fast.** One rule: a program that doesn't use a feature pays
nothing for it. Three numbers: **70 to 24 bytes** for the loop, **-42%** for
Hunchback, a whole game, and **+30%** frames a second for the demo's cube, both
with their C# unchanged.

**17. 1983 vs C#: 1.5x.** A full-resolution band of the Hunchback port (a
guard's pike up as Quasimodo runs past) over one pair of bars: against the
1983 original, hand-written 6502, the port is 26,672 bytes to 17,408, code and
data together. Said, not shown: the data (graphics, tables, text) is the same
size, 9,476 to 9,979; the code is 2.3 times as big, 17,196 to 7,429: a stack
machine, and 16-bit values where the original used bytes.

## Act 7: proof (slides 18-20, 2:15)

**18. Tests run on 6502.** An ordinary NUnit test, `[TestCase(5,
ExpectedResult = 6)]`. Its body is compiled to 6502 with everything else: the 5
goes into emulated memory at `$09E0` and the 6 comes back at `$2C`. It never
runs as .NET.

**19. PostSharp swaps it.** The five-step flow, as a timeline. An aspect woven
in at build time loads the compiled test program into our own 6502 emulator,
writes the method address and arguments, runs it and reads back one result
byte. Over 1,000 test cases, all on 6502.

**20. Debug C# on a C64.** A mock of the VS Code debugger: set a breakpoint on
a C# line, press F5, and the program starts in VICE and stops there. Step,
inspect locals and fields, edit a value, see registers and disassembly.

## Act 8: the close (slide 21, 0:25)

**21. Thank you.** The C# and Commodore logos settle in. Then the callback:
*"Remember slide one, 'this slide is a C# program'? So were the other
twenty."* A C64 boots with 38911 BASIC BYTES FREE (slide 11 showed it); after
all 21 slides this deck still has **1870 BYTES FREE**, counted up on screen. The talk ends on that
number.

## Running order

| # | Slide | Time |
|---|---|---|
| 1 | C# on the Commodore 64 | 0:30 |
| 2 | 64 KB at 1 MHz | 0:30 |
| 3 | It's ordinary C# | 0:45 |
| 4 | What compiles | 0:40 |
| 5 | Roslyn does half | 0:45 |
| 6 | It starts as C# | 0:30 |
| 7 | One macro per IL | 0:45 |
| 8 | 55 bytes of 6502 | 0:35 |
| 9 | 24 bytes of 6502 | 0:30 |
| 10 | 70 bytes to 24 | 0:50 |
| 11 | The C64 boot screen | 0:45 |
| 12 | Built with this (live) | 0:35 |
| 13 | Built by Opus 5.5 | 0:30 |
| 14 | The hard part | 0:10 |
| 15 | GC without a scan | 0:45 |
| 16 | Small and fast | 0:30 |
| 17 | 1983 vs C#: 1.5x | 0:35 |
| 18 | Tests run on 6502 | 0:40 |
| 19 | PostSharp swaps it | 0:50 |
| 20 | Debug C# on a C64 | 0:45 |
| 21 | Thank you | 0:25 |

## Threads that run through the talk

- **The deck is the demo.** Slide 1 says it, slide 11 plays a C64 for real,
  and slide 21 pays it off.
- **One loop, followed all the way.** Slides 6-11 take a ten-line loop from C#
  through IL, macros and 6502, 70 bytes down to 24 one pass at a time, to a
  running C64; slide 16 comes back to the 70 -> 24.
- **Honest limits.** Slide 4 shows what does not compile, and slide 20 admits
  that only the innermost method's locals are shown.
- **Measured, not claimed.** Every number (54 passes, 70 to 24, -42%, over 1,000
  tests, 1.5x the 1983 original, 1870 bytes free) was measured from this repo; `DECK.md` lists where.
- **No live demo.** If time allows, the presenter can run `Demo` in VICE after
  slide 21, during questions.

## Notes for the presenter

- The deck is on the `.d64` disk: slide 12's picture loads while slide 1 is up,
  so keys are briefly ignored on a real 1541.
- One SPACE too many on slide 21 ends the program and blanks the screen.
- Cut slides are kept in `DECK.md` under "Cut slides" if you want one back,
  e.g. "Borrow, not build" (strings and floats).
