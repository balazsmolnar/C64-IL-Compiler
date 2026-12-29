# Beaconfall

A first-person 3D flight game for the Commodore 64, written in C# and compiled
with this repository's compiler.

On Vael, a slow-turning moon, a storm has put out the six beacons that hold up
the weather shield. You are Ilse Marrow. You have a skimmer, a gun, and a radio
with Odd at the other end of it.

## Playing

Joystick in port 2.

| Stick | |
|---|---|
| left / right | bank and turn |
| up / down | nose down / nose up |
| fire | shoot; start from the title |

- **Cores** (green crystals): fly low over one to take it aboard, three at most.
- **Beacons**: pass close by a dark one with a core aboard and it lights.
- **Moths** drink the light of a burning beacon until it goes out and drops its
  core at its foot. Its lamp on the panel blinks red meanwhile. Orange ones come
  for you. Kills in a row are worth more and more, up to five times.
- A burning beacon mends your shield while you are near it.
- **Arches** throw you forward when you fly through them.
- Beyond the edge of the plain is the storm. Do not stay there.
- Odd has lost something. It is white and a long way north-west.

Six burning at once end the night. The next one has more moths, and cores
strewn anywhere. Left alone, the title shows the autopilot playing.

## Building

`dotnet build Beaconfall/Beaconfall.csproj`, then `Beaconfall\measure.bat`
(`prg\beaconfall.prg`) or `Beaconfall\run.bat` (the same, and starts VICE).
`-p:Bot=1` builds a version that the autopilot plays for ever, for soak tests.

The picture and the font come from `art/make_art.py`, the music and effects from
`audio/score.py`; their output is checked in.

## How it is made

| | |
|---|---|
| `View`, `Structures`, `Shapes`, `Clip` | the 3D: turned, projected and clipped lines |
| `Canvas` | the two buffers; only the cells drawn on are cleared, and coloured |
| `Sky` + `sky.asm` | the dusk: eight sprites behind the lines, their colours changed by a raster interrupt, which also plays the music and keeps the time |
| `Flight`, `Gun`, `Moths`, `Blasts`, `Game` | the rules |
| `Panel`, `Radio`, `Cards` | instruments, Odd, title and story |
| `Pilot` | the autopilot |

It draws 6 to 8 pictures a second (in VICE, PAL, music and sky included).
Everything moves by the time that has passed, not by the picture, so the game
runs at the same speed in a busy view as in an empty one.

The program fills the machine: `[assembly: KernalRam]` switches the KERNAL ROM
off and keeps assets, variables and heap in the RAM under it.
