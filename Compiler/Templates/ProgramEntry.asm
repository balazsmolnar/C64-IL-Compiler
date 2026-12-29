.enc "screen"

.include "./helper/zeropage.asm"
.include "./helper/loader.asm"
.include "./helper/stack.asm"
.include "./helper/localsStack.asm"
.include "./helper/heap.asm"
.include "./helper/arithmetic.asm"
.include "./helper/branch.asm"
.include "./helper/optimized.asm"
.include "./helper/memoryLayout.asm"
.include "./helper/banking.asm"
.include "./helper/floatBanking.asm"

.include "./helper/8bit.asm"

; Which library routines the program calls (Flag_X = 1 each), and its sprite
; frames ([assembly: RawSprites]; counts, labels and two data macros). Both
; files only define symbols and macros -- no bytes are emitted here.
.include "./{{FOLDER}}/library_flags.asm"
.include "./{{FOLDER}}/sprites.asm"

; Bitmap graphics memory layout -- "if you don't use it you don't pay for
; it," extended from code size (the Flag_X mechanism) to the memory map.
; A flag not set by library_flags.asm falls back to asm/C64Graphics.asm's
; .weak default of 0. A program that calls no graphics method gets the plain
; layout: none of the blocks below emit a byte or reserve anything.
;
; GRAPHICS_HIGH (graphics without double buffering) -- the VIC looks at bank
; 3 ($C000-$FFFF), where it can see RAM the program could not use anyway:
;   $E000-$FF3F  bitmap: the RAM under the KERNAL ROM. Not part of the .prg.
;                (asm/C64Graphics.asm banks the ROM out while it draws.)
;   $D000-$DFFF  sprite frames 0-63: the RAM under the I/O area, filled once
;                at startup (below) from a copy at the end of the .prg, where
;                the object tables and heap then go -- so the frames cost no
;                program memory.
;                After the frames: [RawImage(UnderIoArea = true)] images,
;                loaded at $0810 (the gap below the program, which the object
;                tables only take over after startup) and moved up along
;                with the frames -- they cost no program memory either.
;   $CC00-$CFFF  video matrix (Graphics_ColorMatrix; the sprite pointers are
;                its last 8 bytes, $CFF8)
;   below $CC00  sprite frames 64 and up, if any, loaded in place
;   $1000-...    everything else, in one piece: runtime, program, assets,
;                then the object tables and the heap up to PROGRAM_LIMIT.
;
; GRAPHICS_DOUBLE_BUFFER (Screen.SetDrawBuffer/SwapBuffers) keeps the older
; low layout: buffer 0 in VIC bank 0 (matrix $0C00, bitmap $2000), buffer 1
; in bank 1 (bitmap $4000, matrix $6000), code from $6400. Sprite frames, at
; most 15, are there twice, once for each bank: at $0840 (the object tables
; then all go after the program) and at $6400, DB_SPRITE_DELTA blocks on.
; Sprite.Frame and Place set the pointer of both.
GRAPHICS_DOUBLE_BUFFER = Flag_Screen_SetDrawBuffer | Flag_Screen_SwapBuffers
GRAPHICS_USED = Flag_Screen_SetScreenMode | Flag_Screen_SetPixel | Flag_Screen_DrawLine | Flag_Screen_DrawRectangle | Flag_Screen_DrawTrapezoid | Flag_Screen_FillQuad | Flag_Screen_FillQuadMixed | Flag_Screen_DrawCircle | Flag_Screen_SetBitmapColors | Flag_Screen_ClearBitmap | Flag_Screen_DrawBitmap | Flag_Screen_DrawImage | Flag_Screen_SetCellColors | Flag_Screen_RemapCellColors | Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors | Flag_Screen_DrawText | Flag_Screen_DrawTiles | Flag_Screen_DrawFontText | Flag_Screen_RemapCellColorsFrom | Flag_Screen_SetSplit | GRAPHICS_DOUBLE_BUFFER
GRAPHICS_HIGH = GRAPHICS_USED & (GRAPHICS_DOUBLE_BUFFER ^ 1)

