# "C# on the Commodore 64": a casual talk script

A sample of how to give the talk: about ten minutes, spoken, relaxed. Say it
your own way; it's here to show the flow and where the jokes and pauses fit.
`[SPACE]` means press SPACE (a build step). `[N]` jumps ahead and `[B]` goes
back if someone asks a question. The facts behind every line are in `DECK.md`.

---

## 1. C# on the Commodore 64 (0:30)

*(The cover is up. Let it sit for a second.)*

Hi everyone. Quick question before I start: how many of you have opened a
PowerPoint today?

*(Beat.)*

Well, this isn't one.

`[SPACE]` *(the caption types itself out: "This slide is a C# program.")*

Yep. This slide is a C# program. I wrote it in C#, compiled it to 6502 machine
code, and it's running on a Commodore 64 right now. The next ten minutes are
about how that's even possible.

## 2. 64 KB at 1 MHz (0:30)

So, the machine. Let me remind you what we're working with.

`[SPACE]` 64 kilobytes of RAM.
`[SPACE]` A one-megahertz CPU.
`[SPACE]` `[SPACE]` Registers that are 8 bits wide, so `A`, `X` and `Y` can
count to 255 and then they're done.
`[SPACE]` A stack of 256 bytes. Not kilobytes. Bytes.
`[SPACE]` And a screen of 320 by 200, in 16 colours.

`[SPACE]` Everything you're about to see is me trying to squeeze C# into that.

## 3. It's ordinary C# (0:45)

Now you'd expect me to say "well, it's C#-*ish*". It isn't. Look.

*(The class is on screen.)* A primary constructor. An auto-property with a
private setter. An expression-bodied method.

`[SPACE]` And down here: a collection expression with `new(1)` target-typed,
and a `foreach`. That's current, normal C#. I didn't have to learn a dialect.

`[SPACE]` Primary constructors, properties, collection expressions. All fine.
`[SPACE]` And to talk to the machine there's a small library, C64Lib: screen,
sprites, sound, joystick, all as plain C# calls. Under the hood those are
stubs, and the compiler swaps them for hand-written 6502 routines.

## 4. What compiles (0:40)

Of course there are limits. Let's be honest about them.

`[SPACE]` On the left, what works: classes with virtual methods, arrays,
strings, string interpolation, floats, `Func<T>`, and you can even call
`GC.Collect()`.

`[SPACE]` On the right, what doesn't: generics, interfaces, structs, double,
try and throw, and no LINQ. Sorry.

`[SPACE]` The important bit: when you hit one of those, you don't get a weird
crash on the C64. You get this: the line, a code and a hint. It never silently
produces wrong code. I care about that a lot.

## 5. Roslyn does half (0:45)

How does it work? Roslyn does half the job for free.