.if GRAPHICS_HIGH
Graphics_Bitmap = $e000
Graphics_ColorMatrix = $cc00
SPRITE_STORE_A = $d000
SPRITE_STORE_B = Graphics_ColorMatrix - 64 * SPRITE_FRAMES_B
PROGRAM_LIMIT = SPRITE_STORE_B
.else
PROGRAM_LIMIT = $d000
.endif
.if GRAPHICS_DOUBLE_BUFFER
SPRITE_STORE_A = $0840
SPRITE_STORE_B = SPRITE_STORE_A
DB_SPRITE_STORE = $6400
DB_SPRITE_DELTA = (DB_SPRITE_STORE - $4000 - SPRITE_STORE_A) >> 6
.endif

; KERNAL_RAM ([assembly: KernalRam], library_flags.asm): the KERNAL ROM is out
; for good ($01 = $05) and the RAM under it holds the assets (data.asm) from
; $E000 on, then the static fields and the heap.
.if KERNAL_RAM
.cerror !GRAPHICS_DOUBLE_BUFFER, "[KernalRam] is for programs that double-buffer (Screen.SwapBuffers): in the others the bitmap is under the KERNAL ROM."
.cerror KERNAL_RAM_FLOATS, "[KernalRam]: floating point needs the ROMs."
.cerror Flag_Disk_Load, "[KernalRam]: Disk.Load is the KERNAL's."
.cerror Flag_C64_Delay, "[KernalRam]: C64.Delay counts by the KERNAL's clock."
.endif

#start_at $1000

; What goes under the I/O area, as it lies there from $D000: sprite frames
; 0-63, then the [RawImage(UnderIoArea = true)] images. As much of it as fits
; loads into the gap between the BASIC start line and the program
; (IO_LOAD_LOW_BYTES, at most $0810-$0FFF), the rest at the program's end
; (IO_LOAD_HIGH_BYTES, Sprite_InitData below); the startup code moves both
; under the I/O area (below). sprites.asm makes the split.
.if IO_IMAGE_BYTES > 0
.if GRAPHICS_HIGH
IO_IMAGE_STORE = SPRITE_STORE_A + 64 * SPRITE_FRAMES_A
.cerror IO_IMAGE_STORE + IO_IMAGE_BYTES > $e000, "[RawImage(UnderIoArea = true)]: the images (", IO_IMAGE_BYTES, " bytes) and the sprite frames do not fit under the I/O area ($D000-$DFFF)."
.else
.error "[RawImage(UnderIoArea = true)] needs the high graphics layout: bitmap graphics without double buffering (Screen.SetDrawBuffer/SwapBuffers)."
.endif
.endif
.if GRAPHICS_HIGH && (IO_LOAD_LOW_BYTES > 0)
* = $0810
IoLoad_Low
#io_load_low
.cerror * > $1000, "the under-I/O data's low part (", IO_LOAD_LOW_BYTES, " bytes) does not fit in the load area $0810-$0FFF"
* = $1000
.endif

; Banks out BASIC ROM -- safe here since the BASIC stub's SYS line has
; already done its one job of jumping into machine code, and gives
; objectTables.asm real RAM all the way to $d000 (I/O) instead of
; stopping at BASIC ROM ($a000). $d000 is the real floor itself --
; objectTables.asm's own .cerror checks the table block's END against
; this value directly, so no pre-baked headroom subtraction belongs here
; (a stale $c800 = "$d000 minus the 2048-byte block" value used to be
; correct back when the check only looked at the block's START; once it
; moved to checking the END, leaving this at $c800 silently cost every
; program built from this template ~2048 bytes of perfectly safe RAM it
; never needed to give up -- matches what UnitTestEntry.asm already does).
#disable_basic_rom
.if KERNAL_RAM
jsr KernalRam_Load
jmp KernalRam_Start
; As the ROM does it: A, X, Y saved, then through $0314.
KernalRam_Irq
pha
txa
pha
tya
pha
jmp ($0314)
KernalRam_Tick
lda $dc0d
IrqExit
pla
tay
pla
tax
pla
KernalRam_Nmi
rti
KernalRam_Start
.endif
; Static frames in zero page reaching into BASIC's CHRGET routine and text
; pointer ($73-$8a, ILStaticFramePass.ZeroPageWindow): keep them, to put
; back when Main returns (BASIC's SYS continues through them).
CHRGET_IN_USE = StaticFramesZpSize != 0 && StaticFramesZp + StaticFramesZpSize > $73
.if CHRGET_IN_USE
ldx #$8a-$73
-
lda $73,x
sta chrget_saved,x
dex
bpl -
.endif
OBJ_TABLES_MAX_START = PROGRAM_LIMIT
OBJ_TABLES_FALLBACK = PROGRAM_LIMIT
; $0800-$0fff (below the code, which starts at $1000) holds only the BASIC
; stub once the program runs: the object tables and localsStack go there
; (asm/helper/objectTables.asm), leaving all the RAM after the code to the
; heap. The double-buffered layout's colour matrix is at $0c00: there only
; half the tables fit, at $0800-$0bff. Screen.DrawText's font occupies
; $0800-$0bff: then only half the tables fit, at $0c00 (and none in the
; double-buffered layout).
.if !GRAPHICS_DOUBLE_BUFFER
.if Flag_Screen_DrawText | Flag_SpriteCollection_DrawText
OBJ_TABLES_LOW = $0c00
OBJ_TABLES_LOW_ALL = 0
.else
OBJ_TABLES_LOW = $0800
OBJ_TABLES_LOW_ALL = 1
.endif
.elsif !(Flag_Screen_DrawText | Flag_SpriteCollection_DrawText) && (SPRITE_FRAME_COUNT == 0)
OBJ_TABLES_LOW = $0800
OBJ_TABLES_LOW_ALL = 0
.endif

; Object allocation must stay below PROGRAM_LIMIT ($d000, the I/O area, or
; the video matrix / in-place sprite frames in the high graphics layout) --
; see asm/helper/fault.asm's Runtime_CheckHeapRoom.
HEAP_LIMIT = KERNAL_RAM ? $ff00 : PROGRAM_LIMIT

.if GRAPHICS_HIGH
; The drawing routines run with the KERNAL ROM banked out (see #gfx_ram_on in
; asm/C64Graphics.asm); an interrupt arriving then takes its vector from the
; RAM under the ROM, so that RAM gets vectors of its own.
lda #<Graphics_RamNmi
sta $fffa
lda #>Graphics_RamNmi
sta $fffb
lda #<Graphics_RamIrq
sta $fffe
lda #>Graphics_RamIrq
sta $ffff
; Copies `bytes` bytes from src to dst exactly: whole pages, then the rest.
io_copy .macro src, dst, bytes
ldy #0
.if \bytes >= 256
ldx #>\bytes
page
lda \src,y
sta \dst,y
iny
bne page
inc page+2
inc page+5
dex
bne page
.endif
.if (\bytes & $ff) != 0
tail
lda \src + (\bytes & $ff00),y
sta \dst + (\bytes & $ff00),y
iny
cpy #<\bytes
bne tail
.endif
.endm
.if IO_LOAD_LOW_BYTES + IO_LOAD_HIGH_BYTES > 0
; Sprite frames 0-63 and the under-I/O images go to the RAM under the I/O
; area ($D000), which neither LOAD nor ordinary code can reach: copied here,
; once, with everything banked out ($01 = $04: RAM everywhere) and
; interrupts off. The low part from $0810 (which the object tables take
; over), the high part from the end of the loaded program (Sprite_InitData,
; below: memory that #initHeap then turns into the object tables and heap,
; so this must stay ahead of it); both exactly, so neither overwrites the
; other. Runs once even if the program is RUN again: by then the sources
; have been overwritten.
lda Sprite_Init_Done
bne Sprite_Init_Skip
inc Sprite_Init_Done
sei
lda #$04
sta $01
.if IO_LOAD_LOW_BYTES > 0
#io_copy IoLoad_Low, SPRITE_STORE_A, IO_LOAD_LOW_BYTES
.endif
.if IO_LOAD_HIGH_BYTES > 0
#io_copy Sprite_InitData, SPRITE_STORE_A + IO_LOAD_LOW_BYTES, IO_LOAD_HIGH_BYTES
.endif
lda #$06
sta $01
cli
jmp Sprite_Init_Skip
Sprite_Init_Done .byte 0
Sprite_Init_Skip
.endif
.endif

.if Flag_Screen_DrawText | Flag_SpriteCollection_DrawText
; Screen.DrawText's (and Sprites.DrawText's) font: the character ROM copied into RAM.
jsr Graphics_InitFont
.endif