*(The C# box is there.)* `[SPACE]` `dotnet build` turns your C# into IL. That's
the violet half, and it's Microsoft's.

`[SPACE]` From there it's ours. Our compiler only ever sees IL. 54 passes read
it, rewrite it again and again until nothing changes any more, and then write
64tass assembly.

`[SPACE]` 64tass turns that into a `.prg`...
`[SPACE]` ...which runs in VICE, the emulator, or on a real C64. I've done both.

## 6. It starts as C# (0:30)

Let's follow one tiny program all the way down. A loop that prints "Hello from
C#" ten times. That's all of it.

Two lines of C#. `[SPACE]` Roslyn turns them into 13 IL instructions.
`[SPACE]` And how many bytes of 6502? That's my compiler's job. Take a guess.

## 7. One macro per IL (0:45)

This is the IL. It's a stack machine: push zero, store it in i, push i, push
one, add, store it back.

`[SPACE]` And the first translation is the dumbest possible one: one 64tass
macro per IL instruction. It works, because the 6502 has a stack too.

`[SPACE]` Keep an eye on `i++`: these four.

`[SPACE]` So the 6502's own stack is IL's evaluation stack.

## 8. 55 bytes of 6502 (0:35)

And a macro is just 6502. Here's the whole loop, one macro per IL instruction:
fifty-five bytes.

`[SPACE]` And that's `i++`. Twelve instructions, seventeen bytes. Look at it:
push a value, pull it straight back, push, pull.

## 9. 24 bytes of 6502 (0:30)

Now the same loop as the compiler really writes it. Twenty-four bytes.

`[SPACE]` `i++` is one `inc`. `[SPACE]` 17 bytes down to 2. And the comparison
with 10 doesn't touch the stack any more. How do we get from fifty-five to
twenty-four?

*(If asked about `eor #$80`: an `int` is -128 to 127, and flipping the top bit
of both sides makes one `cmp` right for all of them.)*

## 10. 70 bytes to 24 (0:50)

Now let's switch the compiler's passes on one at a time. Every number here is
measured, by turning the passes off.

*(The 70 B bar is on screen.)* One macro per IL instruction, with `i` on a
stack of locals: 70 bytes.

`[SPACE]` Static frames. `i` gets a fixed byte in zero page. 55: that's the
listing from two slides ago.

`[SPACE]` Then the optimizer fuses macros it knows. Push i, push one, add,
store i: that's one `inc`. Comparing with a constant doesn't need the stack.
And `i` starts at zero, so there's no jump to the test on the way in.
26 bytes.

`[SPACE]` And top of stack in A: a value stays in the accumulator, so the last
push-pull pair goes. 24 bytes: the last slide. Pretty close to what I'd write
by hand.

## 11. The C64 boot screen (0:45)

*(The screen turns blue.)* And now let's run it. Every C64 owner knows this
screen.

`[SPACE]` *(LOAD types itself out.)* Load it from the disk...

`[SPACE]` *(RUN, and ten lines.)* ...and run it. Hello from C#, ten times, on
a Commodore 64. *(Beat.)* OK, this one is a slide too. But the real one looks
exactly the same; I checked.

## 12. Built with this (0:35)

So is this just a toy? No. This is Catacombs, a dungeon crawler I built
entirely in C#. 4,621 lines, 61 rooms.

*(Torches flicker, the adventurer walks, the skeleton paces, a bat flaps.)*
All that movement is hardware sprites, each moved from C# code.

`[SPACE]` Here's my favourite detail: the room is multicolour, but the text
below it is high-resolution. A raster interrupt switches between the two
modes partway down the screen, and that's a single C# call.

`[SPACE]` And it still has 6,440 bytes free. So the compiler isn't wasting
them.

## 13. Built by Opus 5.5 (0:30)

And I have to give credit where it's due. I didn't write that game. Claude
did: Opus 5.5, from this prompt.

`[SPACE]` Sub-agents for every part of it, each one checked by a separate,
really harsh critic.

`[SPACE]` And it didn't stop until they were wowed. That's the whole prompt.

## 14. The hard part (0:10)

Right. The hard part.

*(Section slide. Just say it and move on.)* C# takes one thing for granted that
a 6502 definitely doesn't have: a garbage collector.

## 15. GC without a scan (0:45)

So I wrote one. I'll go through it in four steps.

*(Objects on screen.)* `[SPACE]` Step one, roots. Every time a reference is
stored into a local, a parameter or a static, a counter is updated. So I always
know the roots without scanning the stack. Here, 1 and 3.

`[SPACE]` Step two, mark. Follow the references from the roots. Everything
reachable lights up.

`[SPACE]` Step three, sort the live objects by address.

`[SPACE]` And step four, slide them down to close the gaps. See 2 and 6?
They point at each other, but nothing points at them. A dead cycle, and it's
gone. Everything else slides left.

It only runs when you call `GC.Collect()`, so you decide when to pay for it.

## 16. Small and fast (0:30)

Now, about bytes. The rule I stuck to: if your program doesn't use a feature,
it pays nothing for it.

`[SPACE]` And inside that rule, the compiler got a lot tighter. You saw the loop
go from 70 bytes to 24.

`[SPACE]` And Hunchback, a whole other game, got 42% smaller. Same C#:
the source from October, through October's compiler and through today's.

`[SPACE]` Smaller is faster, too. The spinning cube from my demo program runs
30% more frames a second than it did just before Christmas. I didn't touch its C# either.

## 17. 1983 vs C#: 1.5x (0:35)

*(Hunchback is on screen: a guard's pike up as Quasimodo runs past.)*
Hunchback, Ocean's game from 1983, ported to C#. The original is hand-written
6502, 17 kilobytes. The C# port is 27. So, one and a half times.

`[SPACE]` Code and data together: 17 kilobytes against 27. The data, the
graphics, tables and text, is the same size in both. The difference is all
code: well over twice the hand-written assembly. A stack machine pushes
everything, and a `ulong` is 16 bits where the original used a byte. Every
optimization in this compiler chips away at that cyan bar.

And since each of those passes can break your program, we'd better test them.

## 18. Tests run on 6502 (0:40)

Here's a normal NUnit test. Five goes in, six should come out.

`[SPACE]` NUnit finds it, runs it, reports it.
`[SPACE]` The 5 goes into emulated memory at `$09E0`.
`[SPACE]` And the 6 comes back from `$2C`.
`[SPACE]` And here's the twist: the body of that test never runs as .NET. It's
compiled to 6502, just like the rest.

## 19. PostSharp swaps it (0:50)

How does that work? PostSharp. It weaves an aspect into every test method at
build time, so when NUnit calls the test, the call gets intercepted.

`[SPACE]` The aspect loads the compiled test program into my own 6502 emulator,
writes the method's address and arguments into memory, and runs it.

`[SPACE]` Then it reads back one result byte. Zero is a pass. Anything else and
the message pointer becomes your NUnit failure.

`[SPACE]` Over 1,000 test cases. Every green test passed on an emulated 6502.

## 20. Debug C# on a C64 (0:45)

And when something does go wrong, you debug it as C#.

`[SPACE]` You set a breakpoint in VS Code.
`[SPACE]` Press F5, and it builds, starts in VICE, and stops on your line.
`[SPACE]` *(The stop line lights up.)* Step over, into, out. Look at locals and
fields. Even change a value and carry on.
`[SPACE]` `[SPACE]` `[SPACE]` `[SPACE]` Registers, 6502 disassembly, hover
tooltips. One honest limit: you only see locals of the innermost method for
now.

## 21. Thank you (0:25)

*(The logos settle in.)* Remember slide one? "This slide is a C# program."

`[SPACE]` So were the other twenty.

`[SPACE]` A C64 boots up saying "38911 BASIC bytes free". After all 21 slides,
this deck still has...

*(The number counts up.)* ...1870 bytes free.

Thank you!

*(Don't press SPACE again, it ends the program. Leave it up for questions.)*

---

## If it goes off the rails

- **Short on time:** skip slides 4, 14 and 18 with `N`. The story still holds
  together without them.
- **A question about an earlier slide:** `B` goes back, `N` jumps ahead again.
- **"Can I see it live?"** After the last slide you can run `Demo` in VICE.
- **"Why not generics?"** Slide 4: the compiler would rather refuse them with a
  clear error than guess.