#initHeap heap

#locals_stack_init

; BASIC ROM float errors (overflow, division by zero...) jump through ($0300);
; point it at our fault handler -- see asm/helper/fault.asm. Put back below,
; before returning to BASIC.
lda #<Runtime_FloatError
sta $0300
lda #>Runtime_FloatError
sta $0301

#clear_static_data

; Static constructors -- nothing else ever calls a type's .cctor, so any
; static readonly field with a real initializer needs this to run once
; before Program_Main touches it.
{{STATIC_CTORS}}
{{CALL_MAIN}}

; Main returned: BASIC's own error handling needs its vector back
; ($e38b is the power-on value).
lda #$8b
sta $0300
lda #$e3
sta $0301

; Main returned. Put BASIC ROM back before returning to the SYS line that
; started us: #disable_basic_rom above turned it into RAM, so without this
; the rts below lands in BASIC's (now RAM) SYS handler, executes garbage,
; and the machine ends up in the reset path -- clearing the screen and
; printing READY. With BASIC mapped back in, control returns to BASIC
; normally: READY. is printed on the next line and whatever the program
; left on the screen stays there. ($37 = LORAM/HIRAM/CHAREN all set, the
; power-on value.)
.if CHRGET_IN_USE
ldx #$8a-$73
-
lda chrget_saved,x
sta $73,x
dex
bpl -
.endif
.if KERNAL_RAM
sei
lda #$31                        ; the ROM's own interrupt handler
sta $0314
lda #$ea
sta $0315
.endif
lda #$37
sta $01
.if KERNAL_RAM
cli
.endif
rts

; Real subroutines (not macros), so unlike everything included above they
; DO emit actual code at this exact point in the file -- must come after
; #start_at $1000 (this compiler's own generated code isn't confined below
; $a000, so these need a real, low, stable address here, not wherever the
; default pre-#start_at location counter happens to be -- see
; asm/helper/floatBanking.asm's comment for the full reasoning). Same
; requirement as object.asm's resolveObjPtr just below, which is why this
; sits in the same spot.
.include "./helper/float.asm"
.if KERNAL_RAM
.include "./helper/fault.asm"   ; (fills the gap before division.asm's tables)
.endif
.include "./helper/division.asm"

.include "./system.asm"
.if !KERNAL_RAM
.include "./helper/fault.asm"
.endif
.include "./GC.asm"
.if !KERNAL_RAM
.include "./helper/object.asm"
.include "./helper/frame.asm"
.else
; There is room before the bitmap, and such a program can use it.
.include "./helper/tostring.asm"
.include "./C64Music.asm"
.cerror * > $2000, "[KernalRam]: the runtime runs into the first bitmap."
.endif
.if GRAPHICS_DOUBLE_BUFFER
; The low, double-buffered layout (see the top of this file). Real
; (non-.virtual) bytes: these areas sit in the MIDDLE of the address space
; with compiled code resuming after them.
.cerror SPRITE_FRAME_COUNT > 15, "[RawSprites]: a program with double buffering (Screen.SetDrawBuffer/SwapBuffers) has room for 15 sprite frames, not ", SPRITE_FRAME_COUNT, "."
.cerror SPRITE_FRAME_COUNT > 0 && (Flag_Screen_DrawText | Flag_SpriteCollection_DrawText), "[RawSprites] with double buffering is where Screen.DrawText keeps its font: use DrawFontText."
; Color matrix: 1000 bytes, 1K-aligned within VIC bank 0. $0c00 sits in the
; otherwise-dead gap between the BASIC boot stub and "* = $1000".
graphics_resume_point = *
.if SPRITE_FRAME_COUNT > 0
* = SPRITE_STORE_A
#sprite_store_data_a
.endif
* = $0c00
Graphics_ColorMatrix
.fill 1000
* = graphics_resume_point

; Bitmap: 8000 bytes, 8K-aligned within VIC bank 0 -- $2000 is the only such
; address that is both non-zero and outside the VIC-II's character-ROM shadow
; at $1000-$1fff (asm/helper/memoryLayout.asm).
* = $2000
Graphics_Bitmap
.fill 8000
.if KERNAL_RAM
; The 192 bytes left before the next bitmap, and those after that, are the
; runtime's too.
.include "./helper/object.asm"
.cerror * > $4000, "[KernalRam]: object.asm runs into the second bitmap."
.endif
; Second buffer, in VIC bank 1 ($4000-$7fff; CIA2 $dd00 bits 0-1 switch to it
; -- see Screen_SwapBuffers in asm/C64Graphics.asm): the bitmap at bank offset
; $0000, its color matrix at offset $2000, compiled code resuming at $6400.
* = $4000
Graphics_Bitmap2
.if KERNAL_RAM
KernalRam_Data
.logical $e000
.include "./{{FOLDER}}/data.asm"
KernalRam_DataEnd
.here
.cerror * > $5f40, "[KernalRam]: the embedded assets are over 8000 bytes, more than their loading place, the second bitmap."
.fill $5f40 - *
KernalRam_Load
sei
lda KernalRam_Moved             ; not when RUN again: the source is the second
bne kernal_ram_moved            ; buffer, and the copy is still there
inc KernalRam_Moved
ldx #>(KernalRam_DataEnd - $e000 + 255)
beq kernal_ram_moved
ldy #0
kernal_ram_load
lda KernalRam_Data,y
kernal_ram_store
sta $e000,y
iny
bne kernal_ram_load
inc kernal_ram_load + 2
inc kernal_ram_store + 2
dex
bne kernal_ram_load
kernal_ram_moved
lda #<KernalRam_Irq
sta $fffe
lda #>KernalRam_Irq
sta $ffff
lda #<KernalRam_Nmi
sta $fffa
lda #>KernalRam_Nmi
sta $fffb
lda #<KernalRam_Tick
sta $0314
lda #>KernalRam_Tick
sta $0315
lda #$05
sta $01
cli
rts
KernalRam_Moved .byte 0
.include "./helper/frame.asm"
.cerror * > $6000, "[KernalRam]: the loader runs into the second colour matrix."
.else
.fill 8000
.endif
* = $6000
Graphics_ColorMatrix2
.fill 1000
* = $6400
.if SPRITE_FRAME_COUNT > 0
#sprite_store_data_a
.endif
.endif

.include "./C64.asm"
.if !KERNAL_RAM
.include "./helper/tostring.asm"
.endif
.include "./helper/stringops.asm"

.if (GRAPHICS_USED == 0) && (SPRITE_FRAME_COUNT > 0)
; [RawSprites] frames of a program without bitmap graphics: stored in line,
; on a 64-byte boundary the VIC can see in its default bank 0 (below $4000
; and outside the character ROM shadow at $1000-$1fff).
#align_vic_safe 64
SPRITE_STORE_A
#sprite_store_data_a
SPRITE_STORE_B
#sprite_store_data_b
.cerror * > $4000, "[RawSprites] frames end above $4000, outside VIC bank 0 where a text-mode program's sprites must be."
.endif

.include "./{{FOLDER}}/generated.asm"

.if GRAPHICS_HIGH
; The under-I/O data that did not fit below the program (IO_LOAD_HIGH_BYTES)
; as loaded; the startup code above moves it under the I/O area. The
; location counter is then put back, so the object tables and heap
; (objectTables.asm, .virtual) start right where this data was.
Sprite_InitData
#io_load_high
Sprite_InitData_End
.cerror Sprite_InitData_End > PROGRAM_LIMIT, "Compiled program is too large: the sprite frame / image data at its end runs past the video matrix / in-place sprite frames."
.if SPRITE_FRAMES_B > 0
* = SPRITE_STORE_B
#sprite_store_data_b
.endif
* = Sprite_InitData
.endif

.include "./helper/objectTables.asm"
