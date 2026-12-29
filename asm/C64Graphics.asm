; Hi-res bitmap graphics -- see Compiler/Templates/ProgramEntry.asm's
; GRAPHICS_USED-gated reservation block for where Graphics_Bitmap ($2000,
; 8000 bytes) and Graphics_ColorMatrix ($0c00, 1000 bytes) come from. Every
; routine here follows the same .weak Flag_X = 0 .endweak / .if Flag_X
; ... .endif shape as Screen_SetChar (above, in C64.asm) -- "if you don't
; use it you don't pay for it," down to the memory layout itself.
;
; Every flag's .weak fallback is declared together, up front, even though
; not every routine below has a body yet -- ProgramEntry.asm/
; UnitTestEntry.asm's GRAPHICS_USED OR's them together, and needs every
; name to resolve to SOMETHING (its .weak 0 default, absent a real caller)
; the moment that line assembles, regardless of which routines exist yet.
.weak
Flag_Screen_SetPixel = 0
; Screen.SetScreenMode(ScreenMode) replaces the old EnableBitmapMode/
; DisableBitmapMode pair with one call taking Character/Bitmap/MultiColor --
; see Screen_SetScreenMode below.
Flag_Screen_SetScreenMode = 0
Flag_Screen_DrawLine = 0
Flag_Screen_DrawRectangle = 0
Flag_Screen_DrawTrapezoid = 0
Flag_Screen_FillQuad = 0
Flag_Screen_FillQuadMixed = 0
Flag_Screen_DrawCircle = 0
Flag_Screen_SetDrawBuffer = 0
Flag_Screen_SwapBuffers = 0
Flag_Screen_DoubleBuffered = 0
Flag_Screen_SetBitmapColors = 0
Flag_Screen_WaitForVBlank = 0
Flag_Screen_ClearBitmap = 0
Flag_Screen_ClearCells = 0
Flag_Screen_PaintCells = 0
Flag_Screen_SetPixelByte = 0
Flag_Screen_DrawBitmap = 0
Flag_Screen_DrawImage = 0
Flag_Screen_SetCellColors = 0
Flag_Screen_RemapCellColors = 0
Flag_Screen_RemapCellRects = 0
Flag_Screen_MirrorCells = 0
Flag_Screen_MirrorCellColors = 0
Flag_Screen_SetScrollX = 0
Flag_Screen_DrawText = 0
Flag_SpriteCollection_DrawText = 0
Flag_Screen_DrawTiles = 0
Flag_Screen_DrawFontText = 0
Flag_Screen_FontTextWidth = 0
Flag_Screen_RemapCellColorsFrom = 0
Flag_Screen_SetSplit = 0
Flag_Screen_ClearSplit = 0
; 1 when the program uses double buffering (Screen.SetDrawBuffer/SwapBuffers):
; the entry file then also reserves Graphics_Bitmap2/Graphics_ColorMatrix2 in
; VIC bank 1 (see ProgramEntry.asm). Defined there as a strong symbol;
; harnesses that include this file directly get this default.
GRAPHICS_DOUBLE_BUFFER = 0
KERNAL_RAM = 0
; 1 in the "high" memory layout (ProgramEntry.asm picks it for every program
; that uses bitmap graphics without double buffering): the bitmap is the RAM
; underneath the KERNAL ROM ($E000) and the VIC looks at bank 3. Harnesses and
; the unit test entry keep the old low layout, hence this default.
GRAPHICS_HIGH = 0
; Screen.DrawImage's decoders. IMAGE_ZX0 = 1 links Image_Zx_Decode: the
; compiler sets it (sprites.asm) when an embedded [RawImage] has a ZX0 plane
; (Compiler/ImageZx0.cs). IO_IMAGE_BYTES: how many bytes of [RawImage(
; UnderIoArea = true)] data live under the I/O area (ProgramEntry.asm puts
; them there); when not 0, DrawImage reads a stream at $D000-$DFFF with the
; I/O area banked out.
IMAGE_ZX0 = 0
IO_IMAGE_BYTES = 0
.endweak

; FillQuad's machinery, for either call.
GRAPHICS_QUAD = Flag_Screen_FillQuad | Flag_Screen_FillQuadMixed

; ===========================================================================
; The high layout: reading the bitmap
; ===========================================================================
; In the high layout the bitmap occupies $E000-$FF3F, the RAM "under" the
; KERNAL ROM. Writes always land in that RAM, but a read returns ROM unless
; the KERNAL is banked out -- and every pixel routine reads (it changes some
; bits of a byte and keeps the rest). So each Screen_* entry point that
; touches bitmap bytes wraps its body in #gfx_ram_on / #gfx_ram_off: $01 = $05
; (KERNAL and BASIC out, I/O still in) while it draws, back to this runtime's
; normal $06 (KERNAL in, BASIC out -- see #disable_basic_rom) afterwards.
; Interrupts stay enabled throughout: while the KERNAL is out, the CPU takes
; its IRQ/NMI vectors from RAM at $FFFA-$FFFF, which the entry file points at
; Graphics_RamIrq / Graphics_RamNmi below. Both macros destroy A and expand
; to nothing in the low layout.
gfx_ram_on .macro
.if GRAPHICS_HIGH
    lda #$05
    sta $01
.endif
.endm

gfx_ram_off .macro
.if GRAPHICS_HIGH
    lda #$06
    sta $01
.endif
.endm

.if GRAPHICS_HIGH
; IRQ taken while the KERNAL ROM was banked out. Banks it back in and enters
; the ROM's own handler (through its vector, now readable) with a made-up
; interrupt frame on the stack, so the whole normal chain runs -- ($0314),
; C64.Interrupt subscribers, the KERNAL's keyboard scan and jiffy clock --
; and its final RTI comes back here, where the interrupted code's banking is
; restored. The status byte pushed for that frame has the B flag clear (the
; ROM handler takes it for an IRQ, not a BRK) and I set (interrupts stay
; masked until the real RTI below). A BRK executed while the KERNAL is out
; would therefore be treated as an IRQ; nothing in the drawing code has one.
Graphics_RamIrq:
    pha
    lda $01
    pha
    lda #$06
    sta $01
    lda #>Graphics_RamIrq_Back
    pha
    lda #<Graphics_RamIrq_Back
    pha
    lda #$24
    pha
    jmp ($fffe)
Graphics_RamIrq_Back:
    pla
    sta $01
    pla
; RESTORE key (NMI) while the KERNAL is out: ignored.
Graphics_RamNmi:
    rti
.endif

; Distance from Graphics_Bitmap to Graphics_Bitmap2, in 256-byte pages: the
; amount Graphics_ComputePixelAddress adds to the high byte of every pixel
; address while buffer 1 is the draw target.
.if GRAPHICS_DOUBLE_BUFFER
GRAPHICS_BUFFER_DELTA = (>Graphics_Bitmap2) - (>Graphics_Bitmap)
.endif

; ===========================================================================
; Screen.WaitForVBlank -- see Raster_WaitVBlank. (Also the wait inside
; Screen.SwapBuffers, hence the shared core.)
; ===========================================================================
; Blocks until the raster beam reaches line $FB (251): the first line of the
; bottom border, below the last line the 25-row display fetches, so anything
; done right after this returns (flipping VIC banks/pointers, moving sprites)
; can't tear the visible frame. A call made while the beam is already on
; line $FB first waits for it to leave, so back-to-back calls are one frame
; apart instead of the second returning at once. The beam is polled every 9
; cycles against a 63-cycle line, so it can't be stepped over. Line numbers
; past 255 have a low byte of 0-55 (PAL 311 lines), never $FB, so $D011's
; raster bit 8 doesn't need checking. Destroys A.
.if Flag_Screen_WaitForVBlank | Flag_Screen_SwapBuffers
Raster_WaitVBlank:
-   lda $d012
    cmp #$fb
    beq -
-   lda $d012
    cmp #$fb
    bne -
    rts
.endif

.if Flag_Screen_WaitForVBlank
Screen_WaitForVBlank:
    #stack_save_return_adress zp_tmp1_low
    jsr Raster_WaitVBlank
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Set by Screen_SetScreenMode (0 = Character or Bitmap, nonzero =
; MultiColor) -- read by Graphics_ComputePixelAddress/Graphics_SetPixel_Core
; (once per pixel op, not per pixel) and Graphics_DrawLine_Core (once per
; line) to pick which pixel format to plot. Declared here, gated broadly
; (writer OR every reader), so it exists whenever any of them are compiled,
; matching graphics_saved_d018's own pattern below.
.if Flag_Screen_SetScreenMode | Flag_Screen_SetPixel | Flag_Screen_DrawLine | Flag_Screen_DrawRectangle | Flag_Screen_DrawTrapezoid | GRAPHICS_QUAD | Flag_Screen_DrawCircle | Flag_Screen_DrawBitmap | Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors
graphics_multicolor_active .byte 0
.endif

; ===========================================================================
; Shared pixel addressing -- Graphics_ComputePixelPointer/bitmap_cellrow_*/
; mc_fill_pattern are needed by every shape routine AND by DrawBitmap
; (which only ever needs the START byte of a cell-aligned rectangle, never
; per-pixel masking) -- gated separately from the per-pixel hi-res/
; multicolor column tables and SetPixel itself below, which DrawBitmap
; never needs, so a program using ONLY DrawBitmap doesn't pay for
; SetPixel's own code.
; ===========================================================================
.if Flag_Screen_SetPixel | Flag_Screen_DrawLine | Flag_Screen_DrawRectangle | Flag_Screen_DrawTrapezoid | GRAPHICS_QUAD | Flag_Screen_DrawCircle | Flag_Screen_DrawBitmap | Flag_Screen_ClearCells | Flag_Screen_SetPixelByte

; Bitmap memory is organized in 8x8 cells (8 consecutive scanline bytes per
; cell, cells in the same row-major 40x25 order as the text screen/
; Graphics_ColorMatrix) -- NOT linear y*320+x rows, which is what TEXT
; screen memory uses. This layout is IDENTICAL for hi-res and multicolor
; bitmap mode -- multicolor only changes how each byte's 8 bits are read
; (four 2-bit pairs instead of eight single bits), not where a byte lives.
; byte offset = (y/8)*320 + (x&~7) + (y&7). Table indexed by CELL ROW (y/8,
; 0-24), not by y itself.
bitmap_cellrow_low
.for i = 0, i < 25, i = i + 1
    .byte <(Graphics_Bitmap + i * 320)
.next
bitmap_cellrow_high
.for i = 0, i < 25, i = i + 1
    .byte >(Graphics_Bitmap + i * 320)
.next

; Multicolor: repeated 2-bit color pattern for a FULLY covered byte (all 4
; pixel-pairs the same color) -- index by colorSource (0-3). Used by
; Graphics_SetPixel_Core_MC/Graphics_SpanSetup below, and by
; Bitmap_ComputePattern.
mc_fill_pattern .byte $00,$55,$AA,$FF

; In: zp_gfx_x_low/high (0-319), zp_gfx_y (0-199).
; Out: zp_gfx_ptr_low/high (byte address). Destroys A, X. Shared by both
; bitmap formats -- see the comment on bitmap_cellrow_low/high above.
; The bitmap and every 8x8 cell are 8-byte aligned, so (x&~7) + the cell
; row's offset has its low three bits clear and y&7 can simply be OR'ed in
; (no carry) -- which also means the pointer's low three bits are always y&7
; (DrawLine and the fill routines step the pointer relying on that).
.cerror (Graphics_Bitmap & 7) != 0, "Graphics_Bitmap must be 8-byte aligned"
Graphics_ComputePixelPointer:
    lda zp_gfx_y
    lsr
    lsr
    lsr                          ; A = cell_row = y/8 (0-24)
    tax
    lda zp_gfx_x_low
    and #$F8                     ; low byte of (x & ~7)
    clc
    adc bitmap_cellrow_low,x
    sta zp_gfx_ptr_low
    lda bitmap_cellrow_high,x
    adc zp_gfx_x_high            ; high byte of (x & ~7) (x's 256s bit, 0 or 1) + carry
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta      ; 0 = Graphics_Bitmap, else Graphics_Bitmap2
.endif
    sta zp_gfx_ptr_high
    lda zp_gfx_y
    and #$07                     ; y&7 -- scanline within the cell
    ora zp_gfx_ptr_low
    sta zp_gfx_ptr_low
    rts
.endif

; ===========================================================================
; Per-pixel addressing/plotting -- SetPixel and the hi-res/multicolor
; column tables it needs. Separate from the block above (which
; DrawBitmap also needs) so DrawBitmap-only programs don't pull
; this in -- whole-byte blits never mask a single pixel's column.
; ===========================================================================
.if Flag_Screen_SetPixel | Flag_Screen_DrawLine | Flag_Screen_DrawRectangle | Flag_Screen_DrawTrapezoid | Flag_Screen_DrawCircle

; Hi-res: MSB-first, one bit per pixel (bit 7 of a bitmap byte is the
; leftmost pixel of its column).
bitmap_bit_table .byte $80,$40,$20,$10,$08,$04,$02,$01

; Multicolor: two bits per pixel (pairs 76/54/32/10, MSB-first), so x and
; x+1 always share a pair. Both tables are indexed by the column within the
; byte (x&7): mc_col_clear ANDs a byte down to every bit EXCEPT that column's
; pair, mc_col_set is the pair's own two bits (a color's repeated pattern from
; mc_fill_pattern ANDed with it is that color's value for the pair) --
; table-driven, so no runtime shift is needed.
mc_col_clear .byte $3F,$3F,$CF,$CF,$F3,$F3,$FC,$FC
mc_col_set   .byte $C0,$C0,$30,$30,$0C,$0C,$03,$03

; Hi-res only (multicolor works per column, see Graphics_SetPixel_Core and
; Graphics_DrawLine_MC_Setup). In: zp_gfx_x_low/high, zp_gfx_y.
; Out: zp_gfx_ptr_low/high (byte address), zp_gfx_mask (the pixel's bit).
; Destroys A, X.
Graphics_ComputePixelAddress:
    jsr Graphics_ComputePixelPointer
    lda zp_gfx_x_low
    and #$07
    tax
    lda bitmap_bit_table,x
    sta zp_gfx_mask
    rts

; In: zp_gfx_x_low/high, zp_gfx_y, zp_gfx_on (nonzero=set/0=clear),
; zp_gfx_color (multicolor mode only -- BitmapColorSource, 0-3).
; Destroys A, X, Y. Graphics_ComputePixelPointer is written out in line (one
; call and one return less per pixel -- this is the per-point cost of circle
; outlines and of dx>255 lines).
Graphics_SetPixel_Core:
    lda zp_gfx_y
    lsr
    lsr
    lsr
    tax
    lda zp_gfx_x_low
    and #$F8
    clc
    adc bitmap_cellrow_low,x
    sta zp_gfx_ptr_low
    lda bitmap_cellrow_high,x
    adc zp_gfx_x_high
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta zp_gfx_ptr_high
    lda zp_gfx_y
    and #$07
    ora zp_gfx_ptr_low
    sta zp_gfx_ptr_low
    lda zp_gfx_x_low
    and #$07
    tax                          ; X = column within the byte
    ldy #0
    lda graphics_multicolor_active
    bne Graphics_SetPixel_Core_MC
    lda zp_gfx_on
    beq Graphics_SetPixel_Core_Clear
    lda bitmap_bit_table,x
    ora (zp_gfx_ptr_low),y
    sta (zp_gfx_ptr_low),y
    rts
Graphics_SetPixel_Core_Clear:
    lda bitmap_bit_table,x
    eor #$FF
    and (zp_gfx_ptr_low),y
    sta (zp_gfx_ptr_low),y
    rts
Graphics_SetPixel_Core_MC:
    lda (zp_gfx_ptr_low),y
    and mc_col_clear,x            ; clear this pixel's pair (to Background)
    ldy zp_gfx_on
    beq Graphics_SetPixel_Core_MC_Store   ; clearing: leave it at Background (Y is 0)
    sta zp_gfx_mask
    ldy zp_gfx_color
    lda mc_fill_pattern,y
    and mc_col_set,x              ; the color's bits for this pair
    ora zp_gfx_mask
    ldy #0
Graphics_SetPixel_Core_MC_Store:
    sta (zp_gfx_ptr_low),y
    rts
.endif

; ===========================================================================
; Screen.SetPixel
; ===========================================================================
.if Flag_Screen_SetPixel

Screen_SetPixel:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
    #stack_pull_int16 zp_gfx_y
    #stack_pull_int16 zp_gfx_x_low
    #gfx_ram_on
    jsr Graphics_SetPixel_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Screen.SetScreenMode
; ===========================================================================
.if Flag_Screen_SetScreenMode
; $d018 already has other live bits (Screen_SetCharSet's charset-select
; field) -- switching to/from bitmap mode needs a full save/restore of the
; byte, not a read-modify-write, since bitmap mode's video-matrix field
; points somewhere completely different ($0c00) than text mode's normal
; screen pointer.
graphics_saved_d018 .byte 0
; $d016 has other live bits too (screen-width/scroll-X, and
; Screen_SetMultiColor's own MCM use) -- MultiColor mode needs to restore
; exactly what was there before on the way back to Character mode, not
; just clear MCM unconditionally (which would also wipe those other bits
; for a caller who set them before ever touching bitmap mode).
graphics_saved_d016 .byte 0
.endif

.if Flag_Screen_SetScreenMode | Flag_Screen_ClearBitmap

; Zeroes a bitmap's 8000 bytes at RUNTIME -- confirmed empirically (via
; vice-verify) that the assembled .prg does NOT guarantee these addresses
; start zeroed: 64tass's listing reports a .fill'd-then-jumped-past region
; the same way as a genuinely untouched one ("Gap"), and real C64 RAM has
; non-zero content before this program's own code runs, which showed up as
; visible speckled noise in an unplotted part of the bitmap. Same reasoning
; #initHeap already applies to the object/GC tables (asm/helper/heap.asm) --
; don't trust the loaded file's content for a scratch region, clear it
; explicitly on first use.
;
; Built for speed, since Screen.ClearBitmap runs once per frame in a
; double-buffered program: 8000 = 32 chunks of 250 bytes, cleared 8 chunks at
; a time by one loop of eight `sta abs,y` (5 cycles a byte, against 11 for a
; `sta (zp),y` sweep). Y counts 250..1 and each store's operand is the chunk's
; address minus 1, so all eight chunks are covered by the same Y; the eight
; operands are patched (self-modifying code -- program code is RAM, as in
; Graphics_DrawLine_Patch) for each of the 4 groups.
; In: A = high byte of the bitmap's base address (low byte is 0: $20 or $40).
; Destroys A, X, Y, zp_gfx_ptr_*, zp_gfx_dx_low.
Graphics_ClearBitmap:
    sta zp_gfx_ptr_high
    dec zp_gfx_ptr_high           ; ptr = base - 1 = $xxFF, one page down
    lda #$FF
    sta zp_gfx_ptr_low
    lda #4
    sta zp_gfx_dx_low             ; groups left
Graphics_ClearBitmap_Group:
    ldx #0
Graphics_ClearBitmap_Patch:
    lda zp_gfx_ptr_low
    sta Graphics_ClearBitmap_Store+1,x
    clc
    adc #250
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    sta Graphics_ClearBitmap_Store+2,x
    adc #0
    sta zp_gfx_ptr_high
    inx
    inx
    inx
    cpx #24
    bne Graphics_ClearBitmap_Patch
    ldy #250
    lda #0
Graphics_ClearBitmap_Store:
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    sta Graphics_Bitmap,y
    dey
    bne Graphics_ClearBitmap_Store
    dec zp_gfx_dx_low
    bne Graphics_ClearBitmap_Group
    rts
.endif

; Screen.ClearBitmap: clears the bitmap of the current draw target (buffer 0,
; or buffer 1 after Screen.SetDrawBuffer(1)/the last SwapBuffers). The color
; matrix is left alone.
.if Flag_Screen_ClearBitmap
Screen_ClearBitmap:
    #stack_save_return_adress zp_tmp1_low
    lda #>Graphics_Bitmap
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta       ; 0 = buffer 0, else buffer 1's page offset
.endif
    jsr Graphics_ClearBitmap
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Screen.ClearCells(column, row, width, height): clears a rectangle of 8x8
; cells of the current draw target. Like Graphics_ClearBitmap, stores to
; patched absolute addresses: one per cell row, the last `height` of 25, all
; covered by the same Y (so 5 cycles a byte, and a few more a pass). A
; rectangle wider than 31 cells (Y counts its bytes) goes in two parts.
.if Flag_Screen_ClearCells
clearcells_offset = zp_gfx_x_low        ; column * 8 - 1 (Y counts down to 1)
clearcells_width  = zp_gfx_endx_low     ; cells left to do
clearcells_height = zp_gfx_dy
clearcells_row    = zp_gfx_y

Screen_ClearCells:
    sta clearcells_height           ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int clearcells_width
    #stack_pull_int clearcells_row
    #stack_pull_int_a               ; the column
    ldx #0
    stx clearcells_offset+1
    asl
    asl
    asl
    rol clearcells_offset+1
    sec
    sbc #1
    sta clearcells_offset
    bcs +
    dec clearcells_offset+1
+   lda clearcells_height
    beq Graphics_ClearCells_Done
    asl
    adc clearcells_height           ; (the asl left the carry clear)
    eor #$FF
    sec
    adc #75                         ; the first store used: 3 * (25 - height)
    sta clearcells_height
    clc
    adc #<Graphics_ClearCells_Store
    sta Graphics_ClearCells_Enter+1
    lda #>Graphics_ClearCells_Store
    adc #0
    sta Graphics_ClearCells_Enter+2

Graphics_ClearCells_Part:
    lda clearcells_width
    beq Graphics_ClearCells_Done
    ldx clearcells_height
    ldy clearcells_row
Graphics_ClearCells_Patch:
    clc
    lda bitmap_cellrow_low,y
    adc clearcells_offset
    sta Graphics_ClearCells_Store+1,x
    lda bitmap_cellrow_high,y
    adc clearcells_offset+1
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta Graphics_ClearCells_Store+2,x
    iny
    inx
    inx
    inx
    cpx #75
    bne Graphics_ClearCells_Patch

    lda clearcells_width            ; at most 31 cells now, the rest later
    cmp #32
    bcc +
    lda #31
+   sta zp_gfx_mask
    asl
    asl
    asl
    tay
    lda #0
Graphics_ClearCells_Enter:
    jmp Graphics_ClearCells_Store   ; patched: the first store used
Graphics_ClearCells_Store:
    .rept 25
    sta Graphics_Bitmap,y
    .next
    dey
    bne Graphics_ClearCells_Enter

    lda clearcells_width
    sec
    sbc zp_gfx_mask
    sta clearcells_width
    clc
    lda clearcells_offset
    adc #248
    sta clearcells_offset
    bcc Graphics_ClearCells_Part
    inc clearcells_offset+1
    bcs Graphics_ClearCells_Part
Graphics_ClearCells_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Screen.SetPixelByte(column, y, pixels).
.if Flag_Screen_SetPixelByte
Screen_SetPixelByte:
    sta zp_gfx_mask                 ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_a
    tay
    lsr
    lsr
    lsr
    tax                             ; the cell row
    #stack_pull_int_a
    asl                             ; the column * 8, its bit 8 in the carry
    asl
    asl
    sta zp_gfx_ptr_low
    lda bitmap_cellrow_high,x
    adc #0
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta zp_gfx_ptr_high
    tya
    and #7
    ora bitmap_cellrow_low,x        ; (a multiple of 64)
    tay
    lda zp_gfx_mask
    sta (zp_gfx_ptr_low),y
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Screen.PaintCells(column, row, width, height, matrix): the matrix bytes of a
; rectangle of cells of the current draw target.
.if Flag_Screen_PaintCells
Screen_PaintCells:
    sta zp_cell_val_m               ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_cell_h
    #stack_pull_int zp_cell_w
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    lda zp_cell_w
    beq Screen_PaintCells_Done
    lda zp_cell_h
    beq Screen_PaintCells_Done
    ldx zp_cell_y
    lda paintcells_row_low,x
    clc
    adc zp_cell_x
    sta zp_cell_mptr_low
    lda paintcells_row_high,x
    adc #0
.if GRAPHICS_DOUBLE_BUFFER
    ldx graphics_draw_delta
    beq +
    clc
    adc #>(Graphics_ColorMatrix2 - Graphics_ColorMatrix)
+
.endif
    sta zp_cell_mptr_high
Screen_PaintCells_Row:
    ldy zp_cell_w
    dey
    lda zp_cell_val_m
-   sta (zp_cell_mptr_low),y
    dey
    bpl -
    lda zp_cell_mptr_low
    clc
    adc #40
    sta zp_cell_mptr_low
    bcc +
    inc zp_cell_mptr_high
+   dec zp_cell_h
    bne Screen_PaintCells_Row
Screen_PaintCells_Done:
    #stack_return_to_saved_address zp_tmp1_low
paintcells_row_low .byte <(Graphics_ColorMatrix + 40 * range(25))
paintcells_row_high .byte >(Graphics_ColorMatrix + 40 * range(25))
.if GRAPHICS_DOUBLE_BUFFER
.cerror (<Graphics_ColorMatrix) != (<Graphics_ColorMatrix2), "the two matrices must differ in whole pages"
.endif
.endif

.if Flag_Screen_SetScreenMode | Flag_Screen_SetBitmapColors

; In: A = high byte of the color matrix's base address (low byte is 0),
; X = value to fill all 1000 cells with. Destroys A, X, Y.
Graphics_FillColorMatrix:
    sta zp_gfx_ptr_high
    lda #0
    sta zp_gfx_ptr_low
    txa
    ldx #3                         ; 3 full pages (3*256=768)
Graphics_FillColorMatrix_PageLoop:
    ldy #0
Graphics_FillColorMatrix_ByteLoop:
    sta (zp_gfx_ptr_low),y
    iny
    bne Graphics_FillColorMatrix_ByteLoop
    inc zp_gfx_ptr_high
    dex
    bne Graphics_FillColorMatrix_PageLoop
    ldy #0                         ; final partial page: 1000-768=232 bytes
Graphics_FillColorMatrix_TailLoop:
    sta (zp_gfx_ptr_low),y
    iny
    cpy #232
    bne Graphics_FillColorMatrix_TailLoop
    rts
.endif

.if Flag_Screen_SetScreenMode

; Shared body of ScreenMode.Bitmap and ScreenMode.MultiColor: clears the
; bitmap(s), fills the color matrix/matrices, sets up double buffering if
; used, and points $d018 at bitmap mode's matrix/bitmap, plus turns on BMM
; ($d011 bit 5 -- true for both bitmap sub-modes alike). Does NOT touch
; $d016 (MCM) -- that differs between the two (MultiColor also needs to
; save $d016 first), so it's left to Screen_SetScreenMode's own two tails
; below. %00111000: bits 7-4 (video matrix, 1K units) = %0011 = block 3 =
; $0c00 (Graphics_ColorMatrix); bit 3 (bitmap half, 8K units) = 1 = $2000
; (Graphics_Bitmap).
Graphics_EnterBitmapMode:
    lda #>Graphics_Bitmap
    jsr Graphics_ClearBitmap
    lda #>Graphics_ColorMatrix
    ldx #0
    jsr Graphics_FillColorMatrix
.if GRAPHICS_DOUBLE_BUFFER
    lda #>Graphics_Bitmap2
    jsr Graphics_ClearBitmap
    lda #>Graphics_ColorMatrix2
    ldx #0
    jsr Graphics_FillColorMatrix
    lda #0
    sta graphics_draw_delta       ; draw into (and show) buffer 0 to start with
    lda $dd00
    ora #%00000011                ; VIC bank 0
    sta $dd00
.endif
.if GRAPHICS_HIGH
    lda $dd00
    and #%11111100                ; VIC bank 3 ($C000-$FFFF): matrix $CC00, bitmap $E000
    sta $dd00
.endif
    lda $d018
    sta graphics_saved_d018
    lda #%00111000
    sta $d018
    lda $d011
.if Flag_Screen_SetSplit
    and #%01111111                ; bit 7 reads back the raster line's bit 8: don't write it into the compare
.endif
    ora #%00100000                ; BMM on
    sta $d011
    rts

; In: zp_gfx_on = ScreenMode (0=Character, 1=Bitmap, 2=MultiColor).
Screen_SetScreenMode:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_on
    lda zp_gfx_on
    beq Screen_SetScreenMode_Character
    cmp #2
    beq Screen_SetScreenMode_MultiColor

Screen_SetScreenMode_Bitmap:
    jsr Graphics_EnterBitmapMode
    lda #0
    sta graphics_multicolor_active
    lda $d016
    and #%11101111                 ; MCM off, in case a prior call set it
    sta $d016
    jmp Screen_SetScreenMode_Done

Screen_SetScreenMode_MultiColor:
    jsr Graphics_EnterBitmapMode
    lda #1
    sta graphics_multicolor_active
    lda $d016
    sta graphics_saved_d016
    ora #%00010000                 ; MCM on
    sta $d016
    jmp Screen_SetScreenMode_Done

; $d016 is only touched here if graphics_multicolor_active says MultiColor
; was actually the last mode entered -- a Bitmap-only (or never-bitmap)
; caller's $d016 is left completely alone, matching the old
; DisableBitmapMode's behavior exactly for that case.
Screen_SetScreenMode_Character:
    lda $d011
.if Flag_Screen_SetSplit
    and #%01011111                 ; BMM off (and see Graphics_EnterBitmapMode on bit 7)
.else
    and #%11011111                 ; BMM off
.endif
    sta $d011
    lda graphics_saved_d018
    sta $d018
    lda graphics_multicolor_active
    beq Screen_SetScreenMode_Character_NoD016
    lda graphics_saved_d016
    sta $d016
    lda #0
    sta graphics_multicolor_active
Screen_SetScreenMode_Character_NoD016:
.if GRAPHICS_DOUBLE_BUFFER | GRAPHICS_HIGH
    lda $dd00
    ora #%00000011                 ; VIC bank 0 again (the text screen's)
    sta $dd00
.endif

Screen_SetScreenMode_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Double buffering: Screen.SetDrawBuffer / SwapBuffers / SetBitmapColors
; ===========================================================================
; Buffer 0 is Graphics_Bitmap/Graphics_ColorMatrix in VIC bank 0 ($D018=$38),
; buffer 1 is Graphics_Bitmap2/Graphics_ColorMatrix2 in VIC bank 1 ($D018=$80:
; matrix at bank offset $2000, bitmap at offset 0) -- see the layout block in
; ProgramEntry.asm. Drawing goes into whichever buffer graphics_draw_delta
; selects; the display shows the other one.
.if GRAPHICS_DOUBLE_BUFFER

graphics_draw_delta .byte 0      ; 0 = draw into buffer 0, else GRAPHICS_BUFFER_DELTA

.if Flag_Screen_SetDrawBuffer
Screen_SetDrawBuffer:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_on
    lda zp_gfx_on
    beq +
    lda #GRAPHICS_BUFFER_DELTA
+   sta graphics_draw_delta
    #stack_return_to_saved_address zp_tmp1_low
.endif

; $0FF0, in the dead gap between the BASIC boot stub and compiled code
; (* = $1000) -- genuinely free regardless of whether this build uses
; graphics mode, same placement reasoning Graphics_ColorMatrix's own
; $0c00 relies on (see that label's comment). Never written by anything
; in a normal build, so a freshly assembled .prg always reads 0 here
; (true/double-buffered) -- an external tool (e.g. a hex editor) can
; patch it nonzero to force the single-buffered path instead, letting
; one build be compared both ways without a separate build or the
; calling program needing to know or declare this address itself
; (RotatingCube.cs is where this pattern first came from, as a literal
; hardcoded address -- generalized here into the library instead).
.if Flag_Screen_DoubleBuffered
Screen_DoubleBuffered:
    #stack_save_return_adress zp_tmp1_low
    lda $0ff0
    beq +
    #stack_push_int 0
    jmp Screen_DoubleBuffered_Done
+   #stack_push_int 1
Screen_DoubleBuffered_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Shows the buffer that was just drawn into, then makes the other one the
; draw target. The wait puts the beam on line 251, in the bottom border,
; where the VIC reads no bitmap data, so the two register writes below
; (which land a few cycles apart) can't tear the picture; the new buffer is
; what the next frame starts with. $DD00's upper bits are the serial bus, so
; only bits 0-1 (VIC bank: %11 = bank 0, %10 = bank 1) are touched.
.if Flag_Screen_SwapBuffers
Screen_SwapBuffers:
    #stack_save_return_adress zp_tmp1_low
    jsr Raster_WaitVBlank
    lda graphics_draw_delta
    bne Graphics_Swap_ShowBuffer1
    lda #%00111000                ; buffer 0: matrix $0c00, bitmap $2000
    sta $d018
    lda $dd00
    ora #%00000011
    sta $dd00
    lda #GRAPHICS_BUFFER_DELTA
    sta graphics_draw_delta       ; next frame is drawn into buffer 1
    jmp Graphics_Swap_Done
Graphics_Swap_ShowBuffer1:
    lda #%10000000                ; buffer 1: matrix $6000, bitmap $4000
    sta $d018
    lda $dd00
    and #%11111100
    ora #%00000010
    sta $dd00
    lda #0
    sta graphics_draw_delta       ; next frame is drawn into buffer 0
Graphics_Swap_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

.endif

; Sets every cell of the color matrix (both buffers' when double buffering)
; to one foreground/background byte (high nibble = foreground, low =
; background).
.if Flag_Screen_SetBitmapColors
Screen_SetBitmapColors:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_on
    ldx zp_gfx_on
    lda #>Graphics_ColorMatrix
    jsr Graphics_FillColorMatrix
.if GRAPHICS_DOUBLE_BUFFER
    ldx zp_gfx_on
    lda #>Graphics_ColorMatrix2
    jsr Graphics_FillColorMatrix
.endif
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Shared line-plotting helpers -- used by DrawRectangle/DrawTrapezoid
; directly, and by DrawLine/DrawCircle for their own straight spans.
; ===========================================================================
.if Flag_Screen_DrawLine | Flag_Screen_DrawRectangle | Flag_Screen_DrawTrapezoid | GRAPHICS_QUAD | Flag_Screen_DrawCircle

; Which bits of a byte a span touches in its first / last byte. The first
; byte is covered from a column to its right edge (span_left_mask, indexed
; by x&7); the last from its left edge through a column (span_right_mask).
; Multicolor uses the same tables at the column rounded to its pair
; boundary (col&6 for the start, col|1 for the end): a 2-bit pair covers
; two columns, so whichever column of a pair a span touches, the whole pair
; is affected -- exactly what plotting the pixels one at a time did.
span_left_mask .byte $FF,$7F,$3F,$1F,$0F,$07,$03,$01
span_right_mask .byte $80,$C0,$E0,$F0,$F8,$FC,$FE,$FF

; ---------------------------------------------------------------------------
; Horizontal spans, a byte at a time. A byte holds 8 pixels (hi-res: 8 bits;
; multicolor: 4 two-bit pairs, still 8 columns of x) at one fixed address --
; unlike a vertical run, which lands in a different byte almost every
; pixel (Graphics_VLine_Core, deliberately not given this treatment). So a
; span [x0,x1] on one scanline is: the first byte (only some of its
; columns), some number of fully covered bytes, the last byte (only some of
; its columns). Every byte -- partial or not -- is written with one
; read-modify-write or plain store, never per pixel:
;     byte = (byte AND notMask) OR (fill AND mask)
; with fill $FF/$00 for hi-res set/clear, and for multicolor the color's
; repeated pattern (set) or $00 (clear, always to Background).
;
; Graphics_SpanSetup computes everything that depends only on x0/x1/color
; (so a rectangle does it ONCE for all its rows); Graphics_SpanRow then
; applies it to one row. It is two parts: Graphics_SpanFillSetup (what
; depends on zp_gfx_on/zp_gfx_color and the screen mode only -- a trapezoid
; runs it once per shape) and Graphics_SpanEdges (the x0/x1 part, every row
; of a trapezoid). Scratch: the zp_gfx_span_* names (zeropage.asm) --
; registers DrawLine uses, which nothing that calls these ever needs across
; the call (Graphics_HLine_Core is reached from DrawCircle and DrawRectangle
; with dx_low/dy/endy/cx/cy live, none of which are touched).
;
; In: zp_gfx_x_low/high <= zp_gfx_endx_low/high, zp_gfx_on, zp_gfx_color.
; Out: the zp_gfx_span_* bytes. Destroys A, X, zp_gfx_mask.
; ---------------------------------------------------------------------------
Graphics_SpanSetup:
    jsr Graphics_SpanFillSetup
    jmp Graphics_SpanEdges

; The fill (what a fully covered byte becomes) and the screen mode's column
; rounding: multicolor rounds a span's first column down to its pair
; (col & 6) and its last one up (col | 1), hi-res keeps them (col & 7, | 0).
graphics_span_head_and .byte 7
graphics_span_tail_ora .byte 0

Graphics_SpanFillSetup:
    lda graphics_multicolor_active
    beq +
    lda #6
    ldx #1
    bne ++
+   lda #7
    ldx #0
+   sta graphics_span_head_and
    stx graphics_span_tail_ora
    lda #0
    ldx zp_gfx_on
    beq Graphics_SpanSetup_FillDone
    lda graphics_multicolor_active
    bne Graphics_SpanSetup_FillMC
    lda #$FF
    bne Graphics_SpanSetup_FillDone
Graphics_SpanSetup_FillMC:
    ldx zp_gfx_color
    lda mc_fill_pattern,x
Graphics_SpanSetup_FillDone:
    sta zp_gfx_span_fill
    rts

; After Graphics_SpanFillSetup: the masks and byte count for x0..x1.
Graphics_SpanEdges:
    lda zp_gfx_endx_high               ; count = (endx>>3) - (x>>3): the number
    lsr                                ; of bytes after the first
    lda zp_gfx_endx_low
    ror
    lsr
    lsr
    sta zp_gfx_span_count
    lda zp_gfx_x_high
    lsr
    lda zp_gfx_x_low
    ror
    lsr
    lsr
    sta zp_gfx_sy                      ; scratch: the first byte's column index
    lda zp_gfx_span_count
    sec
    sbc zp_gfx_sy
    sta zp_gfx_span_count
.if Flag_Screen_DrawTrapezoid | GRAPHICS_QUAD
    jmp Graphics_SpanEdges_Masks

; The same, for x0 and x1 both under 256 (their high bytes are not read):
; the narrow row loops of the trapezoid and the quad.
Graphics_SpanEdges8:
    lda zp_gfx_x_low
    lsr
    lsr
    lsr
    sta zp_gfx_sy
    lda zp_gfx_endx_low
    lsr
    lsr
    lsr
    sec
    sbc zp_gfx_sy
    sta zp_gfx_span_count
.endif

Graphics_SpanEdges_Masks:
    lda zp_gfx_x_low                   ; first byte's mask
    and graphics_span_head_and
    tax
    lda span_left_mask,x
    sta zp_gfx_mask

    lda zp_gfx_endx_low                ; last byte's mask (raw, for now)
    and #7
    ora graphics_span_tail_ora
    tax
    lda span_right_mask,x
    sta zp_gfx_span_notTail

    lda zp_gfx_span_count              ; first byte == last byte: one byte,
    bne Graphics_SpanSetup_TwoBytes    ; touched only where both masks agree
    lda zp_gfx_mask
    and zp_gfx_span_notTail
    sta zp_gfx_mask
Graphics_SpanSetup_TwoBytes:
    lda zp_gfx_mask
    eor #$FF
    sta zp_gfx_span_notHead
    lda zp_gfx_mask
    and zp_gfx_span_fill
    sta zp_gfx_span_fillHead
    lda zp_gfx_span_notTail
    and zp_gfx_span_fill
    sta zp_gfx_span_fillTail
    lda zp_gfx_span_notTail
    eor #$FF
    sta zp_gfx_span_notTail
    rts

; Applies the span to one row. In: zp_gfx_ptr_low/high = the byte holding the
; span's first pixel (Graphics_ComputePixelPointer's result), after
; Graphics_SpanSetup. Destroys A, X, Y, and zp_gfx_ptr_high (moved on a page
; for a span of 32 bytes or more).
;
; The next byte along a row is 8 on (next cell, same scanline), so the n-th
; byte after the first is at (ptr),y with y = 8n: the fully covered ones are
; stored by an unrolled run of ldy #8n / sta (ptr),y, entered at the first
; one to write (8 cycles a byte). It reaches 31 bytes (y = 248); a wider span
; (a full 320-pixel row has 39) does the rest a page on first.
Graphics_SpanRow:
    ldy #0
    lda (zp_gfx_ptr_low),y
    and zp_gfx_span_notHead
    ora zp_gfx_span_fillHead
    sta (zp_gfx_ptr_low),y
    ldx zp_gfx_span_count
    beq Graphics_SpanRow_Done
    dex                                ; X = fully covered bytes
    beq Graphics_SpanRow_Tail
    cpx #32
    bcs Graphics_SpanRow_Wide
Graphics_SpanRow_Interior:
    lda graphics_span_entry_high,x     ; rts to the entry for X bytes
    pha
    lda graphics_span_entry_low,x
    pha
    lda zp_gfx_span_fill
    rts

; Bytes 32..X: offsets 0..8(X-32) from the next page.
Graphics_SpanRow_Wide:
    inc zp_gfx_ptr_high
    txa
    sec
    sbc #32
    asl
    asl
    asl
    tay
    lda zp_gfx_span_fill
-   sta (zp_gfx_ptr_low),y
    tya
    sec
    sbc #8
    tay
    lda zp_gfx_span_fill
    bcs -
    dec zp_gfx_ptr_high
    ldx #31
    bne Graphics_SpanRow_Interior

Graphics_SpanRow_Unrolled:
.for n = 31, n >= 1, n = n - 1
    ldy #8 * n
    sta (zp_gfx_ptr_low),y
.next
Graphics_SpanRow_Tail:
    lda zp_gfx_span_count              ; the last byte: 8 * count on, the
    asl                                ; carry out of the third shift being
    asl                                ; its page (count 32 or more)
    asl
    tay
    bcc +
    inc zp_gfx_ptr_high
+   lda (zp_gfx_ptr_low),y
    and zp_gfx_span_notTail
    ora zp_gfx_span_fillTail
    sta (zp_gfx_ptr_low),y
Graphics_SpanRow_Done:
    rts

; rts addresses (minus one) of the unrolled run's entry for n bytes, 1-31:
; each ldy/sta pair is 4 bytes, the one for byte n first.
graphics_span_entry_low
    .byte 0
.for n = 1, n <= 31, n = n + 1
    .byte <(Graphics_SpanRow_Tail - 4 * n - 1)
.next
graphics_span_entry_high
    .byte 0
.for n = 1, n <= 31, n = n + 1
    .byte >(Graphics_SpanRow_Tail - 4 * n - 1)
.next

; Plots pixels (zp_gfx_x_low/high .. zp_gfx_endx_low/high, zp_gfx_y)
; inclusive. Caller must ensure start <= end. Leaves x/y as they were.
; Destroys the zp_gfx_span_* scratch (see above), zp_gfx_mask, zp_gfx_ptr_*.
Graphics_HLine_Core:
    jsr Graphics_SpanSetup
    jsr Graphics_ComputePixelPointer
    jmp Graphics_SpanRow

.if Flag_Screen_DrawRectangle
; Same inputs as Graphics_RectOutline_Core. Every row of a filled rectangle
; is the SAME span (same x0/x1, same masks, same fill) at a different
; scanline, so the span is set up once (Graphics_SpanSetup) and the start
; byte's address is computed once. Then, down the rectangle:
;   - where it covers all 8 scanlines of a cell row, the row at once: the
;     bitmap stores a cell's 8 scanlines in consecutive bytes, and the next
;     cell right after them, so the fully covered cells are one run of bytes
;     (9 cycles each), with the first and last column masked on either side;
;   - the scanlines above and below those, one Graphics_SpanRow each.
; The row pointer lives in zp_gfx_dx_low/high -- DrawLine's registers,
; unused by DrawRectangle -- since both walk zp_gfx_ptr along the row. Its
; low 3 bits always equal y&7.
Graphics_FillRect_Core:
    jsr Graphics_SpanSetup
    jsr Graphics_ComputePixelPointer
    lda zp_gfx_ptr_low
    sta zp_gfx_dx_low
    lda zp_gfx_ptr_high
    sta zp_gfx_dx_high
Graphics_FillRect_Core_RowLoop:
    lda zp_gfx_dx_high
    sta zp_gfx_ptr_high
    lda zp_gfx_dx_low
    sta zp_gfx_ptr_low
    and #7
    bne Graphics_FillRect_Core_OneRow
    lda zp_gfx_endy
    sec
    sbc zp_gfx_y
    cmp #7
    bcs Graphics_FillRect_Core_CellRow
Graphics_FillRect_Core_OneRow:
    jsr Graphics_SpanRow
    lda zp_gfx_y
    cmp zp_gfx_endy
    beq Graphics_FillRect_Core_Done
    inc zp_gfx_y
    inc zp_gfx_dx_low
    bne +
    inc zp_gfx_dx_high
+   lda zp_gfx_dx_low
    and #7
    bne Graphics_FillRect_Core_RowLoop
    lda zp_gfx_dx_low                  ; the next cell row: +320, of which
    clc                                ; the incs did 8
    adc #<312
    sta zp_gfx_dx_low
    lda zp_gfx_dx_high
    adc #>312
    sta zp_gfx_dx_high
    jmp Graphics_FillRect_Core_RowLoop

Graphics_FillRect_Core_CellRow:
    ldy #7                             ; the first column
-   lda (zp_gfx_ptr_low),y
    and zp_gfx_span_notHead
    ora zp_gfx_span_fillHead
    sta (zp_gfx_ptr_low),y
    dey
    bpl -
    ldx zp_gfx_span_count
    beq Graphics_FillRect_Core_CellRowDone
    ldy #8
    dex                                ; X = fully covered cells
    beq Graphics_FillRect_Core_CellTail
    lda zp_gfx_span_fill
Graphics_FillRect_Core_Cell:
.rept 8
    sta (zp_gfx_ptr_low),y
    iny
.endrept
    bne +
    inc zp_gfx_ptr_high
+   dex
    bne Graphics_FillRect_Core_Cell
Graphics_FillRect_Core_CellTail:       ; Y = the last column's first byte
    ldx #8
-   lda (zp_gfx_ptr_low),y
    and zp_gfx_span_notTail
    ora zp_gfx_span_fillTail
    sta (zp_gfx_ptr_low),y
    iny
    dex
    bne -
Graphics_FillRect_Core_CellRowDone:
    lda zp_gfx_y                       ; 8 scanlines on (y + 7 <= endy)
    clc
    adc #7
    cmp zp_gfx_endy
    beq Graphics_FillRect_Core_Done
    adc #1                             ; (carry clear: below endy)
    sta zp_gfx_y
    lda zp_gfx_dx_low
    clc
    adc #<320
    sta zp_gfx_dx_low
    lda zp_gfx_dx_high
    adc #>320
    sta zp_gfx_dx_high
    jmp Graphics_FillRect_Core_RowLoop
Graphics_FillRect_Core_Done:
    rts
.endif

; Plots pixels (zp_gfx_x_low/high, zp_gfx_y .. zp_gfx_endy) inclusive.
; Caller must ensure start <= end. Destroys x, y, the zp_gfx_span_* scratch,
; zp_gfx_mask, zp_gfx_ptr_*, A, X, Y.
;
; A vertical run is one column, so it is a span whose first and last byte are
; the same one: Graphics_SpanSetup (with the end column = the start column)
; leaves the single byte's AND/OR masks in zp_gfx_span_notHead/fillHead --
; the same masks for every row -- and each row is then one read-modify-write.
; Within an 8x8 cell the 8 scanlines are consecutive bytes, so the pointer
; is kept at the cell's first byte and Y walks the scanline; leaving a cell
; moves the pointer down one cell row (320 bytes) and Y back to 0.
Graphics_VLine_Core:
    lda zp_gfx_x_low
    sta zp_gfx_endx_low
    lda zp_gfx_x_high
    sta zp_gfx_endx_high
    jsr Graphics_SpanSetup
    jsr Graphics_ComputePixelPointer
    lda zp_gfx_ptr_low
    and #7
    tay                                ; Y = scanline within the cell
    lda zp_gfx_ptr_low
    and #$F8
    sta zp_gfx_ptr_low                 ; pointer at the cell's first byte
    lda zp_gfx_endy
    sec
    sbc zp_gfx_y
    tax
    inx                                ; X = number of rows (1-200)
Graphics_VLine_Core_Loop:
    lda (zp_gfx_ptr_low),y
    and zp_gfx_span_notHead
    ora zp_gfx_span_fillHead
    sta (zp_gfx_ptr_low),y
    dex
    beq Graphics_VLine_Core_Done
    iny
    cpy #8
    bne Graphics_VLine_Core_Loop
    ldy #0                             ; next cell row: +320
    lda zp_gfx_ptr_low
    clc
    adc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>320
    sta zp_gfx_ptr_high
    jmp Graphics_VLine_Core_Loop
Graphics_VLine_Core_Done:
    rts
.endif

; ===========================================================================
; Screen.DrawRectangle
; ===========================================================================
.if Flag_Screen_DrawRectangle

; Ensures zp_gfx_x_low/high <= zp_gfx_endx_low/high and zp_gfx_y <=
; zp_gfx_endy, swapping each pair if not (a rectangle's corners can be
; passed in any order). Unsigned 16-bit compare via SBC: computing
; end-start and checking the resulting carry (set = did not borrow = end
; >= start) is the standard 6502 idiom.
Graphics_NormalizeRectCoords:
    sec
    lda zp_gfx_endx_low
    sbc zp_gfx_x_low
    lda zp_gfx_endx_high
    sbc zp_gfx_x_high
    bcs Graphics_NormalizeRectCoords_XOk
    ldy zp_gfx_x_low
    lda zp_gfx_endx_low
    sta zp_gfx_x_low
    sty zp_gfx_endx_low
    ldy zp_gfx_x_high
    lda zp_gfx_endx_high
    sta zp_gfx_x_high
    sty zp_gfx_endx_high
Graphics_NormalizeRectCoords_XOk:
    lda zp_gfx_y
    cmp zp_gfx_endy
    bcc Graphics_NormalizeRectCoords_YOk
    ldy zp_gfx_y
    lda zp_gfx_endy
    sta zp_gfx_y
    sty zp_gfx_endy
Graphics_NormalizeRectCoords_YOk:
    rts

; In: zp_gfx_x_low/high=x0, zp_gfx_y=y0, zp_gfx_endx_low/high=x1,
; zp_gfx_endy=y1 (already normalized), zp_gfx_on. Draws all 4 sides.
Graphics_RectOutline_Core:
    lda zp_gfx_x_low
    sta zp_gfx_rect_x0_low
    lda zp_gfx_x_high
    sta zp_gfx_rect_x0_high
    lda zp_gfx_y
    sta zp_gfx_rect_y0
    jsr Graphics_HLine_Core         ; top edge: y0, x0..x1
    lda zp_gfx_rect_x0_low
    sta zp_gfx_x_low
    lda zp_gfx_rect_x0_high
    sta zp_gfx_x_high
    lda zp_gfx_endy
    sta zp_gfx_y
    jsr Graphics_HLine_Core         ; bottom edge: y1, x0..x1
    lda zp_gfx_endx_low             ; right edge first: Graphics_VLine_Core
    sta zp_gfx_x_low                ; overwrites zp_gfx_endx with its own x
    lda zp_gfx_endx_high
    sta zp_gfx_x_high
    lda zp_gfx_rect_y0
    sta zp_gfx_y
    jsr Graphics_VLine_Core         ; right edge: x1, y0..y1
    lda zp_gfx_rect_x0_low
    sta zp_gfx_x_low
    lda zp_gfx_rect_x0_high
    sta zp_gfx_x_high
    lda zp_gfx_rect_y0
    sta zp_gfx_y
    jmp Graphics_VLine_Core         ; left edge: x0, y0..y1

Screen_DrawRectangle:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
    #stack_pull_int zp_gfx_filled
    #stack_pull_int16 zp_gfx_endy
    #stack_pull_int16 zp_gfx_endx_low
    #stack_pull_int16 zp_gfx_y
    #stack_pull_int16 zp_gfx_x_low
    #gfx_ram_on
    jsr Graphics_NormalizeRectCoords
    lda zp_gfx_filled
    beq Screen_DrawRectangle_Outline
    jsr Graphics_FillRect_Core
    jmp Screen_DrawRectangle_Done
Screen_DrawRectangle_Outline:
    jsr Graphics_RectOutline_Core
Screen_DrawRectangle_Done:
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Screen.DrawLine
; ===========================================================================
.if Flag_Screen_DrawLine

; Integer Bresenham with the exact same pixels as the textbook version (X-major
; when dx >= dy, error starts at half the major delta, the minor axis steps
; when the error goes negative -- SimpleEmulator.Test's GraphicsLineTests
; checks every pixel against a reference of that), but built for speed:
;
;   * The bitmap address and bit mask are computed once, for the start point,
;     and then stepped: an X step shifts the mask (adding/subtracting 8 to the
;     pointer only when it wraps to the next byte); the scanline within the
;     8-pixel cell row is in Y, so a Y step is iny/dey, moving the pointer
;     (by 320) only when it leaves the cell row.
;   * The error term is 8 bits, with the borrow from SBC as the "went
;     negative" test. That needs the major delta to fit in a byte: always
;     true for Y-major (dy <= 199), and for X-major unless dx > 255, which
;     takes the original 16-bit loop below (Graphics_DrawLine_XMajor_Wide).
;   * Each loop counts its pixels in X instead of comparing the coordinate with the end point, and there is a
;     separate loop per step direction, so nothing tests a direction per pixel.
;   * Set vs clear is patched into the loops' plot instruction before they
;     run (Graphics_DrawLine_Patch): "bit mask" (no effect on A) sets, "eor
;     mask" clears, since (b | m) ^ m == b & ~m. Program code is RAM, so this
;     is safe here.
;
; In: zp_gfx_x_low/high=x0, zp_gfx_y=y0 (start), zp_gfx_endx_low/high=x1,
; zp_gfx_endy=y1 (end), zp_gfx_on (nonzero = set, 0 = clear). Destroys A, X,
; Y and the zp_gfx_* registers -- including x/y, which are NOT advanced to the
; end point any more.

; The mask was shifted out of the byte (carry set): bring it back in at the
; other end, and move to the neighbouring byte, 8 bytes away. Leaves the
; carry clear.
gfx_byte_right .macro
    ror zp_gfx_mask                 ; becomes bit 7
    lda zp_gfx_ptr_low
    adc #8                          ; (the ror left the carry clear)
    sta zp_gfx_ptr_low
    bcc +
    inc zp_gfx_ptr_high
    clc
+
.endm

gfx_byte_left .macro
    rol zp_gfx_mask                 ; becomes bit 0
    lda zp_gfx_ptr_low
    sbc #7                          ; (the rol left the carry clear: 8)
    sta zp_gfx_ptr_low
    bcs +
    dec zp_gfx_ptr_high
+   clc
.endm

; Multicolor lines: advance one scanline down/up, then continue at \back. Within a cell the
; pointer moves by 1; crossing a cell boundary moves it 313 (down: from the
; cell's last scanline to the first of the next cell row) or -313.
gfx_ystep_down .macro back
    lda zp_gfx_ptr_low
    and #7
    cmp #7
    beq +
    inc zp_gfx_ptr_low
    jmp \back
+   lda zp_gfx_ptr_low
    clc
    adc #<313
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>313
    sta zp_gfx_ptr_high
    jmp \back
.endm

gfx_ystep_up .macro back
    lda zp_gfx_ptr_low
    and #7
    beq +
    dec zp_gfx_ptr_low
    jmp \back
+   lda zp_gfx_ptr_low
    sec
    sbc #<313
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    sbc #>313
    sta zp_gfx_ptr_high
    jmp \back
.endm

; Turns each loop's "bit mask" into "eor mask" when clearing ($24 = BIT zp,
; $45 = EOR zp). Destroys A, X.
Graphics_DrawLine_Patch:
    ldx #$45
    lda zp_gfx_on
    beq +
    ldx #$24
+   stx Graphics_DrawLine_XR_Plot
    stx Graphics_DrawLine_XL_Plot
    stx Graphics_DrawLine_YD_Plot
    stx Graphics_DrawLine_YU_Plot
    rts

Graphics_DrawLine_Core:
    ; dx = |x1-x0| (16-bit), sx = 1 if x1>=x0 else 0
    sec
    lda zp_gfx_endx_low
    sbc zp_gfx_x_low
    sta zp_gfx_dx_low
    lda zp_gfx_endx_high
    sbc zp_gfx_x_high
    sta zp_gfx_dx_high
    bpl Graphics_DrawLine_DXPositive
    sec
    lda #0
    sbc zp_gfx_dx_low
    sta zp_gfx_dx_low
    lda #0
    sbc zp_gfx_dx_high
    sta zp_gfx_dx_high
    lda #0
    sta zp_gfx_sx
    jmp Graphics_DrawLine_DXDone
Graphics_DrawLine_DXPositive:
    lda #1
    sta zp_gfx_sx
Graphics_DrawLine_DXDone:

    ; dy = |y1-y0| (8-bit magnitude, zero-extended to 16-bit), sy = 1 if
    ; y1>=y0 else 0.
    lda zp_gfx_endy
    sec
    sbc zp_gfx_y
    bcs Graphics_DrawLine_DYPositive
    eor #$ff
    clc
    adc #1
    sta zp_gfx_dy
    lda #0
    sta zp_gfx_sy
    jmp Graphics_DrawLine_DYDone
Graphics_DrawLine_DYPositive:
    sta zp_gfx_dy
    lda #1
    sta zp_gfx_sy
Graphics_DrawLine_DYDone:
    lda #0
    sta zp_gfx_dy_high

    ; A horizontal line is just a span (byte-at-a-time, see
    ; Graphics_HLine_Core): far faster than per-pixel plotting, and the only
    ; fast option for a multicolor line. HLine wants start <= end; sx says
    ; which way this line runs, so swap the ends first if it runs leftward.
    lda zp_gfx_dy
    bne Graphics_DrawLine_NotHorizontal
    lda zp_gfx_sx
    bne Graphics_DrawLine_HorizontalOrdered
    lda zp_gfx_x_low
    ldx zp_gfx_endx_low
    stx zp_gfx_x_low
    sta zp_gfx_endx_low
    lda zp_gfx_x_high
    ldx zp_gfx_endx_high
    stx zp_gfx_x_high
    sta zp_gfx_endx_high
Graphics_DrawLine_HorizontalOrdered:
    jmp Graphics_HLine_Core
Graphics_DrawLine_NotHorizontal:

    ; A vertical line (dx is 0) is a one-column span, in either mode:
    ; Graphics_VLine_Core sets the column's masks up once and then makes one
    ; read-modify-write per row (~30 cycles/pixel, against ~56 for the
    ; hi-res Y-major loop below). It wants y0 <= y1 (sy says which way this
    ; line runs).
    lda zp_gfx_dx_low
    ora zp_gfx_dx_high
    bne Graphics_DrawLine_NotVertical
    lda zp_gfx_sy
    bne Graphics_DrawLine_VerticalOrdered
    lda zp_gfx_y
    ldx zp_gfx_endy
    stx zp_gfx_y
    sta zp_gfx_endy
Graphics_DrawLine_VerticalOrdered:
    jmp Graphics_VLine_Core
Graphics_DrawLine_NotVertical:

    ; X-major if dx>=dy (unsigned 16-bit compare, same SBC/carry idiom as
    ; Graphics_NormalizeRectCoords). Multicolor lines can't use the hi-res
    ; loops below (the self-modified bit/eor plotting and the mask-shift
    ; stepping both assume a single-bit mask) -- graphics_multicolor_active
    ; routes them to Graphics_DrawLine_MC_XMajor / _YMajor instead, which
    ; are the same Bresenham stepping with a per-column pair plot.
    sec
    lda zp_gfx_dx_low
    sbc zp_gfx_dy
    lda zp_gfx_dx_high
    sbc zp_gfx_dy_high
    bcs Graphics_DrawLine_XMajorSelect
    jmp Graphics_DrawLine_YMajorSelect

Graphics_DrawLine_XMajorSelect:
    lda graphics_multicolor_active
    bne Graphics_DrawLine_MC_XMajor
    jmp Graphics_DrawLine_XMajor

Graphics_DrawLine_YMajorSelect:
    lda graphics_multicolor_active
    bne Graphics_DrawLine_MC_YMajor
    jmp Graphics_DrawLine_YMajor

; ---------------------------------------------------------------------------
; X-major (dx >= dy). dx <= 255: fast loops; wider: the 16-bit loop below.
; ---------------------------------------------------------------------------
Graphics_DrawLine_XMajor:
    lda zp_gfx_dx_high
    beq +
    jmp Graphics_DrawLine_XMajor_Wide
+   jsr Graphics_DrawLine_Patch
    jsr Graphics_DrawLine_Start
    lda zp_gfx_dx_low               ; err = dx >> 1
    lsr
    sta zp_gfx_err_low
    ldx zp_gfx_dx_low               ; X = pixel count, dx+1 (256 wraps to 0,
    inx                             ; which the dex/beq below counts as 256)
    dec zp_gfx_dy                   ; dy - 1: subtracted with the carry clear
    lda zp_gfx_sx
    beq Graphics_DrawLine_XL_Loop

Graphics_DrawLine_XR_Loop:
    lda (zp_gfx_ptr_low),y
    ora zp_gfx_mask
Graphics_DrawLine_XR_Plot:
    bit zp_gfx_mask
    sta (zp_gfx_ptr_low),y
    dex
    beq Graphics_DrawLine_Done
    lsr zp_gfx_mask
    bcs Graphics_DrawLine_XR_Byte
Graphics_DrawLine_XR_Err:                            ; carry clear
    lda zp_gfx_err_low              ; err -= dy; borrow = went negative
    sbc zp_gfx_dy
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_XR_Loop
    adc zp_gfx_dx_low               ; err += dx, and step Y
    sta zp_gfx_err_low
    lda zp_gfx_sy
    beq Graphics_DrawLine_XR_Up
    iny
    cpy #8
    bne Graphics_DrawLine_XR_Loop
    clc                             ; the next cell row: +320
    lda zp_gfx_ptr_low
    adc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>320
    sta zp_gfx_ptr_high
    ldy #0
    jmp Graphics_DrawLine_XR_Loop
Graphics_DrawLine_XR_Up:
    dey
    bpl Graphics_DrawLine_XR_Loop
    sec                             ; the cell row above: -320
    lda zp_gfx_ptr_low
    sbc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    sbc #>320
    sta zp_gfx_ptr_high
    ldy #7
    jmp Graphics_DrawLine_XR_Loop
Graphics_DrawLine_XR_Byte:
    #gfx_byte_right
    jmp Graphics_DrawLine_XR_Err

Graphics_DrawLine_XL_Loop:
    lda (zp_gfx_ptr_low),y
    ora zp_gfx_mask
Graphics_DrawLine_XL_Plot:
    bit zp_gfx_mask
    sta (zp_gfx_ptr_low),y
    dex
    beq Graphics_DrawLine_Done
    asl zp_gfx_mask
    bcs Graphics_DrawLine_XL_Byte
Graphics_DrawLine_XL_Err:                            ; carry clear
    lda zp_gfx_err_low              ; err -= dy; borrow = went negative
    sbc zp_gfx_dy
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_XL_Loop
    adc zp_gfx_dx_low               ; err += dx, and step Y
    sta zp_gfx_err_low
    lda zp_gfx_sy
    beq Graphics_DrawLine_XL_Up
    iny
    cpy #8
    bne Graphics_DrawLine_XL_Loop
    clc                             ; the next cell row: +320
    lda zp_gfx_ptr_low
    adc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>320
    sta zp_gfx_ptr_high
    ldy #0
    jmp Graphics_DrawLine_XL_Loop
Graphics_DrawLine_XL_Up:
    dey
    bpl Graphics_DrawLine_XL_Loop
    sec                             ; the cell row above: -320
    lda zp_gfx_ptr_low
    sbc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    sbc #>320
    sta zp_gfx_ptr_high
    ldy #7
    jmp Graphics_DrawLine_XL_Loop
Graphics_DrawLine_XL_Byte:
    #gfx_byte_left
    jmp Graphics_DrawLine_XL_Err

; ---------------------------------------------------------------------------
; Y-major (dy > dx, so dx <= 198 and the 8-bit error always fits).
; ---------------------------------------------------------------------------
Graphics_DrawLine_YMajor:
    jsr Graphics_DrawLine_Patch
    jsr Graphics_DrawLine_Start
    lda zp_gfx_dy                   ; err = dy >> 1
    lsr
    sta zp_gfx_err_low
    ldx zp_gfx_dy                   ; X = pixel count, dy+1 (<= 200)
    inx
    dec zp_gfx_dx_low               ; dx - 1: subtracted with the carry clear
    lda zp_gfx_sy
    beq Graphics_DrawLine_YU_Loop

Graphics_DrawLine_YD_Loop:
    lda (zp_gfx_ptr_low),y
    ora zp_gfx_mask
Graphics_DrawLine_YD_Plot:
    bit zp_gfx_mask
    sta (zp_gfx_ptr_low),y
    dex
    beq Graphics_DrawLine_Done
    iny
    cpy #8                          ; (leaves the carry clear below 8)
    beq Graphics_DrawLine_YD_Cell
Graphics_DrawLine_YD_Err:                            ; carry clear
    lda zp_gfx_err_low              ; err -= dx; borrow = went negative
    sbc zp_gfx_dx_low
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_YD_Loop
    adc zp_gfx_dy                   ; err += dy, and step X
    sta zp_gfx_err_low
    lda zp_gfx_sx
    beq Graphics_DrawLine_YD_Left
    lsr zp_gfx_mask
    bcc Graphics_DrawLine_YD_Loop
    #gfx_byte_right
    jmp Graphics_DrawLine_YD_Loop
Graphics_DrawLine_YD_Left:
    asl zp_gfx_mask
    bcc Graphics_DrawLine_YD_Loop
    #gfx_byte_left
    jmp Graphics_DrawLine_YD_Loop
Graphics_DrawLine_YD_Cell:
    clc                             ; the next cell row: +320
    lda zp_gfx_ptr_low
    adc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>320
    sta zp_gfx_ptr_high
    ldy #0
    jmp Graphics_DrawLine_YD_Err

Graphics_DrawLine_YU_Loop:
    lda (zp_gfx_ptr_low),y
    ora zp_gfx_mask
Graphics_DrawLine_YU_Plot:
    bit zp_gfx_mask
    sta (zp_gfx_ptr_low),y
    dex
    beq Graphics_DrawLine_Done
    dey
    bmi Graphics_DrawLine_YU_Cell
Graphics_DrawLine_YU_Clc:
    clc
Graphics_DrawLine_YU_Err:                            ; carry clear
    lda zp_gfx_err_low              ; err -= dx; borrow = went negative
    sbc zp_gfx_dx_low
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_YU_Loop
    adc zp_gfx_dy                   ; err += dy, and step X
    sta zp_gfx_err_low
    lda zp_gfx_sx
    beq Graphics_DrawLine_YU_Left
    lsr zp_gfx_mask
    bcc Graphics_DrawLine_YU_Loop
    #gfx_byte_right
    jmp Graphics_DrawLine_YU_Loop
Graphics_DrawLine_YU_Left:
    asl zp_gfx_mask
    bcc Graphics_DrawLine_YU_Loop
    #gfx_byte_left
    jmp Graphics_DrawLine_YU_Loop
Graphics_DrawLine_YU_Cell:
    sec                             ; the cell row above: -320
    lda zp_gfx_ptr_low
    sbc #<320
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    sbc #>320
    sta zp_gfx_ptr_high
    ldy #7
    jmp Graphics_DrawLine_YU_Clc

; The start pixel: zp_gfx_ptr = its cell's first byte in its row, Y = its
; scanline in the cell, zp_gfx_mask = its bit.
Graphics_DrawLine_Start:
    jsr Graphics_ComputePixelAddress
    lda zp_gfx_ptr_low              ; the low 3 bits are y & 7
    and #7
    tay
    lda zp_gfx_ptr_low
    and #$F8
    sta zp_gfx_ptr_low
    rts

Graphics_DrawLine_Done:
    rts

; ---------------------------------------------------------------------------
; X-major, plotting per-pixel through Graphics_SetPixel_Core with a 16-bit
; error term, from zp_gfx_x/y -- for dx > 255 (up to 319), where the fast
; loops' 8-bit error term would overflow, in either bitmap format. A full
; SetPixel per pixel, so much slower than the loops above, but such wide
; non-horizontal lines are rare; fully general (termination is "x reached
; endx", not tied to a byte-sized error term).
; ---------------------------------------------------------------------------
Graphics_DrawLine_XMajor_Wide:
    lda zp_gfx_dx_high              ; err = dx >> 1 (unsigned)
    lsr
    sta zp_gfx_err_high
    lda zp_gfx_dx_low
    ror
    sta zp_gfx_err_low
Graphics_DrawLine_Wide_Loop:
    jsr Graphics_SetPixel_Core
    lda zp_gfx_x_low
    cmp zp_gfx_endx_low
    bne Graphics_DrawLine_Wide_Step
    lda zp_gfx_x_high
    cmp zp_gfx_endx_high
    beq Graphics_DrawLine_Done
Graphics_DrawLine_Wide_Step:
    lda zp_gfx_sx                   ; x += sx (16-bit)
    beq Graphics_DrawLine_Wide_DecX
    inc zp_gfx_x_low
    bne Graphics_DrawLine_Wide_AfterX
    inc zp_gfx_x_high
    jmp Graphics_DrawLine_Wide_AfterX
Graphics_DrawLine_Wide_DecX:
    lda zp_gfx_x_low
    bne Graphics_DrawLine_Wide_DecX_NoBorrow
    dec zp_gfx_x_high
Graphics_DrawLine_Wide_DecX_NoBorrow:
    dec zp_gfx_x_low
Graphics_DrawLine_Wide_AfterX:
    sec                              ; err -= dy
    lda zp_gfx_err_low
    sbc zp_gfx_dy
    sta zp_gfx_err_low
    lda zp_gfx_err_high
    sbc zp_gfx_dy_high
    sta zp_gfx_err_high
    bpl Graphics_DrawLine_Wide_Loop
    lda zp_gfx_sy                   ; err < 0: y += sy
    beq Graphics_DrawLine_Wide_DecY
    inc zp_gfx_y
    jmp Graphics_DrawLine_Wide_AfterY
Graphics_DrawLine_Wide_DecY:
    dec zp_gfx_y
Graphics_DrawLine_Wide_AfterY:
    clc                              ; err += dx
    lda zp_gfx_err_low
    adc zp_gfx_dx_low
    sta zp_gfx_err_low
    lda zp_gfx_err_high
    adc zp_gfx_dx_high
    sta zp_gfx_err_high
    jmp Graphics_DrawLine_Wide_Loop

; ---------------------------------------------------------------------------
; Multicolor lines. The same Bresenham stepping (and the same pixels) as the
; hi-res loops above, with a different plot: a pixel is two bits shared with
; its x-neighbour, so instead of a single-bit mask the loops keep the pixel's
; column x&7 in X and plot through two 8-entry tables --
;   byte = (byte AND mc_col_clear[X]) OR mc_line_value[X]
; where mc_line_value is built once per line (Graphics_DrawLine_MC_Setup) as
; the color's repeated 2-bit pattern ANDed with each column's pair mask
; (0 when clearing, so the pair goes back to Background). An X step is inx
; (or dex), moving to the neighbouring byte, 8 bytes away, when it leaves
; 0-7; Y steps are the gfx_ystep_* macros (they only touch
; the pointer). Y stays 0 for the indirect access, the pixel count is in
; zp_gfx_line_count.
; ---------------------------------------------------------------------------
gfx_xstep_right_mc .macro
    inx
    cpx #8
    bne +
    ldx #0
    lda zp_gfx_ptr_low
    clc
    adc #8
    sta zp_gfx_ptr_low
    bcc +
    inc zp_gfx_ptr_high
+
.endm

gfx_xstep_left_mc .macro
    dex
    bpl +
    ldx #7
    lda zp_gfx_ptr_low
    sec
    sbc #8
    sta zp_gfx_ptr_low
    bcs +
    dec zp_gfx_ptr_high
+
.endm

mc_line_value .fill 8, 0

; In: zp_gfx_x_low/high, zp_gfx_y (start), zp_gfx_on, zp_gfx_color.
; Out: mc_line_value filled, zp_gfx_ptr_low/high = the start pixel's byte,
; X = its column (x&7), Y = 0. Destroys A, zp_gfx_mask.
Graphics_DrawLine_MC_Setup:
    lda #0
    ldx zp_gfx_on
    beq +
    ldx zp_gfx_color
    lda mc_fill_pattern,x
+   sta zp_gfx_mask
    ldx #7
-   lda zp_gfx_mask
    and mc_col_set,x
    sta mc_line_value,x
    dex
    bpl -
    jsr Graphics_ComputePixelPointer
    lda zp_gfx_x_low
    and #$07
    tax
    ldy #0
    rts

; X-major (dx >= dy). dx > 255 takes the 16-bit per-pixel loop above.
Graphics_DrawLine_MC_XMajor:
    lda zp_gfx_dx_high
    beq +
    jmp Graphics_DrawLine_XMajor_Wide
+   jsr Graphics_DrawLine_MC_Setup
    lda zp_gfx_dx_low               ; err = dx >> 1
    lsr
    sta zp_gfx_err_low
    lda zp_gfx_dx_low               ; pixel count dx+1 (256 wraps to 0, which
    clc                             ; the dec/beq below counts as 256)
    adc #1
    sta zp_gfx_line_count
    lda zp_gfx_sx
    beq Graphics_DrawLine_MCXL_Loop

Graphics_DrawLine_MCXR_Loop:
    lda (zp_gfx_ptr_low),y
    and mc_col_clear,x
    ora mc_line_value,x
    sta (zp_gfx_ptr_low),y
    dec zp_gfx_line_count
    beq Graphics_DrawLine_MC_Done
    #gfx_xstep_right_mc
    lda zp_gfx_err_low              ; err -= dy; borrow = went negative
    sec
    sbc zp_gfx_dy
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_MCXR_Loop
    clc                             ; err += dx, and step Y
    adc zp_gfx_dx_low
    sta zp_gfx_err_low
    lda zp_gfx_sy
    beq Graphics_DrawLine_MCXR_Up
    #gfx_ystep_down Graphics_DrawLine_MCXR_Loop
Graphics_DrawLine_MCXR_Up:
    #gfx_ystep_up Graphics_DrawLine_MCXR_Loop

Graphics_DrawLine_MCXL_Loop:
    lda (zp_gfx_ptr_low),y
    and mc_col_clear,x
    ora mc_line_value,x
    sta (zp_gfx_ptr_low),y
    dec zp_gfx_line_count
    beq Graphics_DrawLine_MC_Done
    #gfx_xstep_left_mc
    lda zp_gfx_err_low
    sec
    sbc zp_gfx_dy
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_MCXL_Loop
    clc
    adc zp_gfx_dx_low
    sta zp_gfx_err_low
    lda zp_gfx_sy
    beq Graphics_DrawLine_MCXL_Up
    #gfx_ystep_down Graphics_DrawLine_MCXL_Loop
Graphics_DrawLine_MCXL_Up:
    #gfx_ystep_up Graphics_DrawLine_MCXL_Loop

; Y-major (dy > dx, so dx <= 198 and the 8-bit error always fits).
Graphics_DrawLine_MC_YMajor:
    jsr Graphics_DrawLine_MC_Setup
    lda zp_gfx_dy                   ; err = dy >> 1
    lsr
    sta zp_gfx_err_low
    lda zp_gfx_dy                   ; pixel count dy+1 (<= 200)
    clc
    adc #1
    sta zp_gfx_line_count
    lda zp_gfx_sy
    beq Graphics_DrawLine_MCYU_Loop

Graphics_DrawLine_MCYD_Loop:
    lda (zp_gfx_ptr_low),y
    and mc_col_clear,x
    ora mc_line_value,x
    sta (zp_gfx_ptr_low),y
    dec zp_gfx_line_count
    beq Graphics_DrawLine_MC_Done
    #gfx_ystep_down Graphics_DrawLine_MCYD_Err
Graphics_DrawLine_MCYD_Err:
    lda zp_gfx_err_low              ; err -= dx; borrow = went negative
    sec
    sbc zp_gfx_dx_low
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_MCYD_Loop
    clc                             ; err += dy, and step X
    adc zp_gfx_dy
    sta zp_gfx_err_low
    lda zp_gfx_sx
    beq Graphics_DrawLine_MCYD_Left
    #gfx_xstep_right_mc
    jmp Graphics_DrawLine_MCYD_Loop
Graphics_DrawLine_MCYD_Left:
    #gfx_xstep_left_mc
    jmp Graphics_DrawLine_MCYD_Loop

Graphics_DrawLine_MCYU_Loop:
    lda (zp_gfx_ptr_low),y
    and mc_col_clear,x
    ora mc_line_value,x
    sta (zp_gfx_ptr_low),y
    dec zp_gfx_line_count
    beq Graphics_DrawLine_MC_Done
    #gfx_ystep_up Graphics_DrawLine_MCYU_Err
Graphics_DrawLine_MCYU_Err:
    lda zp_gfx_err_low
    sec
    sbc zp_gfx_dx_low
    sta zp_gfx_err_low
    bcs Graphics_DrawLine_MCYU_Loop
    clc
    adc zp_gfx_dy
    sta zp_gfx_err_low
    lda zp_gfx_sx
    beq Graphics_DrawLine_MCYU_Left
    #gfx_xstep_right_mc
    jmp Graphics_DrawLine_MCYU_Loop
Graphics_DrawLine_MCYU_Left:
    #gfx_xstep_left_mc
    jmp Graphics_DrawLine_MCYU_Loop

Graphics_DrawLine_MC_Done:
    rts

Screen_DrawLine:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
    #stack_pull_int16 zp_gfx_endy
    #stack_pull_int16 zp_gfx_endx_low
    #stack_pull_int16 zp_gfx_y
    #stack_pull_int16 zp_gfx_x_low
    #gfx_ram_on
    jsr Graphics_DrawLine_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Screen.DrawTrapezoid
; ===========================================================================
.if Flag_Screen_DrawTrapezoid

; Ensures zp_gfx_y <= zp_gfx_endy, swapping each row's x-pair together with
; the y's if not (a trapezoid's two rows can be given in either order) --
; same unsigned-compare idiom as Graphics_NormalizeRectCoords, but three
; pairs move together here, so both edges stay matched to their own row.
Graphics_NormalizeTrapezoidCoords:
    lda zp_gfx_y
    cmp zp_gfx_endy
    bcc Graphics_NormalizeTrapezoidCoords_Ok
    beq Graphics_NormalizeTrapezoidCoords_Ok
    ldy zp_gfx_y
    lda zp_gfx_endy
    sta zp_gfx_y
    sty zp_gfx_endy
    ldy zp_gfx_x_low
    lda zp_gfx_endx_low
    sta zp_gfx_x_low
    sty zp_gfx_endx_low
    ldy zp_gfx_x_high
    lda zp_gfx_endx_high
    sta zp_gfx_x_high
    sty zp_gfx_endx_high
    ldy zp_gfx_cx_low
    lda zp_gfx_dx_low
    sta zp_gfx_cx_low
    sty zp_gfx_dx_low
    ldy zp_gfx_cx_high
    lda zp_gfx_dx_high
    sta zp_gfx_cx_high
    sty zp_gfx_dx_high
Graphics_NormalizeTrapezoidCoords_Ok:
    rts

; In: zp_gfx_x_low/high=x0Left, zp_gfx_cx_low/high=x0Right, zp_gfx_y=y0,
; zp_gfx_endx_low/high=x1Left, zp_gfx_dx_low/high=x1Right, zp_gfx_endy=y1,
; zp_gfx_on, zp_gfx_color. Fills every row y0..y1 inclusive with the span
; whose left/right x are linearly interpolated between (x0Left,x0Right) at
; y0 and (x1Left,x1Right) at y1 -- a general 4-corner trapezoid (a
; rectangle is the special case x0Left=x1Left/x0Right=x1Right; a triangle
; is x0Left=x0Right or x1Left=x1Right, a corner degenerating to a point).
;
; Each edge's per-row movement is a one-time division (Divide16Core, the
; same shift-subtract routine the compiler's own / operator uses) into an
; integer step (added to that edge's x every row) plus a remainder; a
; per-row DDA error accumulator folds the remainder in without any further
; division (same idea as Graphics_DrawLine's Bresenham error term, just
; between rows instead of between pixels). The step is kept signed (negated
; for an edge moving left), and so is the step with the remainder's extra
; pixel (+1 or -1) added, so a row adds one or the other without branching
; on the direction. The error is kept biased by 256 - height, so that
; "error + rem >= height" is the carry out of one add. The row itself is
; filled via Graphics_SpanEdges/SpanRow, the same byte-level span fill as
; HLine_Core/FillRect_Core, with the fill set up once
; (Graphics_SpanFillSetup) and the row's address stepped down a scanline
; (graphics_trap_row, x = 0) instead of computed afresh.
;
; A shape whose four x are all under 256 (every x it reaches is between
; them) runs a narrow copy of the row loop: 8-bit edges and span ends.
;
; Destroys A, X, Y and every zp_gfx_* register except zp_gfx_on/zp_gfx_color.
; The row loop: wide = 0 for x under 256 (the high bytes stay 0 and are not
; touched), 1 for the full 16 bits.
graphics_trap_rows .macro wide
RowLoop:
.if \wide
    jsr Graphics_SpanEdges
.else
    jsr Graphics_SpanEdges8
.endif
    lda zp_gfx_x_low                  ; the span's first byte: the row + (x & ~7)
    and #$F8
    clc
    adc graphics_trap_row
    sta zp_gfx_ptr_low
    lda graphics_trap_row+1
.if \wide
    adc zp_gfx_x_high
.else
    adc #0
.endif
    sta zp_gfx_ptr_high
    jsr Graphics_SpanRow
    lda zp_gfx_y
    cmp zp_gfx_endy
    beq Done
    inc zp_gfx_y

    ; --- the next row: +1 within a cell, +313 (320-7) into the next cell
    ; row, of which the inc did 1. A row at x = 0 is the bitmap (page
    ; aligned) + 320 * cell row + 0..7: its low byte is 64n + 0..7, never
    ; $FF, so the inc never carries ---
    inc graphics_trap_row
    lda graphics_trap_row
    and #7
    bne RowDone
    lda graphics_trap_row
    clc
    adc #<312
    sta graphics_trap_row
    lda graphics_trap_row+1
    adc #>312
    sta graphics_trap_row+1
RowDone:
    #graphics_trap_edge zp_gfx_x_low, zp_gfx_x_high, zp_gfx_trap_left_error, zp_gfx_trap_left_rem, zp_gfx_trap_left_step_low, zp_gfx_trap_left_step_high, graphics_trap_left_stepx, \wide
    #graphics_trap_edge zp_gfx_endx_low, zp_gfx_endx_high, zp_gfx_trap_right_error, zp_gfx_trap_right_rem, zp_gfx_trap_right_step_low, zp_gfx_trap_right_step_high, graphics_trap_right_stepx, \wide
    jmp RowLoop
Done:
    rts
.endm

; One edge's next row: x += step, or step with the extra pixel when the
; error's add carries (error + rem >= height); then the error is re-biased.
graphics_trap_edge .macro xlow, xhigh, error, rem, steplow, stephigh, stepx, wide
    lda \error
    clc
    adc \rem
    bcc NoExtra
    adc graphics_trap_bias           ; carry set: + 256 - height
    sta \error
    clc
    lda \xlow
    adc \stepx
    sta \xlow
.if \wide
    lda \xhigh
    adc \stepx+1
    sta \xhigh
.endif
    jmp Next
NoExtra:
    sta \error                       ; carry still clear
    lda \xlow
    adc \steplow
    sta \xlow
.if \wide
    lda \xhigh
    adc \stephigh
    sta \xhigh
.endif
Next:
.endm

graphics_trap_row .word 0
graphics_trap_left_stepx  .word 0  ; the steps with the extra pixel
graphics_trap_right_stepx .word 0
graphics_trap_bias  .byte 0        ; 255 - height: + carry, 256 - height
graphics_trap_wide  .byte 0        ; an x of 256 or more: the 16-bit loop

Graphics_Trapezoid_Core:
    jsr Graphics_NormalizeTrapezoidCoords
    lda zp_gfx_x_high
    ora zp_gfx_cx_high
    ora zp_gfx_endx_high
    ora zp_gfx_dx_high
    sta graphics_trap_wide

    lda zp_gfx_endy                  ; height = y1 - y0, cached once: y
    sec                               ; itself becomes the row loop counter
    sbc zp_gfx_y                      ; below, so this can't be recomputed
    sta zp_gfx_trap_height            ; from y/endy partway through
    eor #$FF
    sta graphics_trap_bias

    ; --- left edge: delta = x1Left(endx) - x0Left(x), into zp_param2 ---
    ldx #0                            ; sign: $00 right, $FF left
    sec
    lda zp_gfx_endx_low
    sbc zp_gfx_x_low
    sta zp_param2_low
    lda zp_gfx_endx_high
    sbc zp_gfx_x_high
    sta zp_param2_high
    bpl Graphics_Trapezoid_LeftPositive
    jsr Graphics_Trapezoid_NegateParam2
    ldx #$FF
Graphics_Trapezoid_LeftPositive:
    stx zp_gfx_trap_left_sign
    lda zp_gfx_trap_height
    sta zp_param1_low
    lda #0
    sta zp_param1_high
    jsr Divide16Core
    lda zp_gfx_trap_left_sign
    beq +
    jsr Graphics_Trapezoid_NegateParam2
+   lda zp_param2_low
    sta zp_gfx_trap_left_step_low
    ldx zp_gfx_trap_left_sign          ; + the extra pixel: $0001 or $FFFF
    txa
    ora #1
    clc
    adc zp_param2_low
    sta graphics_trap_left_stepx
    lda zp_param2_high
    sta zp_gfx_trap_left_step_high
    txa
    adc zp_param2_high
    sta graphics_trap_left_stepx+1
    lda zp_param0_low
    sta zp_gfx_trap_left_rem
    lda graphics_trap_bias              ; error 0, biased
    clc
    adc #1
    sta zp_gfx_trap_left_error

    ; --- move x0Right (cx) into endx: row-0 starting value for the right edge ---
    lda zp_gfx_cx_low
    sta zp_gfx_endx_low
    lda zp_gfx_cx_high
    sta zp_gfx_endx_high

    ; --- right edge: delta = x1Right(dx) - x0Right(cx), into zp_param2 ---
    ldx #0
    sec
    lda zp_gfx_dx_low
    sbc zp_gfx_cx_low
    sta zp_param2_low
    lda zp_gfx_dx_high
    sbc zp_gfx_cx_high
    sta zp_param2_high
    bpl Graphics_Trapezoid_RightPositive
    jsr Graphics_Trapezoid_NegateParam2
    ldx #$FF
Graphics_Trapezoid_RightPositive:
    stx zp_gfx_trap_right_sign
    lda zp_gfx_trap_height
    sta zp_param1_low
    lda #0
    sta zp_param1_high
    jsr Divide16Core
    lda zp_gfx_trap_right_sign
    beq +
    jsr Graphics_Trapezoid_NegateParam2
+   lda zp_param2_low
    sta zp_gfx_trap_right_step_low
    ldx zp_gfx_trap_right_sign          ; + the extra pixel: $0001 or $FFFF
    txa
    ora #1
    clc
    adc zp_param2_low
    sta graphics_trap_right_stepx
    lda zp_param2_high
    sta zp_gfx_trap_right_step_high
    txa
    adc zp_param2_high
    sta graphics_trap_right_stepx+1
    lda zp_param0_low
    sta zp_gfx_trap_right_rem
    lda graphics_trap_bias              ; error 0, biased
    clc
    adc #1
    sta zp_gfx_trap_right_error

    jsr Graphics_SpanFillSetup

    ; --- the first row's address at x = 0 (see Graphics_ComputePixelPointer) ---
    lda zp_gfx_y
    lsr
    lsr
    lsr
    tax
    lda zp_gfx_y
    and #7
    ora bitmap_cellrow_low,x
    sta graphics_trap_row
    lda bitmap_cellrow_high,x
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta graphics_trap_row+1

    lda graphics_trap_wide
    bne Graphics_Trapezoid_Wide
    #graphics_trap_rows 0
Graphics_Trapezoid_Wide:
    #graphics_trap_rows 1

; zp_param2 = -zp_param2 (16-bit).
Graphics_Trapezoid_NegateParam2:
    sec
    lda #0
    sbc zp_param2_low
    sta zp_param2_low
    lda #0
    sbc zp_param2_high
    sta zp_param2_high
    rts

Screen_DrawTrapezoid:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
    #stack_pull_int16 zp_gfx_endy          ; y1
    #stack_pull_int16 zp_gfx_dx_low        ; x1Right
    #stack_pull_int16 zp_gfx_endx_low      ; x1Left
    #stack_pull_int16 zp_gfx_y             ; y0
    #stack_pull_int16 zp_gfx_cx_low        ; x0Right
    #stack_pull_int16 zp_gfx_x_low         ; x0Left
    #gfx_ram_on
    jsr Graphics_Trapezoid_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Screen.FillQuad
; ===========================================================================
.if GRAPHICS_QUAD

; Fills a convex quadrilateral given by its four corners in order around it
; (either direction): every row from the top corner to the bottom one, from
; one side's edge to the other's. Two chains of edges are walked down from
; the top corner (the first one with the smallest y), A forwards through
; the corners and B backwards; each edge is set up once, when its chain
; reaches its upper corner (one division, Divide16Core: an integer step per
; row plus a remainder folded in by a DDA error, kept biased by 256 - its
; height so that "error + rem >= height" is the carry out of one add, as in
; Graphics_Trapezoid_Core), and both chains meet at the bottom. Each row the
; two x are put in order, so a rounding slip on a near-edge-on shape can
; never make a backwards span. Rows are filled with Graphics_SpanEdges/
; SpanRow, the row address stepped down a scanline (Graphics_FillQuad_Wide),
; or, in a shape whose four x are all under 256, by a faster row loop of its
; own (Graphics_FillQuad_Narrow).
;
; Flat edges are crossed at once (at the top, the row then spans the flat
; top edge); one going back up (not a convex shape) stops its chain, which
; then keeps its x: x always stays between corners. A shape of no height
; fills its one row from its smallest x to its largest.
;
; In: graphics_quad_x/y (corner i at 2i: x 16-bit, y its low byte),
; zp_gfx_on, zp_gfx_color. Destroys A, X, Y and every zp_gfx_* register
; except zp_gfx_on/zp_gfx_color.
graphics_quad_x      .fill 8
graphics_quad_y      .fill 8
graphics_quad_row    .word 0
graphics_quad_wide   .byte 0       ; an x of 256 or more: the 16-bit loop
; The bits of a span's first / last byte outside it (~span_left/right_mask).
span_left_keep       .byte $00,$80,$C0,$E0,$F0,$F8,$FC,$FE
span_right_keep      .byte $7F,$3F,$1F,$0F,$07,$03,$01,$00
graphics_quad_long   .byte 0       ; Graphics_FillQuad_Narrow: a wide shape's rows
graphics_quad_sign   .byte 0
graphics_quad_guard  .byte 0
graphics_quad_a_at   .byte 0       ; the corner (2i) each chain's edge starts at
graphics_quad_b_at   .byte 0
graphics_quad_a_step  .word 0
graphics_quad_a_stepx .word 0      ; the step with the extra pixel
graphics_quad_a_bias  .byte 0      ; 255 - the edge's height
graphics_quad_b_step  .word 0
graphics_quad_b_stepx .word 0
graphics_quad_b_bias  .byte 0
.if Flag_Screen_FillQuadMixed
; FillQuadMixed: the fill of rows y & 3 = 0..3; the bits the two colors
; differ in (0 for a plain fill); the mix's row of graphics_quad_mix_masks.
graphics_quad_fills .fill 4
graphics_quad_diff  .byte 0
graphics_quad_mix   .byte 0

; Which double-wide pixels (2-bit pairs) of a byte take the mix color, for
; rows y & 3 = 0..3, by quarters of mix 0..4: an ordered dither, each
; amount's pixels a subset of the next one's, so neighbouring shades blend
; smoothly: every other pixel of every other row, the checkerboard, and
; the checkerboard with the rows in between full. (Patterns along a
; diagonal show as stripes with pixels this wide.)
graphics_quad_mix_masks
    .byte $00, $00, $00, $00
    .byte $CC, $00, $CC, $00
    .byte $CC, $33, $CC, $33
    .byte $CC, $FF, $CC, $FF
    .byte $FF, $FF, $FF, $FF
.endif

; FillQuadMixed only: this row's fill, from zp_gfx_y & 3.
graphics_quad_row_fill .macro
.if Flag_Screen_FillQuadMixed
    lda zp_gfx_y
    and #3
    tax
    lda graphics_quad_fills,x
    sta zp_gfx_span_fill
.endif
.endm

; Sets up a chain's next edge, from the corner at its _at to the next one
; (dir 2 forwards, 6 backwards): crosses flat edges (filling each on the
; row: on a thin shape one can stick out past the row's span between the
; chains), stops the chain on one going up. In: zp_gfx_y = the row the
; chain is on (its corner's y).
graphics_quad_next .macro at, xlow, xhigh, error, rem, end, step, stepx, bias, dir
    lda #4
    sta graphics_quad_guard
Corner:
    ldx \at                            ; x = the corner's (exact, whatever
    lda graphics_quad_x,x              ; the DDA left)
    sta \xlow
    lda graphics_quad_x+1,x
    sta \xhigh
    txa
    clc
    adc #\dir
    and #6
    tax                                ; X = the next corner
    lda graphics_quad_y,x
    sec
    sbc zp_gfx_y
    beq Flat
    bcs Edge
Stop:                                  ; going up, or every edge flat: x stays
    lda #$FF
    sta \end
    lda #0
    sta \rem
    sta \step
    sta \step+1
    sta \stepx
    sta \stepx+1
    rts
Flat:                                  ; the flat edge is on this row: fill it
    stx \at                            ; (the row's own span then joins it)
    lda \xlow
    sta zp_gfx_x_low
    lda \xhigh
    sta zp_gfx_x_high
    lda graphics_quad_x,x
    sta zp_gfx_endx_low
    lda graphics_quad_x+1,x
    sta zp_gfx_endx_high
    jsr Graphics_Quad_Span
    dec graphics_quad_guard
    bne Corner
    beq Stop
Edge:                                  ; A = the edge's height
    stx \at
    sta zp_param1_low
    eor #$FF
    sta \bias
    clc
    adc #1
    sta \error                         ; error 0, biased
    lda graphics_quad_y,x
    sta \end
    lda #0
    sta zp_param1_high
    ldy #0                             ; dx = the next corner's x - x
    sec
    lda graphics_quad_x,x
    sbc \xlow
    sta zp_param2_low
    lda graphics_quad_x+1,x
    sbc \xhigh
    sta zp_param2_high
    bpl +
    jsr Graphics_Quad_NegateParam2
    ldy #$FF
+   sty graphics_quad_sign
    jsr Graphics_Quad_Divide           ; |dx| / height, remainder in A
    sta \rem
    lda graphics_quad_sign
    beq +
    jsr Graphics_Quad_NegateParam2
+   lda zp_param2_low
    sta \step
    lda zp_param2_high
    sta \step+1
    lda graphics_quad_sign             ; + the extra pixel: $0001 or $FFFF
    ora #1
    clc
    adc zp_param2_low
    sta \stepx
    lda graphics_quad_sign
    adc zp_param2_high
    sta \stepx+1
    rts
.endm

; zp_param2 = |dx| / height (zp_param2 / zp_param1), A = the remainder. An
; edge is seldom much flatter than it is high: subtracting a few times is
; quicker than Divide16Core then, which takes over after 16.
Graphics_Quad_Divide:
    lda zp_param2_high
    bne Graphics_Quad_Divide_Long
    tax
    lda zp_param2_low
-   cmp zp_param1_low
    bcc +
    sbc zp_param1_low
    inx
    cpx #16
    bne -
Graphics_Quad_Divide_Long:
    jsr Divide16Core                   ; (zp_param2 is still |dx|)
    lda zp_param0_low
    rts
+   stx zp_param2_low
    rts

; zp_param2 = -zp_param2 (16-bit).
Graphics_Quad_NegateParam2:
    sec
    lda #0
    sbc zp_param2_low
    sta zp_param2_low
    lda #0
    sbc zp_param2_high
    sta zp_param2_high
    rts

Graphics_Quad_NextA:
    #graphics_quad_next graphics_quad_a_at, zp_gfx_quad_a_x_low, zp_gfx_quad_a_x_high, zp_gfx_quad_a_error, zp_gfx_quad_a_rem, zp_gfx_quad_a_end, graphics_quad_a_step, graphics_quad_a_stepx, graphics_quad_a_bias, 2
Graphics_Quad_NextB:
    #graphics_quad_next graphics_quad_b_at, zp_gfx_quad_b_x_low, zp_gfx_quad_b_x_high, zp_gfx_quad_b_error, zp_gfx_quad_b_rem, zp_gfx_quad_b_end, graphics_quad_b_step, graphics_quad_b_stepx, graphics_quad_b_bias, 6

; One chain's next row: x += step, or the step with the extra pixel when the
; error's add carries; then, at the end of its edge, the chain's next edge.
graphics_quad_edge .macro xlow, xhigh, error, rem, end, step, stepx, bias, next
    lda \error
    clc
    adc \rem
    bcc NoExtra
    adc \bias                          ; carry set: + 256 - height
    sta \error
    clc
    lda \xlow
    adc \stepx
    sta \xlow
    lda \xhigh
    adc \stepx+1
    sta \xhigh
    jmp Stepped
NoExtra:
    sta \error                         ; carry still clear
    lda \xlow
    adc \step
    sta \xlow
    lda \xhigh
    adc \step+1
    sta \xhigh
Stepped:
    lda zp_gfx_y
    cmp \end
    bne +
    cmp zp_gfx_endy                    ; not past the bottom corner
    beq +
    jsr \next
+
.endm

; The row loop for a shape with an x of 256 or more.
Graphics_FillQuad_Wide .proc
RowLoop:
    lda zp_gfx_quad_a_x_low            ; the two chains' x, in order
    cmp zp_gfx_quad_b_x_low
    lda zp_gfx_quad_a_x_high
    sbc zp_gfx_quad_b_x_high
    bcs BLeft
    lda zp_gfx_quad_a_x_low
    sta zp_gfx_x_low
    lda zp_gfx_quad_b_x_low
    sta zp_gfx_endx_low
    lda zp_gfx_quad_a_x_high
    sta zp_gfx_x_high
    lda zp_gfx_quad_b_x_high
    sta zp_gfx_endx_high
    jmp Ordered
BLeft:
    lda zp_gfx_quad_b_x_low
    sta zp_gfx_x_low
    lda zp_gfx_quad_a_x_low
    sta zp_gfx_endx_low
    lda zp_gfx_quad_b_x_high
    sta zp_gfx_x_high
    lda zp_gfx_quad_a_x_high
    sta zp_gfx_endx_high
Ordered:
    #graphics_quad_row_fill
    jsr Graphics_SpanEdges
    lda zp_gfx_x_low                   ; the span's first byte: the row + (x & ~7)
    and #$F8
    clc
    adc graphics_quad_row
    sta zp_gfx_ptr_low
    lda graphics_quad_row+1
    adc zp_gfx_x_high
    sta zp_gfx_ptr_high
    jsr Graphics_SpanRow
    lda zp_gfx_y
    cmp zp_gfx_endy
    beq Done
    inc zp_gfx_y

    ; the next row: +1 within a cell, +313 into the next cell row, of which
    ; the inc did 1 (the low byte is 64n + 0..7, never $FF: no carry)
    inc graphics_quad_row
    lda graphics_quad_row
    and #7
    bne RowDone
    lda graphics_quad_row
    clc
    adc #<312
    sta graphics_quad_row
    lda graphics_quad_row+1
    adc #>312
    sta graphics_quad_row+1
RowDone:
    #graphics_quad_edge zp_gfx_quad_a_x_low, zp_gfx_quad_a_x_high, zp_gfx_quad_a_error, zp_gfx_quad_a_rem, zp_gfx_quad_a_end, graphics_quad_a_step, graphics_quad_a_stepx, graphics_quad_a_bias, Graphics_Quad_NextA
    #graphics_quad_edge zp_gfx_quad_b_x_low, zp_gfx_quad_b_x_high, zp_gfx_quad_b_error, zp_gfx_quad_b_rem, zp_gfx_quad_b_end, graphics_quad_b_step, graphics_quad_b_stepx, graphics_quad_b_bias, Graphics_Quad_NextB
    jmp RowLoop
Done:
    rts
.pend

; The same, for a shape with every x under 256: the usual case, and built for
; speed. A row's bytes are then all within 256 of its first one (8 bytes on
; for the next cell), so zp_gfx_ptr stays at x = 0 of the row and Y = x & $F8
; picks the byte. The rows are drawn in runs that end where either chain
; reaches a corner: nothing but the row itself is looked at in between.
;
; A partly covered byte is ((old ^ fill) & keep) ^ fill, keep having the bits
; outside the span set: old where they are 1, fill where they are 0.

; One chain's step to the next row, as graphics_quad_edge (x: 8 bits).
graphics_quad_step8 .macro xlow, error, rem, step, stepx, bias
    lda \error
    clc
    adc \rem
    bcc NoExtra
    adc \bias                          ; carry set: + 256 - height
    sta \error
    clc
    lda \xlow
    adc \stepx
    sta \xlow
    jmp Stepped
NoExtra:
    sta \error                         ; carry still clear
    lda \xlow
    adc \step
    sta \xlow
Stepped:
.endm

Graphics_FillQuad_Narrow .proc
    ldy #0                             ; long: either diagonal 96 or more wide
    ldx #2
-   lda graphics_quad_x,x
    sec
    sbc graphics_quad_x+4,x
    bcs +
    eor #$FF                           ; (one less than the difference)
+   cmp #96
    bcc +
    iny
+   dex
    dex
    bpl -
    sty graphics_quad_long
Run:
    lda graphics_quad_row
    sta zp_gfx_ptr_low
    lda graphics_quad_row+1
    sta zp_gfx_ptr_high
    lda zp_gfx_quad_a_end              ; this run's end: the next corner of
    cmp zp_gfx_quad_b_end              ; either chain, or the bottom one
    bcc +
    lda zp_gfx_quad_b_end
+   cmp zp_gfx_endy
    bcc +
    lda zp_gfx_endy
+   sta zp_gfx_quad_run_end
    sec
    sbc zp_gfx_y
    sta zp_gfx_quad_run_rows           ; at least 1: a chain's end is below y
RowLoop:
.if Flag_Screen_FillQuadMixed
    lda zp_gfx_ptr_low                 ; its low 3 bits are y & 7
    and #3
    tax
    lda graphics_quad_fills,x
    sta zp_gfx_span_fill
.endif
    ldx zp_gfx_quad_a_x_low            ; X = the left x, Y = the right one
    ldy zp_gfx_quad_b_x_low
    cpx zp_gfx_quad_b_x_low
    bcc +
    ldx zp_gfx_quad_b_x_low
    ldy zp_gfx_quad_a_x_low
+   stx zp_gfx_x_low
    sty zp_gfx_endx_low
    tya
    eor zp_gfx_x_low
    and #$F8
    beq OneByte
    lda graphics_quad_long
    bne LongRow

    tya                                ; the last byte
    and #7
    ora graphics_span_tail_ora
    tax
    tya
    and #$F8
    sta zp_gfx_quad_last
    tay
    lda (zp_gfx_ptr_low),y
    eor zp_gfx_span_fill
    and span_right_keep,x
    eor zp_gfx_span_fill
    sta (zp_gfx_ptr_low),y
    lda zp_gfx_x_low                   ; the first byte
    and graphics_span_head_and
    tax
    lda zp_gfx_x_low
    and #$F8
    tay
    lda (zp_gfx_ptr_low),y
    eor zp_gfx_span_fill
    and span_left_keep,x
    eor zp_gfx_span_fill
    sta (zp_gfx_ptr_low),y
    ldx zp_gfx_span_fill               ; those in between
    clc
-   tya
    adc #8                             ; (carry clear: Y is below the last)
    tay
    cpy zp_gfx_quad_last
    bcs RowDone
    txa
    sta (zp_gfx_ptr_low),y
    bcc -
OneByte:
    tya
    and #7
    ora graphics_span_tail_ora
    tay
    lda zp_gfx_x_low
    and graphics_span_head_and
    tax
    lda span_left_keep,x
    ora span_right_keep,y
    sta zp_gfx_mask
    lda zp_gfx_x_low
    and #$F8
    tay
    lda (zp_gfx_ptr_low),y
    eor zp_gfx_span_fill
    and zp_gfx_mask
    eor zp_gfx_span_fill
    sta (zp_gfx_ptr_low),y

RowDone:
    inc zp_gfx_ptr_low                 ; the next row: +1 within a cell, +313
    lda zp_gfx_ptr_low                 ; into the next cell row (the low byte
    and #7                             ; is 64n + 0..7, never $FF: no carry)
    beq NextCellRow
Step:
    #graphics_quad_step8 zp_gfx_quad_a_x_low, zp_gfx_quad_a_error, zp_gfx_quad_a_rem, graphics_quad_a_step, graphics_quad_a_stepx, graphics_quad_a_bias
    #graphics_quad_step8 zp_gfx_quad_b_x_low, zp_gfx_quad_b_error, zp_gfx_quad_b_rem, graphics_quad_b_step, graphics_quad_b_stepx, graphics_quad_b_bias
    dec zp_gfx_quad_run_rows
    beq RunDone
    jmp RowLoop

; A row of a wide shape: Graphics_SpanRow takes longer to set up, but only 8
; cycles for each byte in between, not 22.
LongRow:
    lda zp_gfx_ptr_high
    sta graphics_quad_row+1
    lda zp_gfx_ptr_low
    sta graphics_quad_row
    jsr Graphics_SpanEdges8
    lda zp_gfx_x_low
    and #$F8
    clc
    adc zp_gfx_ptr_low
    sta zp_gfx_ptr_low
    bcc +
    inc zp_gfx_ptr_high
+   jsr Graphics_SpanRow
    lda graphics_quad_row
    sta zp_gfx_ptr_low
    lda graphics_quad_row+1
    sta zp_gfx_ptr_high
    jmp RowDone

NextCellRow:
    lda zp_gfx_ptr_low
    clc
    adc #<312
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc #>312
    sta zp_gfx_ptr_high
    jmp Step

RunDone:
    lda zp_gfx_quad_run_end
    beq Done                           ; that was the bottom row
    sta zp_gfx_y
    cmp zp_gfx_endy
    beq BottomRow
    ldx zp_gfx_ptr_low                 ; (a flat edge fills its row from it)
    stx graphics_quad_row
    ldx zp_gfx_ptr_high
    stx graphics_quad_row+1
    cmp zp_gfx_quad_a_end
    bne +
    jsr Graphics_Quad_NextA
+   lda zp_gfx_y
    cmp zp_gfx_quad_b_end
    bne +
    jsr Graphics_Quad_NextB
+   jmp Run
BottomRow:
    lda #0                             ; a run of its own (no end is row 0:
    sta zp_gfx_quad_run_end            ; every run ends below the top row)
    inc zp_gfx_quad_run_rows           ; 0 -> 1
    jmp RowLoop
Done:
    rts
.pend

Graphics_FillQuad_Core:
    lda graphics_quad_x+1
    ora graphics_quad_x+3
    ora graphics_quad_x+5
    ora graphics_quad_x+7
    sta graphics_quad_wide

    ldx #0                             ; the top corner (the first with the
    lda graphics_quad_y                ; smallest y) and the bottom row
    sta zp_gfx_y
    sta zp_gfx_endy
    ldy #2
-   lda graphics_quad_y,y
    cmp zp_gfx_y
    bcs +
    sta zp_gfx_y
    tya
    tax
    lda graphics_quad_y,y
+   cmp zp_gfx_endy
    bcc +
    sta zp_gfx_endy
+   iny
    iny
    cpy #8
    bne -
    stx graphics_quad_a_at
    stx graphics_quad_b_at

    jsr Graphics_SpanFillSetup
.if Flag_Screen_FillQuadMixed
    ; Each row's fill: the first color's, with the mix's pixels switched
    ; to the mix color (fill ^ (fill ^ mix) & mask).
    ldx #3
-   txa
    ora graphics_quad_mix
    tay
    lda graphics_quad_mix_masks,y
    and graphics_quad_diff
    eor zp_gfx_span_fill
    sta graphics_quad_fills,x
    dex
    bpl -
.endif
    lda zp_gfx_y                       ; the top row's address at x = 0
    lsr
    lsr
    lsr
    tax
    lda zp_gfx_y
    and #7
    ora bitmap_cellrow_low,x
    sta graphics_quad_row
    lda bitmap_cellrow_high,x
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta graphics_quad_row+1

    lda zp_gfx_y
    cmp zp_gfx_endy
    beq Graphics_FillQuad_Flat
    jsr Graphics_Quad_NextA
    jsr Graphics_Quad_NextB
    lda graphics_quad_wide
    bne +
    jmp Graphics_FillQuad_Narrow
+   jmp Graphics_FillQuad_Wide

; No height: one row, from the smallest x to the largest.
Graphics_FillQuad_Flat:
    lda #$FF
    sta zp_gfx_x_low
    sta zp_gfx_x_high
    lda #0
    sta zp_gfx_endx_low
    sta zp_gfx_endx_high
    ldy #0
-   lda graphics_quad_x,y
    cmp zp_gfx_x_low
    lda graphics_quad_x+1,y
    sbc zp_gfx_x_high
    bcs +
    lda graphics_quad_x,y
    sta zp_gfx_x_low
    lda graphics_quad_x+1,y
    sta zp_gfx_x_high
+   lda graphics_quad_x,y
    cmp zp_gfx_endx_low
    lda graphics_quad_x+1,y
    sbc zp_gfx_endx_high
    bcc +
    lda graphics_quad_x,y
    sta zp_gfx_endx_low
    lda graphics_quad_x+1,y
    sta zp_gfx_endx_high
+   iny
    iny
    cpy #8
    bne -
    jmp Graphics_Quad_Fill

; Fills zp_gfx_x .. zp_gfx_endx (either order, 16-bit) on the row at
; graphics_quad_row. Destroys A, X, Y and the span scratch.
Graphics_Quad_Span:
    lda zp_gfx_endx_low
    cmp zp_gfx_x_low
    lda zp_gfx_endx_high
    sbc zp_gfx_x_high
    bcs Graphics_Quad_Fill
    ldx zp_gfx_x_low
    lda zp_gfx_endx_low
    sta zp_gfx_x_low
    stx zp_gfx_endx_low
    ldx zp_gfx_x_high
    lda zp_gfx_endx_high
    sta zp_gfx_x_high
    stx zp_gfx_endx_high
Graphics_Quad_Fill:
    #graphics_quad_row_fill
    jsr Graphics_SpanEdges
    lda zp_gfx_x_low
    and #$F8
    clc
    adc graphics_quad_row
    sta zp_gfx_ptr_low
    lda graphics_quad_row+1
    adc zp_gfx_x_high
    sta zp_gfx_ptr_high
    jmp Graphics_SpanRow

Screen_FillQuad:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
.if Flag_Screen_FillQuadMixed
    lda #0
    sta graphics_quad_diff
.endif
Screen_FillQuad_Corners:
    #stack_pull_int16 graphics_quad_y+6
    #stack_pull_int16 graphics_quad_x+6
    #stack_pull_int16 graphics_quad_y+4
    #stack_pull_int16 graphics_quad_x+4
    #stack_pull_int16 graphics_quad_y+2
    #stack_pull_int16 graphics_quad_x+2
    #stack_pull_int16 graphics_quad_y
    #stack_pull_int16 graphics_quad_x
    #gfx_ram_on
    jsr Graphics_FillQuad_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low

; Screen.FillQuadMixed: the same, filled with two multicolor sources mixed
; in a 4x4 ordered dither (mixQuarters 0..4 of the double-wide pixels in the
; mix color), an in-between shade. Hi-res: the first color only.
.if Flag_Screen_FillQuadMixed
Screen_FillQuadMixed:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_a                  ; the quarters: their row of masks
    asl
    asl
    sta graphics_quad_mix
    #stack_pull_int zp_gfx_on          ; (scratch) the mix
    #stack_pull_int zp_gfx_color
    lda #0
    ldx graphics_multicolor_active
    beq +
    ldx zp_gfx_on
    lda mc_fill_pattern,x
    ldx zp_gfx_color
    eor mc_fill_pattern,x
+   sta graphics_quad_diff
    lda #1
    sta zp_gfx_on
    jmp Screen_FillQuad_Corners
.endif
.endif

; ===========================================================================
; Screen.DrawCircle
; ===========================================================================
.if Flag_Screen_DrawCircle

; Standard integer midpoint circle algorithm, 8-way octant symmetry.
; zp_gfx_circle_x/y are the algorithm's own (x,y) offsets from the center
; (x starts at radius and only ever decreases, y starts at 0 and only ever
; increases, until y>x); zp_gfx_circle_d_low/high is the signed 16-bit
; decision variable. zp_gfx_dx_low/zp_gfx_dy (DrawLine's own registers,
; unused here since DrawLine/DrawCircle never run concurrently) double as
; this routine's "offset_a"/"offset_b" scratch for Graphics_Circle_Plot4/
; RowPair below.
;
; In: zp_gfx_cx_low/high, zp_gfx_cy, zp_gfx_radius, zp_gfx_filled,
; zp_gfx_on. Destroys zp_gfx_x_low/high, zp_gfx_y, zp_gfx_endx_low/high
; (outline/filled both route through Graphics_SetPixel_Core/HLine_Core,
; same as every other shape routine in this file).

; zp_gfx_x_low/high = cx + zp_gfx_dx_low (16-bit + zero-extended 8-bit).
Graphics_Circle_AddOffA:
    lda zp_gfx_cx_low
    clc
    adc zp_gfx_dx_low
    sta zp_gfx_x_low
    lda zp_gfx_cx_high
    adc #0
    sta zp_gfx_x_high
    rts

; zp_gfx_x_low/high = cx - zp_gfx_dx_low.
Graphics_Circle_SubOffA:
    lda zp_gfx_cx_low
    sec
    sbc zp_gfx_dx_low
    sta zp_gfx_x_low
    lda zp_gfx_cx_high
    sbc #0
    sta zp_gfx_x_high
    rts

; Plots the 4 points (cx+-offset_a, cy+-offset_b).
Graphics_Circle_Plot4:
    jsr Graphics_Circle_AddOffA
    lda zp_gfx_cy
    clc
    adc zp_gfx_dy
    sta zp_gfx_y
    jsr Graphics_SetPixel_Core        ; (cx+a, cy+b)
    jsr Graphics_Circle_SubOffA
    jsr Graphics_SetPixel_Core        ; (cx-a, cy+b)
    lda zp_gfx_cy
    sec
    sbc zp_gfx_dy
    sta zp_gfx_y
    jsr Graphics_SetPixel_Core        ; (cx-a, cy-b)
    jsr Graphics_Circle_AddOffA
    jsr Graphics_SetPixel_Core        ; (cx+a, cy-b)
    rts

; Fills the 2 rows y=cy+-offset_b, each spanning x=[cx-offset_a, cx+offset_a].
Graphics_Circle_RowPair:
    jsr Graphics_Circle_AddOffA
    lda zp_gfx_x_low
    sta zp_gfx_endx_low
    lda zp_gfx_x_high
    sta zp_gfx_endx_high
    jsr Graphics_Circle_SubOffA
    lda zp_gfx_cy
    clc
    adc zp_gfx_dy
    sta zp_gfx_y
    jsr Graphics_HLine_Core           ; row cy+b (HLine advances x, so recompute below)
    jsr Graphics_Circle_SubOffA
    lda zp_gfx_cy
    sec
    sbc zp_gfx_dy
    sta zp_gfx_y
    jsr Graphics_HLine_Core           ; row cy-b
    rts

; One step of the midpoint algorithm: y++, and x-- when d >= 0, d updated.
; Out: C set when the octant is done (radius 0: x would go below 0), X = 1
; when x stepped, 0 when not. Uses zp_gfx_dx_low/zp_gfx_dy as scratch.
Graphics_Circle_Advance:
    inc zp_gfx_circle_y
    ldx #0
    lda zp_gfx_circle_d_high
    bmi Graphics_Circle_Advance_DNeg

    ; d>=0: x--, delta = 2*(y-x)+1. Unlike the d<0 branch, (y-x) is NOT
    ; guaranteed non-negative here -- x is still close to radius early in
    ; the octant, well above y -- so this must sign-extend the 8-bit
    ; subtraction result into a real signed 16-bit value (standard 6502
    ; idiom: "lda #0 / sbc #0" turns the SBC's borrow/no-borrow into a
    ; $00/$ff high byte), not zero-extend it like the d<0 case below does.
    lda zp_gfx_circle_x                ; radius 0: x would wrap below 0
    beq Graphics_Circle_Advance_Stop
    dec zp_gfx_circle_x
    inx
    sec
    lda zp_gfx_circle_y
    sbc zp_gfx_circle_x
    sta zp_gfx_dx_low
    lda #0
    sbc #0
    sta zp_gfx_dy
    jmp Graphics_Circle_Advance_Delta

Graphics_Circle_Advance_DNeg:
    lda zp_gfx_circle_y                ; d<0: delta = 2*y+1 (y is always >=0)
    sta zp_gfx_dx_low
    lda #0
    sta zp_gfx_dy

Graphics_Circle_Advance_Delta:
    ; (zp_gfx_dx_low, zp_gfx_dy) = pre-value*2+1, 16-bit
    asl zp_gfx_dx_low
    rol zp_gfx_dy
    lda zp_gfx_dx_low
    clc
    adc #1
    sta zp_gfx_dx_low
    lda zp_gfx_dy
    adc #0
    sta zp_gfx_dy
    clc                                 ; d += delta (signed 16-bit add)
    lda zp_gfx_circle_d_low
    adc zp_gfx_dx_low
    sta zp_gfx_circle_d_low
    lda zp_gfx_circle_d_high
    adc zp_gfx_dy
    sta zp_gfx_circle_d_high
    clc
    rts
Graphics_Circle_Advance_Stop:
    sec
    rts

; ---------------------------------------------------------------------------
; Hi-res outline drawn "on" (the common case): instead of working out each
; of the 8 points' byte address from scratch (Graphics_SetPixel_Core), it
; keeps the 4 rows' addresses (cy+-y, cy+-x) and the 4 columns' byte
; offsets and bit masks (cx+-x, cx+-y), and moves each by one pixel when its
; y or x steps. Slots, 2 bytes apart: rows 0 = cy+y, 2 = cy-y, 4 = cy+x,
; 6 = cy-x; columns 0 = cx+x, 2 = cx-x, 4 = cx+y, 6 = cx-y. A row address
; is the bitmap byte of the row's column 0 (its low byte is 64n + row&7, so
; stepping within a cell never carries); a column is x & $F8 (low) and x's
; high byte, its mask in graphics_circ_mask at the same slot.
graphics_circ_row  .fill 8
graphics_circ_col  .fill 8
graphics_circ_mask .fill 8

; Row slot X = the address of row A.
Graphics_Circle_SetRow:
    pha
    lsr
    lsr
    lsr
    tay
    pla
    and #7
    ora bitmap_cellrow_low,y
    sta graphics_circ_row,x
    lda bitmap_cellrow_high,y
.if GRAPHICS_DOUBLE_BUFFER
    clc
    adc graphics_draw_delta
.endif
    sta graphics_circ_row+1,x
    rts

; Column slot X = column zp_gfx_x_low/high.
Graphics_Circle_SetCol:
    lda zp_gfx_x_low
    and #7
    tay
    lda bitmap_bit_table,y
    sta graphics_circ_mask,x
    lda zp_gfx_x_low
    and #$F8
    sta graphics_circ_col,x
    lda zp_gfx_x_high
    sta graphics_circ_col+1,x
    rts

; Sets the points (cola, row) and (colb, row).
graphics_circle_plot2 .macro row, cola, colb
    lda graphics_circ_row+\row
    sta zp_gfx_ptr_low
    lda graphics_circ_row+\row+1
    clc
    adc graphics_circ_col+\cola+1
    sta zp_gfx_ptr_high
    ldy graphics_circ_col+\cola
    lda (zp_gfx_ptr_low),y
    ora graphics_circ_mask+\cola
    sta (zp_gfx_ptr_low),y
    lda graphics_circ_row+\row+1
    clc
    adc graphics_circ_col+\colb+1
    sta zp_gfx_ptr_high
    ldy graphics_circ_col+\colb
    lda (zp_gfx_ptr_low),y
    ora graphics_circ_mask+\colb
    sta (zp_gfx_ptr_low),y
.endm

; A row slot one pixel row down / up (+312 / -313 across a cell boundary).
graphics_circle_down .macro slot
    inc graphics_circ_row+\slot
    lda graphics_circ_row+\slot
    and #7
    bne +
    lda graphics_circ_row+\slot
    clc
    adc #<312
    sta graphics_circ_row+\slot
    lda graphics_circ_row+\slot+1
    adc #>312
    sta graphics_circ_row+\slot+1
+
.endm

graphics_circle_up .macro slot
    lda graphics_circ_row+\slot
    and #7
    beq +
    dec graphics_circ_row+\slot
    jmp ++
+   lda graphics_circ_row+\slot
    sec
    sbc #<313
    sta graphics_circ_row+\slot
    lda graphics_circ_row+\slot+1
    sbc #>313
    sta graphics_circ_row+\slot+1
+
.endm

; A column slot one pixel right / left (the mask's bit carried round into
; the next byte, 8 bytes on).
graphics_circle_right .macro slot
    lsr graphics_circ_mask+\slot
    bne +
    ror graphics_circ_mask+\slot       ; was $01: the carry makes it $80
    lda graphics_circ_col+\slot
    clc
    adc #8
    sta graphics_circ_col+\slot
    bcc +
    inc graphics_circ_col+\slot+1
+
.endm

graphics_circle_left .macro slot
    asl graphics_circ_mask+\slot
    bne +
    rol graphics_circ_mask+\slot       ; was $80: the carry makes it $01
    lda graphics_circ_col+\slot
    sec
    sbc #8
    sta graphics_circ_col+\slot
    bcs +
    dec graphics_circ_col+\slot+1
+
.endm

Graphics_DrawCircle_Fast:
    lda zp_gfx_cy
    ldx #0
    jsr Graphics_Circle_SetRow
    lda zp_gfx_cy
    ldx #2
    jsr Graphics_Circle_SetRow
    lda zp_gfx_cy
    clc
    adc zp_gfx_radius
    ldx #4
    jsr Graphics_Circle_SetRow
    lda zp_gfx_cy
    sec
    sbc zp_gfx_radius
    ldx #6
    jsr Graphics_Circle_SetRow
    lda zp_gfx_radius
    sta zp_gfx_dx_low
    jsr Graphics_Circle_AddOffA
    ldx #0
    jsr Graphics_Circle_SetCol
    jsr Graphics_Circle_SubOffA
    ldx #2
    jsr Graphics_Circle_SetCol
    lda zp_gfx_cx_low
    sta zp_gfx_x_low
    lda zp_gfx_cx_high
    sta zp_gfx_x_high
    ldx #4
    jsr Graphics_Circle_SetCol
    ldx #6
    jsr Graphics_Circle_SetCol
Graphics_DrawCircle_Fast_Loop:
    lda zp_gfx_circle_x                ; loop while y<=x
    cmp zp_gfx_circle_y
    bcs +
    rts
+
    #graphics_circle_plot2 0, 0, 2
    #graphics_circle_plot2 2, 0, 2
    #graphics_circle_plot2 4, 4, 6
    #graphics_circle_plot2 6, 4, 6
    jsr Graphics_Circle_Advance
    bcc +
    rts
+
    #graphics_circle_down 0             ; (these use A only: X still says
                                        ; whether x stepped)
    #graphics_circle_up 2
    #graphics_circle_right 4
    #graphics_circle_left 6
    txa
    bne +
    jmp Graphics_DrawCircle_Fast_Loop
+
    #graphics_circle_up 4
    #graphics_circle_down 6
    #graphics_circle_left 0
    #graphics_circle_right 2
    jmp Graphics_DrawCircle_Fast_Loop

Graphics_DrawCircle_Core:
    lda zp_gfx_radius
    sta zp_gfx_circle_x
    lda #0
    sta zp_gfx_circle_y
    sec                                ; d = 1 - radius (signed 16-bit)
    lda #1
    sbc zp_gfx_radius
    sta zp_gfx_circle_d_low
    lda #0
    sbc #0
    sta zp_gfx_circle_d_high
    lda zp_gfx_filled                  ; a hi-res outline drawn "on": the fast path
    ora graphics_multicolor_active
    bne Graphics_DrawCircle_Loop
    lda zp_gfx_on
    beq Graphics_DrawCircle_Loop
    jmp Graphics_DrawCircle_Fast
Graphics_DrawCircle_Loop:
    lda zp_gfx_circle_y                ; loop while y<=x (x>=y)
    cmp zp_gfx_circle_x
    beq Graphics_DrawCircle_Plot
    bcc Graphics_DrawCircle_Plot
    jmp Graphics_DrawCircle_Done
Graphics_DrawCircle_Plot:
    lda zp_gfx_filled
    beq Graphics_DrawCircle_Outline
    lda zp_gfx_circle_x
    sta zp_gfx_dx_low
    lda zp_gfx_circle_y
    sta zp_gfx_dy
    jsr Graphics_Circle_RowPair
    ; The second pair of rows (cy+-x, spanning cx+-y) only needs drawing when
    ; it is the widest span those rows will get: while x stays the same, every
    ; following y widens it (the spans are nested), so it is skipped unless x
    ; is about to step (d >= 0) or this is the last iteration (y >= x, since
    ; d < 0 keeps x).
    lda zp_gfx_circle_d_high
    bpl Graphics_DrawCircle_SecondPair
    lda zp_gfx_circle_y
    cmp zp_gfx_circle_x
    bcc Graphics_DrawCircle_Step
Graphics_DrawCircle_SecondPair:
    lda zp_gfx_circle_y
    sta zp_gfx_dx_low
    lda zp_gfx_circle_x
    sta zp_gfx_dy
    jsr Graphics_Circle_RowPair
    jmp Graphics_DrawCircle_Step
Graphics_DrawCircle_Outline:
    lda zp_gfx_circle_x
    sta zp_gfx_dx_low
    lda zp_gfx_circle_y
    sta zp_gfx_dy
    jsr Graphics_Circle_Plot4
    lda zp_gfx_circle_y
    sta zp_gfx_dx_low
    lda zp_gfx_circle_x
    sta zp_gfx_dy
    jsr Graphics_Circle_Plot4
Graphics_DrawCircle_Step:
    jsr Graphics_Circle_Advance
    bcs Graphics_DrawCircle_Done
    jmp Graphics_DrawCircle_Loop
Graphics_DrawCircle_Done:
    rts

Screen_DrawCircle:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int zp_gfx_on
    #stack_pull_int zp_gfx_filled
    ; radius and cy are pulled into DrawLine's scratch bytes, not their own
    ; final homes: #stack_pull_int16's implicit "address+1" write would
    ; otherwise land on the NEXT gfx_circle_* byte -- radius/cy sit
    ; back-to-back in the zp map ($18/$19), unlike DrawLine's x/y, which
    ; each have a dedicated spare "_high" neighbor set aside for exactly
    ; this. Copied into their real homes below, after every pull is done.
    #stack_pull_int16 zp_gfx_dx_low    ; radius -> scratch (dx_high discarded)
    #stack_pull_int16 zp_gfx_dy        ; cy -> scratch (dy_high discarded)
    #stack_pull_int16 zp_gfx_cx_low
    lda zp_gfx_dx_low
    sta zp_gfx_radius
    lda zp_gfx_dy
    sta zp_gfx_cy
    #gfx_ram_on
    jsr Graphics_DrawCircle_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Screen.DrawBitmap -- decompresses+blits a cell-aligned stencil
; bitmap (see RawBitmapAttribute/Compiler/AasFile.cs/ILRawAssemblyPass).
; One shared routine serves every bitmap in a program; each bitmap's own
; width/row-jump/byte-count live in its own 6-byte data header (see
; ILRawAssemblyPass.WriteBitmap), not baked into generated code, so this
; costs nothing per bitmap beyond its own compressed data.
; ===========================================================================
.if Flag_Screen_DrawBitmap

; In: zp_gfx_color = BitmapColorSource.
; Out: zp_bmp_pattern = the fill pattern for "on" stencil bits -- $FF
; under hi-res (any set bit always means "paint," matching
; Graphics_SpanSetup's own hi-res fill=$FF convention: there's no "which
; color" choice outside multicolor), or mc_fill_pattern[colorSource] under
; multicolor (the SAME table Graphics_SpanSetup/Graphics_SetPixel_Core_MC
; already use). Computed ONCE per DrawBitmap call, not once per byte.
; Destroys A, X.
Bitmap_ComputePattern:
    lda graphics_multicolor_active
    bne Bitmap_ComputePattern_MC
    lda #$FF
    sta zp_bmp_pattern
    rts
Bitmap_ComputePattern_MC:
    ldx zp_gfx_color
    lda mc_fill_pattern,x
    sta zp_bmp_pattern
    rts

; Decompresses+blits one bitmap. In: zp_bmp_src_low/high = pointer to the
; bitmap's own 6-byte header (.word bandBytes, rowJump, totalBytes -- see
; WriteBitmap), zp_gfx_ptr_low/high = target bitmap address of the
; stencil's top-left byte (Graphics_ComputePixelPointer's result --
; caller's X/Y are both multiples of 8, so this is already exactly right),
; zp_bmp_pattern set by Bitmap_ComputePattern above. Writes straight
; to the final bitmap, no scratch buffer. Destroys A, X, Y and every
; zp_bmp_* byte.
Bitmap_Blit_Core:
    ldy #0
    lda (zp_bmp_src_low),y
    sta zp_bmp_bandBytes_low
    sta zp_bmp_band_remaining_low
    iny
    lda (zp_bmp_src_low),y
    sta zp_bmp_bandBytes_high
    sta zp_bmp_band_remaining_high
    iny
    lda (zp_bmp_src_low),y
    sta zp_bmp_jump_low
    iny
    lda (zp_bmp_src_low),y
    sta zp_bmp_jump_high
    iny
    lda (zp_bmp_src_low),y
    sta zp_bmp_bytesLeft_low
    iny
    lda (zp_bmp_src_low),y
    sta zp_bmp_bytesLeft_high
    lda zp_bmp_src_low            ; skip the 6-byte header
    clc
    adc #6
    sta zp_bmp_src_low
    bcc Bitmap_Blit_Core_Loop
    inc zp_bmp_src_high

Bitmap_Blit_Core_Loop:
    ldy #0
    lda (zp_bmp_src_low),y        ; control byte
    bmi Bitmap_Blit_Core_Repeat ; test its sign bit BEFORE advancing the
                                     ; pointer below -- Bitmap_AdvanceSrc's
                                     ; own inc/bne clobber N/Z, so checking
                                     ; AFTER calling it tests the advanced
                                     ; pointer's own flags, not the control
                                     ; byte's (confirmed via a SimpleEmulator
                                     ; register trace: A correctly held $86
                                     ; -- bit 7 set -- right before the old
                                     ; jsr/bmi order, yet bmi didn't branch).
    jsr Bitmap_AdvanceSrc        ; A (the control byte) survives this --
                                     ; AdvanceSrc only touches the src
                                     ; pointer and flags, never A.

    tax                             ; literal run: control+1 distinct bytes
    inx
Bitmap_Blit_Core_LiteralLoop:
    ldy #0
    lda (zp_bmp_src_low),y
    jsr Bitmap_AdvanceSrc
    jsr Bitmap_WriteMaskByte
    dex
    bne Bitmap_Blit_Core_LiteralLoop
    jmp Bitmap_Blit_Core_Next

Bitmap_Blit_Core_Repeat:        ; (control&$7F)+1 copies of one byte
    jsr Bitmap_AdvanceSrc
    and #$7F
    tax
    inx
    ldy #0
    lda (zp_bmp_src_low),y
    jsr Bitmap_AdvanceSrc
    sta zp_bmp_mask                ; stash the repeated byte -- WriteMaskByte's
                                     ; own first act is "sta zp_bmp_mask" with
                                     ; whatever's in A, so reloading from here
                                     ; each iteration (below) keeps both in sync
Bitmap_Blit_Core_RepeatLoop:
    lda zp_bmp_mask                ; A must hold the mask byte on EVERY call,
                                     ; not just the first -- WriteMaskByte
                                     ; doesn't preserve A across its own return
    jsr Bitmap_WriteMaskByte
    dex
    bne Bitmap_Blit_Core_RepeatLoop

Bitmap_Blit_Core_Next:
    lda zp_bmp_bytesLeft_low
    ora zp_bmp_bytesLeft_high
    bne Bitmap_Blit_Core_Loop
    rts

Bitmap_AdvanceSrc:
    inc zp_bmp_src_low
    bne Bitmap_AdvanceSrc_Done
    inc zp_bmp_src_high
Bitmap_AdvanceSrc_Done:
    rts

; In: A = one decompressed mask byte. Transparent merge -- the same
; technique Graphics_SpanSetup already documents and uses for a partial
; span byte: byte = (byte AND notMask) OR (fill AND mask). Every "off" bit
; is left exactly as it was (whatever's already drawn underneath shows
; through); only "on" bits change, to zp_bmp_pattern. Then advances
; zp_gfx_ptr to the next target byte, jumping by zp_bmp_jump at a
; row-band boundary (crossing from one cell-row-band's cells into the
; next skips over the OTHER cells in that row, which aren't part of this
; bitmap -- see AasFile.ExtractSubRectangle's own comment for why the
; source and target share this same per-row-band layout). Destroys A, Y.
Bitmap_WriteMaskByte:
    ldy #0
    sta zp_bmp_mask
    eor #$FF
    and (zp_gfx_ptr_low),y
    sta zp_bmp_scratch
    lda zp_bmp_mask
    and zp_bmp_pattern
    ora zp_bmp_scratch
    sta (zp_gfx_ptr_low),y

    lda zp_bmp_bytesLeft_low
    bne Bitmap_WriteMaskByte_BL
    dec zp_bmp_bytesLeft_high
Bitmap_WriteMaskByte_BL:
    dec zp_bmp_bytesLeft_low

    ; Always step past the byte just written FIRST -- the row-band jump
    ; below (when this was the band's last byte) is then simply added ON
    ; TOP of that, not used in place of it. (A version that instead added
    ; zp_bmp_jump directly to the just-written byte's own address, without
    ; this +1 first, landed one byte short of the next row-band's start on
    ; every boundary crossing -- confirmed via a SimpleEmulator trace that
    ; dumped the written bitmap bytes and found band 2+ starting one byte
    ; early.)
    inc zp_gfx_ptr_low
    bne Bitmap_WriteMaskByte_NoCarry
    inc zp_gfx_ptr_high
Bitmap_WriteMaskByte_NoCarry:

    lda zp_bmp_band_remaining_low
    bne Bitmap_WriteMaskByte_BR
    dec zp_bmp_band_remaining_high
Bitmap_WriteMaskByte_BR:
    dec zp_bmp_band_remaining_low
    lda zp_bmp_band_remaining_low
    ora zp_bmp_band_remaining_high
    bne Bitmap_WriteMaskByte_Done

    lda zp_bmp_bandBytes_low       ; row-band done: reload the counter...
    sta zp_bmp_band_remaining_low
    lda zp_bmp_bandBytes_high
    sta zp_bmp_band_remaining_high
    lda zp_gfx_ptr_low              ; ...and jump over the rest of this row
    clc
    adc zp_bmp_jump_low
    sta zp_gfx_ptr_low
    lda zp_gfx_ptr_high
    adc zp_bmp_jump_high
    sta zp_gfx_ptr_high

Bitmap_WriteMaskByte_Done:
    rts

Screen_DrawBitmap:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_color
    #stack_pull_int16 zp_bmp_src_low
    #stack_pull_int16 zp_gfx_y
    #stack_pull_int16 zp_gfx_x_low
    #gfx_ram_on
    jsr Graphics_ComputePixelPointer
    jsr Bitmap_ComputePattern
    jsr Bitmap_Blit_Core
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ===========================================================================
; Cell-level operations: Screen.DrawImage / SetCellColors / RemapCellColors
; ===========================================================================
; A "cell" is one 8x8 character position (40 x 25 of them). Everything here
; addresses whole cells; their bitmap bytes, matrix byte and colour RAM byte
; all live at base + (y*40 + x) * (8 or 1), so one cell index serves all
; three.
.if Flag_Screen_DrawImage | Flag_Screen_SetCellColors | Flag_Screen_RemapCellColors | Flag_Screen_RemapCellRects | Flag_Screen_DrawText | Flag_Screen_DrawTiles | Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors

; In: zp_cell_x (0-39), zp_cell_y (0-24). Out: zp_cell_index_low/high =
; y*40 + x. Destroys A.
Cells_ComputeIndex:
    lda #0
    sta zp_cell_index_high
    lda zp_cell_y
    asl
    asl
    asl                           ; y*8 (at most 192)
    sta zp_cell_index_low
    asl
    rol zp_cell_index_high        ; y*16
    asl
    rol zp_cell_index_high        ; y*32
    clc
    adc zp_cell_index_low         ; + y*8 = y*40
    bcc +
    inc zp_cell_index_high
+   clc
    adc zp_cell_x
    sta zp_cell_index_low
    bcc +
    inc zp_cell_index_high
+   rts
.endif

.if Flag_Screen_SetCellColors | Flag_Screen_RemapCellColors | Flag_Screen_RemapCellRects | Flag_Screen_DrawText | (Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors)

; In: zp_cell_x, zp_cell_y. Out: zp_cell_mptr / zp_cell_cptr = the matrix and
; colour RAM addresses of that cell. Destroys A.
Cells_RectSetup:
    jsr Cells_ComputeIndex
    lda zp_cell_index_low
    clc
    adc #<Graphics_ColorMatrix
    sta zp_cell_mptr_low
    lda zp_cell_index_high
    adc #>Graphics_ColorMatrix
    sta zp_cell_mptr_high
    lda zp_cell_index_low
    sta zp_cell_cptr_low          ; colour RAM is at $D800: low byte 0
    lda zp_cell_index_high
    clc
    adc #$d8
    sta zp_cell_cptr_high
    rts
.endif

.if Flag_Screen_SetCellColors | Flag_Screen_RemapCellColors | Flag_Screen_RemapCellRects | (Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors)

; Moves both row pointers one screen row down. Destroys A.
Cells_NextRow:
    lda zp_cell_mptr_low
    clc
    adc #40
    sta zp_cell_mptr_low
    bcc +
    inc zp_cell_mptr_high
+   lda zp_cell_cptr_low
    clc
    adc #40
    sta zp_cell_cptr_low
    bcc +
    inc zp_cell_cptr_high
+   rts
.endif

; ---------------------------------------------------------------------------
; Screen.SetCellColors(x, y, width, height, matrix, colorRam): fills a cell
; rectangle's matrix bytes and colour RAM bytes. No pixel is touched.
; ---------------------------------------------------------------------------
.if Flag_Screen_SetCellColors
Screen_SetCellColors:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_cell_val_c
    #stack_pull_int zp_cell_val_m
    #stack_pull_int zp_cell_h
    #stack_pull_int zp_cell_w
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    lda zp_cell_w
    beq Screen_SetCellColors_Done
    lda zp_cell_h
    beq Screen_SetCellColors_Done
    jsr Cells_RectSetup
Screen_SetCellColors_Row:
    ldy zp_cell_w
    dey
Screen_SetCellColors_Cell:
    lda zp_cell_val_m
    sta (zp_cell_mptr_low),y
    lda zp_cell_val_c
    sta (zp_cell_cptr_low),y
    dey
    bpl Screen_SetCellColors_Cell
    jsr Cells_NextRow
    dec zp_cell_h
    bne Screen_SetCellColors_Row
Screen_SetCellColors_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.RemapCellColors(x, y, width, height, table): replaces every colour
; of a cell rectangle (both nibbles of the matrix byte, and the colour RAM
; nibble) by table[colour]. table is the address of 16 bytes, each 0-15. The
; address is patched into the three lookups below (program code is RAM),
; which leaves X free to index the table and Y to walk the row.
; ---------------------------------------------------------------------------
.if Flag_Screen_RemapCellColors | Flag_Screen_RemapCellRects
; In: the table address in A (low) / X (high). Points the three lookups at it.
Cells_RemapTable:
    sta Cells_Remap_T1+1
    sta Cells_Remap_T2+1
    sta Cells_Remap_T3+1
    stx Cells_Remap_T1+2
    stx Cells_Remap_T2+2
    stx Cells_Remap_T3+2
    rts

; In: zp_cell_x/y/w/h, the table set by Cells_RemapTable. Recolours the
; rectangle; an empty one is skipped.
Cells_Remap:
    lda zp_cell_w
    beq Cells_Remap_Done
    lda zp_cell_h
    beq Cells_Remap_Done
    jsr Cells_RectSetup
Cells_Remap_Row:
    ldy zp_cell_w
    dey
Cells_Remap_Cell:
    lda (zp_cell_mptr_low),y
    pha
    and #$0f
    tax
Cells_Remap_T1:
    lda $ffff,x
    and #$0f
    sta zp_cell_tmp
    pla
    lsr
    lsr
    lsr
    lsr
    tax
Cells_Remap_T2:
    lda $ffff,x
    asl
    asl
    asl
    asl
    ora zp_cell_tmp
    sta (zp_cell_mptr_low),y
    lda (zp_cell_cptr_low),y      ; colour RAM: only the low nibble is real
    and #$0f
    tax
Cells_Remap_T3:
    lda $ffff,x
    sta (zp_cell_cptr_low),y
    dey
    bpl Cells_Remap_Cell
    jsr Cells_NextRow
    dec zp_cell_h
    bne Cells_Remap_Row
Cells_Remap_Done:
    rts
.endif

.if Flag_Screen_RemapCellColors
Screen_RemapCellColors:
    #stack_save_return_adress zp_tmp1_low
    pla                           ; table
    tay
    pla
    tax
    tya
    jsr Cells_RemapTable
    #stack_pull_int zp_cell_h
    #stack_pull_int zp_cell_w
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    jsr Cells_Remap
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.RemapCellRects(rects, table): RemapCellColors over a list of
; rectangles: rects = a count, then column, row, width, height per rectangle.
; ---------------------------------------------------------------------------
.if Flag_Screen_RemapCellRects
Screen_RemapCellRects:
    #stack_save_return_adress zp_tmp1_low
    pla                           ; table
    tay
    pla
    tax
    tya
    jsr Cells_RemapTable
    #stack_pull_pointer zp_param4_low
    ldy #0
    lda (zp_param4_low),y
    beq Screen_RemapCellRects_Done
    sta Screen_RemapCellRects_Count
Screen_RemapCellRects_Next:
    ldy #1
    lda (zp_param4_low),y
    sta zp_cell_x
    iny
    lda (zp_param4_low),y
    sta zp_cell_y
    iny
    lda (zp_param4_low),y
    sta zp_cell_w
    iny
    lda (zp_param4_low),y
    sta zp_cell_h
    jsr Cells_Remap
    lda zp_param4_low
    clc
    adc #4
    sta zp_param4_low
    bcc +
    inc zp_param4_low+1
+   dec Screen_RemapCellRects_Count
    bne Screen_RemapCellRects_Next
Screen_RemapCellRects_Done:
    #stack_return_to_saved_address zp_tmp1_low
Screen_RemapCellRects_Count .byte 0
.endif

; ---------------------------------------------------------------------------
; Screen.MirrorCells(x, y, width, height): copies the left half of a cell
; rectangle onto its right half, mirrored -- pixels and colours -- so a
; symmetric picture needs only its left half stored. Pixels are reversed as
; multicolour pixel pairs or as hi-res bits, whichever mode Screen.
; SetScreenMode last set. The middle column of an odd width is left alone.
; Screen.MirrorCellColors(x, y, width, height) is the same without the
; pixels: only the matrix and colour RAM bytes are copied.
; ---------------------------------------------------------------------------
.if Flag_Screen_MirrorCells | Flag_Screen_MirrorCellColors
.cerror (<Graphics_Bitmap) != 0, "Graphics_Bitmap must be page aligned"
zp_mir_base_low  = zp_cell_index_low   ; $06  bitmap address of the row's first cell
zp_mir_base_high = zp_cell_index_high  ; $07
zp_mir_span_low  = zp_cell_x           ; $08  (width - 1) * 8: first cell -> last cell
zp_mir_span_high = zp_cell_y           ; $09
zp_mir_src_low   = zp_cell_val_m       ; $0E  cell being read (walks right)
zp_mir_src_high  = zp_cell_val_c       ; $0F
zp_mir_dst_low   = zp_gfx_sx           ; $12  cell being written (walks left)
zp_mir_dst_high  = zp_gfx_sy           ; $13
zp_mir_table     = zp_cell_tmp2        ; $11  0 = hi-res table, 16 = multicolour table
zp_mir_i         = zp_gfx_err_low      ; $14  column within the left half
zp_mir_half      = zp_gfx_err_high     ; $15  width / 2
zp_mir_skip      = zp_gfx_cx_low       ; $16  nonzero: colours only

; A nibble with its pixels in reverse order: four hi-res bits, then two
; multicolour pixel pairs.
Screen_MirrorCells_Table:
    .byte 0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15
    .byte 0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15

.if Flag_Screen_MirrorCellColors
Screen_MirrorCellColors:
    lda #1
    .byte $2c                     ; BIT abs: skips the lda below
.endif
Screen_MirrorCells:
    lda #0
    sta zp_mir_skip
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_cell_h
    #stack_pull_int zp_cell_w
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    lda zp_cell_h
    beq Screen_MirrorCells_Done
    lda zp_cell_w
    lsr
    beq Screen_MirrorCells_Done
    sta zp_mir_half
    jsr Cells_RectSetup
    asl zp_mir_base_low           ; cell index -> bitmap address
    rol zp_mir_base_high
    asl zp_mir_base_low
    rol zp_mir_base_high
    asl zp_mir_base_low
    rol zp_mir_base_high
    lda zp_mir_base_high
    clc
    adc #>Graphics_Bitmap
    sta zp_mir_base_high
    lda #0
    sta zp_mir_span_high
    ldx zp_cell_w
    dex
    txa
    asl
    asl
    rol zp_mir_span_high
    asl
    rol zp_mir_span_high
    sta zp_mir_span_low
    lda #0
    ldx graphics_multicolor_active
    beq +
    lda #16
+   sta zp_mir_table
    #gfx_ram_on                   ; the bitmap is read back
Screen_MirrorCells_Row:
    lda zp_mir_base_low
    sta zp_mir_src_low
    clc
    adc zp_mir_span_low
    sta zp_mir_dst_low
    lda zp_mir_base_high
    sta zp_mir_src_high
    adc zp_mir_span_high
    sta zp_mir_dst_high
    lda #0
    sta zp_mir_i
Screen_MirrorCells_Cell:
    ldy zp_mir_i                  ; colours: column i -> column width-1-i
    lda (zp_cell_mptr_low),y
    pha
    lda (zp_cell_cptr_low),y
    tax
    lda zp_cell_w
    clc
    sbc zp_mir_i
    tay
    txa
    sta (zp_cell_cptr_low),y
    pla
    sta (zp_cell_mptr_low),y
    lda zp_mir_skip
    bne Screen_MirrorCells_NextCell
    ldy #7                        ; pixels: each byte reversed
Screen_MirrorCells_Byte:
    lda (zp_mir_src_low),y
    pha
    and #$0f
    ora zp_mir_table
    tax
    lda Screen_MirrorCells_Table,x
    asl
    asl
    asl
    asl
    sta zp_cell_tmp
    pla
    lsr
    lsr
    lsr
    lsr
    ora zp_mir_table
    tax
    lda Screen_MirrorCells_Table,x
    ora zp_cell_tmp
    sta (zp_mir_dst_low),y
    dey
    bpl Screen_MirrorCells_Byte
    lda zp_mir_src_low
    clc
    adc #8
    sta zp_mir_src_low
    bcc +
    inc zp_mir_src_high
+   lda zp_mir_dst_low
    sec
    sbc #8
    sta zp_mir_dst_low
    bcs +
    dec zp_mir_dst_high
+
Screen_MirrorCells_NextCell:
    inc zp_mir_i
    lda zp_mir_i
    cmp zp_mir_half
    bne Screen_MirrorCells_Cell
    jsr Cells_NextRow
    lda zp_mir_base_low           ; one screen row down: 320 bytes
    clc
    adc #<320
    sta zp_mir_base_low
    lda zp_mir_base_high
    adc #>320
    sta zp_mir_base_high
    dec zp_cell_h
    bne Screen_MirrorCells_Row
    #gfx_ram_off
Screen_MirrorCells_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.SetScrollX(pixels): the VIC's horizontal fine scroll -- the picture
; is shown 0-7 pixels to the right (a screen shake, or the fine part of a
; scroller). While a raster split is on (Screen.SetSplit) only the part above
; the split moves, from the next frame on: the value goes into the $D016 the
; split interrupt writes at the top of every frame.
; ---------------------------------------------------------------------------
.if Flag_Screen_SetScrollX
Screen_SetScrollX:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_on
    lda zp_gfx_on
    and #%00000111
    sta zp_gfx_on
.if Flag_Screen_SetSplit
    lda graphics_split_active
    beq Screen_SetScrollX_Direct
    lda graphics_split_upper
    and #%11111000
    ora zp_gfx_on
    sta graphics_split_upper
    jmp Screen_SetScrollX_Done
Screen_SetScrollX_Direct:
.endif
    lda $d016
    and #%11111000
    ora zp_gfx_on
    sta $d016
Screen_SetScrollX_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.DrawImage(x, y, image): decompresses an image made by
; tools/c64img.py ([assembly: RawImage]) onto the screen, its top-left cell at
; column x, row y. The data is a flags byte (bit 0 bitmap, bit 1 matrix,
; bit 2 colour RAM: which planes follow; bit 3 / 4 / 5: that plane's stream
; is ZX0, else "LZ with skips") and then one compressed stream per plane,
; each decoded straight into its destination. c64img.py writes LZ; the
; compiler re-encodes planes as ZX0 where that is smaller (Compiler/
; ImageZx0.cs) and then sets IMAGE_ZX0, which links Image_Zx_Decode.
; Always draws into buffer 0 (it does not follow Screen.SetDrawBuffer).
;
; Runs with the KERNAL ROM banked out ($01 = $05), so matches can read back
; the bitmap they just wrote. An image under the I/O area ([RawImage(
; UnderIoArea = true)], only compiled in when a program has one) is read with
; all RAM banked in ($01 = $04): it has no colour RAM plane, which would need
; the I/O area (the compiler refuses one).
; ---------------------------------------------------------------------------
.if Flag_Screen_DrawImage
.cerror (<Graphics_Bitmap) != 0, "Graphics_Bitmap must be page aligned"
Screen_DrawImage:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int16 zp_lz_src_low
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    jsr Cells_ComputeIndex
.if GRAPHICS_HIGH && (IO_IMAGE_BYTES > 0)
    ldx #$05                      ; KERNAL out, I/O in
    lda zp_lz_src_high
    and #$f0
    cmp #$d0
    bne +
    dex                           ; $04: the stream is under the I/O area
+   stx $01
.else
    #gfx_ram_on                   ; matches read back what was just written
.endif
    jsr Image_Lz_GetByte
    sta zp_img_flags

    lsr zp_img_flags
    bcc Screen_DrawImage_NoBitmap
    lda zp_cell_index_high        ; destination = Graphics_Bitmap + index*8
    sta zp_lz_dst_high
    lda zp_cell_index_low
    asl
    rol zp_lz_dst_high
    asl
    rol zp_lz_dst_high
    asl
    rol zp_lz_dst_high
    sta zp_lz_dst_low
    lda zp_lz_dst_high
    clc
    adc #>Graphics_Bitmap
    sta zp_lz_dst_high
    jsr Image_DecodePlane
Screen_DrawImage_NoBitmap:

    lsr zp_img_flags
    bcc Screen_DrawImage_NoMatrix
    lda zp_cell_index_low
    clc
    adc #<Graphics_ColorMatrix
    sta zp_lz_dst_low
    lda zp_cell_index_high
    adc #>Graphics_ColorMatrix
    sta zp_lz_dst_high
    jsr Image_DecodePlane
Screen_DrawImage_NoMatrix:

    lsr zp_img_flags
    bcc Screen_DrawImage_Done
    lda zp_cell_index_low         ; colour RAM, $D800. A match reads it back
    sta zp_lz_dst_low             ; with a junk high nibble, which the write
    lda zp_cell_index_high        ; then ignores: only four bits exist per cell.
    clc
    adc #$d8
    sta zp_lz_dst_high
    jsr Image_DecodePlane
Screen_DrawImage_Done:
    #gfx_ram_off
    #stack_return_to_saved_address zp_tmp1_low

.if IMAGE_ZX0
; Decodes the plane whose "present" bit was just shifted out of zp_img_flags:
; its "ZX0" bit (flags bit 3, 4 or 5) is now bit 2.
Image_DecodePlane:
    lda zp_img_flags
    and #4
    bne Image_Zx_Decode
    jmp Image_Lz_Decode

; Decodes one ZX0 stream (format: see Compiler/ImageZx0.cs). In: zp_lz_src
; (stream), zp_lz_dst. Out: zp_lz_src just past the stream. Destroys A, X,
; Y, zp_lz_*, zp_zx_*.
Image_Zx_Decode:
    lda #$80                      ; empty bit buffer: only its end marker
    sta zp_zx_bits
    lda #1                        ; the last offset starts at 1
    sta zp_lz_off_low
    lda #0
    sta zp_lz_off_high
Image_Zx_Literals:
    jsr Image_Zx_Gamma
    lda zp_lz_src_low             ; copy from the stream itself
    sta zp_lz_match_low
    lda zp_lz_src_high
    sta zp_lz_match_high
    jsr Image_Zx_Copy
    lda zp_lz_match_low
    sta zp_lz_src_low
    lda zp_lz_match_high
    sta zp_lz_src_high
    jsr Image_Zx_Bit
    bcs Image_Zx_NewOffset
    jsr Image_Zx_Gamma            ; copy from the last offset
Image_Zx_Match:                   ; copy zp_zx_len bytes from dst - offset
    lda zp_lz_dst_low
    sec
    sbc zp_lz_off_low
    sta zp_lz_match_low
    lda zp_lz_dst_high
    sbc zp_lz_off_high
    sta zp_lz_match_high
    jsr Image_Zx_Copy
    jsr Image_Zx_Bit
    bcc Image_Zx_Literals
Image_Zx_NewOffset:
    jsr Image_Zx_Gamma            ; (offset - 1) / 128 + 1; 256 ends the stream
    lda zp_zx_len_high
    bne Image_Zx_Done
    ldx zp_zx_len_low
    dex
    txa
    lsr
    sta zp_lz_off_high
    lda #0
    ror                           ; bit 7 of (offset - 1)
    sta zp_lz_off_low
    jsr Image_Lz_GetByte          ; ((offset - 1) % 128) * 2 + the length's first bit
    lsr                           ; C = that bit
    ora zp_lz_off_low
    sta zp_lz_off_low
    inc zp_lz_off_low             ; + 1 (inc leaves C alone)
    bne +
    inc zp_lz_off_high
+   jsr Image_Zx_Gamma_C          ; length - 1
    inc zp_zx_len_low
    bne Image_Zx_Match
    inc zp_zx_len_high
    bne Image_Zx_Match            ; always
Image_Zx_Done:
    rts

; Out: zp_zx_len = an Elias gamma value (1, then while the next bit is 0:
; value * 2 + the bit after it). Image_Zx_Gamma_C takes the first bit from C.
; Most of the decoder's time is spent here: the bit reads are in line.
Image_Zx_Gamma:
    #zx_bit
Image_Zx_Gamma_C:
    lda #1
    sta zp_zx_len_low
    lda #0
    sta zp_zx_len_high
    bcs Image_Zx_Gamma_Done
Image_Zx_Gamma_Loop:
    #zx_bit
    rol zp_zx_len_low
    rol zp_zx_len_high
    #zx_bit
    bcc Image_Zx_Gamma_Loop
Image_Zx_Gamma_Done:
    rts

; C = the next bit. A bit byte is fetched when the last one is used up:
; zp_zx_bits holds the bits still to come followed by a 1 end marker.
; Destroys A and Y when it fetches.
zx_bit .macro
    asl zp_zx_bits
    bne +
    jsr Image_Zx_Refill
+
.endm

Image_Zx_Bit:
    #zx_bit
    rts

Image_Zx_Refill:
    jsr Image_Lz_GetByte          ; carry is set: it becomes the end marker
    rol
    sta zp_zx_bits
    rts

; Copies zp_zx_len (1-65535) bytes from (zp_lz_match) to (zp_lz_dst),
; forwards, and advances both pointers past them. Destroys A, X, Y.
Image_Zx_Copy:
    ldy #0
    ldx zp_zx_len_high
    beq Image_Zx_Copy_Tail
-   lda (zp_lz_match_low),y
    sta (zp_lz_dst_low),y
    iny
    bne -
    inc zp_lz_match_high
    inc zp_lz_dst_high
    dex
    bne -
Image_Zx_Copy_Tail:
    ldx zp_zx_len_low
    beq Image_Zx_Copy_Done
-   lda (zp_lz_match_low),y
    sta (zp_lz_dst_low),y
    iny
    dex
    bne -
    tya
    clc
    adc zp_lz_dst_low
    sta zp_lz_dst_low
    bcc +
    inc zp_lz_dst_high
+   tya
    clc
    adc zp_lz_match_low
    sta zp_lz_match_low
    bcc Image_Zx_Copy_Done
    inc zp_lz_match_high
Image_Zx_Copy_Done:
    rts
.else
Image_DecodePlane = Image_Lz_Decode
.endif

; Decodes one stream (format: see tools/c64img.py, "LZ with skips").
;   $00            end
;   $01-$3F        literal run of 1..63 bytes
;   $40-$5F        repeat match: length (t & $1F) + 2, offset as last time
;   $60-$7F nn     skip: destination += (t & $1F) * 256 + nn
;   $80-$BF nn     match: length (t & $3F) + 2, offset nn + 1
;   $C0-$FF lo hi  match: length (t & $3F) + 3, offset hi:lo
; A match copies from (destination - offset) forwards, a byte at a time, so
; it may overlap what it is writing. In: zp_lz_src (stream), zp_lz_dst.
; Out: zp_lz_src just past the end token. Destroys A, X, Y, zp_lz_*.
Image_Lz_Decode:
Image_Lz_Next:
    jsr Image_Lz_GetByte          ; A = token, Y = 0, N/Z from A
    bmi Image_Lz_Match
    beq Image_Lz_Done
    cmp #$40
    bcc Image_Lz_Literal
    cmp #$60
    bcs Image_Lz_Skip
    and #$1f                      ; repeat match (carry is clear)
    adc #2
    bne Image_Lz_Copy             ; always
Image_Lz_Literal:
    tax
Image_Lz_Literal_Loop:
    lda (zp_lz_src_low),y
    sta (zp_lz_dst_low),y
    iny
    dex
    bne Image_Lz_Literal_Loop
    tya
    clc
    adc zp_lz_src_low
    sta zp_lz_src_low
    bcc +
    inc zp_lz_src_high
+   tya
Image_Lz_Advance:                 ; destination += A
    clc
    adc zp_lz_dst_low
    sta zp_lz_dst_low
    bcc Image_Lz_Next
    inc zp_lz_dst_high
    jmp Image_Lz_Next
Image_Lz_Done:
    rts
Image_Lz_Skip:
    and #$1f
    clc
    adc zp_lz_dst_high
    sta zp_lz_dst_high
    jsr Image_Lz_GetByte
    jmp Image_Lz_Advance
Image_Lz_Match:
    cmp #$c0
    bcs Image_Lz_Long
    and #$3f                      ; short: carry is clear
    adc #2
    sta zp_lz_len
    jsr Image_Lz_GetByte
    clc
    adc #1                        ; offset = nn + 1, 256 when it carries
    sta zp_lz_off_low
    lda #0
    rol
    sta zp_lz_off_high
    lda zp_lz_len
    bne Image_Lz_Copy             ; always
Image_Lz_Long:
    and #$3f                      ; long: carry is set, so this adds 3
    adc #2
    sta zp_lz_len
    jsr Image_Lz_GetByte
    sta zp_lz_off_low
    jsr Image_Lz_GetByte
    sta zp_lz_off_high
    lda zp_lz_len
Image_Lz_Copy:                    ; A = length
    sta zp_lz_len
    lda zp_lz_dst_low
    sec
    sbc zp_lz_off_low
    sta zp_lz_match_low
    lda zp_lz_dst_high
    sbc zp_lz_off_high
    sta zp_lz_match_high
    ldy #0
Image_Lz_Copy_Loop:
    lda (zp_lz_match_low),y
    sta (zp_lz_dst_low),y
    iny
    cpy zp_lz_len
    bne Image_Lz_Copy_Loop
    tya
    jmp Image_Lz_Advance

; Out: A = the next stream byte, with N/Z set from it; Y = 0; carry set.
Image_Lz_GetByte:
    ldy #0
    lda (zp_lz_src_low),y
    inc zp_lz_src_low
    bne +
    inc zp_lz_src_high
+   cmp #0
    rts
.endif

; ---------------------------------------------------------------------------
; Screen.DrawText(column, row, text, matrix): writes text into the bitmap
; with the 8x8 font at Graphics_Font, one character per cell, and gives each
; of those cells the colour byte `matrix`. The glyphs are hi-res (one bit per
; pixel: set = matrix high nibble, clear = low nibble), so this is for hi-res
; parts of the screen. Bitmap bytes are only written, never read.
;
; Graphics_Font: 128 characters (screen codes 0-127) of 8 bytes each, in RAM
; at $0800 -- the gap below the program that the BASIC start line no longer
; needs once it has run. Graphics_InitFont fills it from the character ROM at
; startup (called by the entry file); a program may overwrite glyphs with
; its own.
; ---------------------------------------------------------------------------
GRAPHICS_HAS_FONT = Flag_Screen_DrawText | Flag_SpriteCollection_DrawText
.if GRAPHICS_HAS_FONT
Graphics_Font = $0800

zp_text_ptr_low    = zp_gfx_endx_low   ; $0A  the string
zp_text_ptr_high   = zp_gfx_endx_high
zp_text_dst_low    = zp_gfx_endy       ; $0C  bitmap address of the current cell
zp_text_dst_high   = zp_gfx_endy_high
zp_text_glyph_low  = zp_gfx_dx_low     ; $0E  the character's 8 bytes
zp_text_glyph_high = zp_gfx_dx_high
zp_text_matrix     = zp_gfx_dy         ; $10
zp_text_index      = zp_gfx_dy_high    ; $11

; The character ROM is only visible to the CPU in place of the I/O area, so
; interrupts are off while it is banked in ($01 = $02: character ROM and
; KERNAL in, BASIC out).
Graphics_InitFont:
    sei
    lda #$02
    sta $01
    ldx #0
Graphics_InitFont_Loop:
    lda $d000,x
    sta Graphics_Font,x
    lda $d100,x
    sta Graphics_Font+$100,x
    lda $d200,x
    sta Graphics_Font+$200,x
    lda $d300,x
    sta Graphics_Font+$300,x
    inx
    bne Graphics_InitFont_Loop
    lda #$06
    sta $01
    cli
    rts

.if Flag_Screen_DrawText
Screen_DrawText:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_text_matrix
    #stack_pull_pointer zp_text_ptr_low
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    jsr Cells_ComputeIndex
    lda zp_cell_index_low
    clc
    adc #<Graphics_ColorMatrix
    sta zp_cell_mptr_low
    lda zp_cell_index_high
    adc #>Graphics_ColorMatrix
    sta zp_cell_mptr_high
    lda zp_cell_index_high        ; bitmap address = Graphics_Bitmap + index*8
    sta zp_text_dst_high
    lda zp_cell_index_low
    asl
    rol zp_text_dst_high
    asl
    rol zp_text_dst_high
    asl
    rol zp_text_dst_high
    sta zp_text_dst_low
    lda zp_text_dst_high
    clc
    adc #>Graphics_Bitmap
    sta zp_text_dst_high
    lda #0
    sta zp_text_index
Screen_DrawText_Char:
    ldy zp_text_index
    lda (zp_text_ptr_low),y
    beq Screen_DrawText_Done      ; strings end with a 0 byte
    and #$7f
    sta zp_text_glyph_low         ; glyph = Graphics_Font + character*8
    lda #0
    sta zp_text_glyph_high
    asl zp_text_glyph_low
    rol zp_text_glyph_high
    asl zp_text_glyph_low
    rol zp_text_glyph_high
    asl zp_text_glyph_low
    rol zp_text_glyph_high
    lda zp_text_glyph_high
    clc
    adc #>Graphics_Font
    sta zp_text_glyph_high
    lda zp_text_matrix
    sta (zp_cell_mptr_low),y
    ldy #7
Screen_DrawText_Row:
    lda (zp_text_glyph_low),y
    sta (zp_text_dst_low),y
    dey
    bpl Screen_DrawText_Row
    lda zp_text_dst_low
    clc
    adc #8
    sta zp_text_dst_low
    bcc +
    inc zp_text_dst_high
+   inc zp_text_index
    bne Screen_DrawText_Char
Screen_DrawText_Done:
    #stack_return_to_saved_address zp_tmp1_low
.endif

; SpriteCollection.DrawText(data, text): up to 6 characters into the hi-res
; sprite frames at `data` (see C64Lib/Sprites.cs), flipping their pixels.
.if Flag_SpriteCollection_DrawText
.cerror GRAPHICS_HIGH == 0, "Sprites.DrawText needs the high graphics layout: bitmap graphics without double buffering."
SpriteCollection_DrawText:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_text_ptr_low
    #stack_pull_pointer zp_text_dst_low
    ldy #0
SpriteCollection_DrawText_Char:
    sty zp_text_index
    lda (zp_text_ptr_low),y
    beq SpriteCollection_DrawText_Done
    ldx #0                        ; glyph = Graphics_Font + character*8
    stx zp_text_glyph_high
    asl
    asl
    rol zp_text_glyph_high
    asl
    rol zp_text_glyph_high
    sta zp_text_glyph_low
    lda zp_text_glyph_high
    ora #>Graphics_Font
    sta zp_text_glyph_high
    lda sprite_text_column,y      ; X = its first byte: 0, 1, 2, 64, 65, 66
    tax
    ldy #0
SpriteCollection_DrawText_Row:
    lda (zp_text_glyph_low),y
    sty zp_text_matrix
    pha
    txa
    tay
    pla
    eor (zp_text_dst_low),y
    sta (zp_text_dst_low),y
    inx
    inx
    inx
    ldy zp_text_matrix
    iny
    cpy #8
    bne SpriteCollection_DrawText_Row
    ldy zp_text_index
    iny
    cpy #6
    bne SpriteCollection_DrawText_Char
SpriteCollection_DrawText_Done:
    #stack_return_to_saved_address zp_tmp1_low
sprite_text_column .byte 0, 1, 2, 64, 65, 66
.endif
.endif

; ---------------------------------------------------------------------------
; Screen.DrawFontText(x, row, text, font, matrix) -> x after the text
; Screen.FontTextWidth(text, font) -> width in pixels
;
; Text in a bitmap font made by tools/c64font.py: proportional (each glyph
; its own width, plus the font's letter spacing) or fixed pitch (every glyph
; centred in `advance` pixels). x is in pixels (0-319), row in cells; the
; font is 8 or 16 pixel lines tall (one or two cell rows). Glyph pixels are
; OR-ed into the bitmap, so glyphs may share a byte; nothing is erased.
; Every cell a glyph touches gets the colour byte `matrix` (hi-res: text
; colour << 4 | background), unless matrix is 0: then no colour is written.
; In the text, '`' followed by one character sets the text colour (high
; nibble) to that character's low four bits ('0'-'9' = 0-9, ':' = 10,
; ';' = 11, '<' = 12, '=' = 13, '>' = 14, '?' = 15) and moves x up to the
; next cell boundary, so the two colours never share a cell.
;
; Font layout (c64font.py): lines, advance (0 = proportional), spacing,
; first code, count, .word widths, .word low bytes, .word high bytes of the
; glyph addresses (count entries each, indexed by screen code - first),
; scale (1, or 2: every pixel drawn 2x2, so a 16-line font is 32 lines tall;
; advance is in drawn pixels, spacing in font pixels; +$80 = leading: pixel
; line 0 is drawn blank and line 1 shows the glyph's line 0, dropping its
; line 1 -- one pixel of space above every line, for code set solid).
; A glyph is ceil(width/8) strips of `lines` bytes, left strip first, each
; byte one pixel line (bit 7 = leftmost).
; ---------------------------------------------------------------------------
.if Flag_Screen_DrawFontText | Flag_Screen_FontTextWidth
zp_ft_dst      = $02   ; bitmap address of the strip's cell
zp_ft_dst_high = $03
zp_ft_mat      = $04   ; matrix address of the strip's cell
zp_ft_mat_high = $05
zp_ft_x        = $06   ; pen x (pixels)
zp_ft_x_high   = $07
zp_ft_row      = $08
zp_ft_color    = $09   ; matrix byte (0 = leave colours alone)
zp_ft_text     = $0a
zp_ft_text_high = $0b
zp_ft_glyph    = $0c   ; current strip's bytes
zp_ft_glyph_high = $0d
zp_ft_lines    = $0e
zp_ft_adv      = $0f
zp_ft_spacing  = $10
zp_ft_first    = $11
zp_ft_count    = $12
zp_ft_wptr     = $13   ; widths
zp_ft_wptr_high = $14
zp_ft_lptr     = $15   ; glyph address low bytes
zp_ft_lptr_high = $16
zp_ft_hptr     = $17   ; glyph address high bytes
zp_ft_hptr_high = $18
zp_ft_w        = $19   ; glyph pixels still to draw
zp_ft_shift    = $1a
zp_ft_index    = $1b
zp_ft_tmp      = $1c
zp_ft_right    = $1d
zp_ft_draw     = $1e   ; 0 = only measure
zp_ft_dx       = $1f   ; strip x, low byte (high byte: Font_DxHigh)

; In: the font address in zp_ft_glyph, the text in zp_ft_text, the pen in
; zp_ft_x, zp_ft_draw. Out: zp_ft_x past the text.
Font_Run:
    ldy #0
-   lda (zp_ft_glyph),y           ; header: 5 bytes, then 3 words
    sta zp_ft_lines,y
    iny
    cpy #11
    bne -
    lda (zp_ft_glyph),y           ; scale, leading
    and #$80
    sta Font_Lead
    lda (zp_ft_glyph),y
    and #$7f
    sta Font_Scale
    lda zp_ft_lines
    ldx Font_Scale
    cpx #2
    bne +
    asl zp_ft_spacing
    asl
+   sta Font_OutLines
    lda #0
    sta zp_ft_index
Font_Run_Next:
    ldy zp_ft_index
    lda (zp_ft_text),y
    bne +
    rts
+   inc zp_ft_index
    cmp #$40                      ; '`': colour change
    bne Font_Run_Glyph
    iny
    lda (zp_ft_text),y
    bne +
    rts
+   inc zp_ft_index
    ldx zp_ft_color
    beq +                         ; colours off: only the alignment
    asl
    asl
    asl
    asl
    sta zp_ft_tmp
    txa
    and #$0f
    ora zp_ft_tmp
    sta zp_ft_color
+   lda zp_ft_x
    and #7
    beq Font_Run_Next
    lda zp_ft_x
    ora #7
    clc
    adc #1
    sta zp_ft_x
    bcc Font_Run_Next
    inc zp_ft_x_high
    bcs Font_Run_Next
Font_Run_Glyph:
    sec
    sbc zp_ft_first
    cmp zp_ft_count
    bcs Font_Run_Next             ; not in the font: nothing, no advance
    tay
    lda (zp_ft_wptr),y
    ldx Font_Scale
    cpx #2
    bne +
    asl                           ; drawn width
+   sta zp_ft_w
    lda (zp_ft_lptr),y
    sta zp_ft_glyph
    lda (zp_ft_hptr),y
    sta zp_ft_glyph_high
    lda zp_ft_x                   ; strip x = pen, centred in a fixed pitch
    sta zp_ft_dx
    lda zp_ft_x_high
    sta Font_DxHigh
    lda zp_ft_adv
    beq Font_Run_Prop
    sec
    sbc zp_ft_w
    bcs +                         ; wider than the pitch: from the pen
    lda #0
+   lsr
    clc
    adc zp_ft_dx
    sta zp_ft_dx
    bcc +
    inc Font_DxHigh
+   lda zp_ft_adv
    bne Font_Run_Advance
Font_Run_Prop:
    lda zp_ft_w
    clc
    adc zp_ft_spacing
Font_Run_Advance:
    clc
    adc zp_ft_x
    sta zp_ft_x
    bcc +
    inc zp_ft_x_high
+   lda zp_ft_draw
    beq Font_Run_Next
    lda #0
    sta Font_Half
Font_Run_Strip:
    lda zp_ft_w
    beq Font_Run_Next
    jsr Font_DrawStrip
    lda zp_ft_w                   ; next strip: 8 pixels on, `lines` bytes on
    sec
    sbc #8
    bcs +
    lda #0
+   sta zp_ft_w
    lda zp_ft_dx
    clc
    adc #8
    sta zp_ft_dx
    bcc +
    inc Font_DxHigh
+   lda Font_Scale                ; 2x: each source strip makes two
    cmp #2
    bne +
    lda Font_Half
    eor #1
    sta Font_Half
    bne Font_Run_Strip            ; its right half next
+   lda zp_ft_glyph
    clc
    adc zp_ft_lines
    sta zp_ft_glyph
    bcc Font_Run_Strip
    inc zp_ft_glyph_high
    bcs Font_Run_Strip

; Draws the strip at zp_ft_glyph (zp_ft_lines bytes, at most 8 pixels wide:
; zp_ft_w) with its left edge at pixel zp_ft_dx of cell row zp_ft_row.
Font_DrawStrip:
    lda zp_ft_dx
    and #7
    sta zp_ft_shift
    lda Font_DxHigh             ; column = dx / 8
    lsr
    lda zp_ft_dx
    ror
    lsr
    lsr
    sta zp_ft_tmp
    ldx zp_ft_row                 ; matrix = ColorMatrix + row*40 + column
    lda Font_Row40_Low,x
    clc
    adc zp_ft_tmp
    sta zp_ft_mat
    lda Font_Row40_High,x
    adc #0
    sta zp_ft_mat_high
    lda zp_ft_dx                  ; bitmap = Bitmap + row*320 + (dx & ~7)
    and #$f8
    clc
    adc Font_Row320_Low,x
    sta zp_ft_dst
    lda Font_DxHigh
    adc Font_Row320_High,x
    sta zp_ft_dst_high
    lda #0
    sta Font_Line
Font_DrawStrip_Band:
    lda zp_ft_color               ; colour the cell(s) of this band
    beq ++
    ldy #0
    sta (zp_ft_mat),y
    ldx zp_ft_shift
    beq ++
    pha
    txa
    clc
    adc zp_ft_w
    cmp #9
    pla
    bcc ++                        ; the strip ends inside this cell
    iny
    sta (zp_ft_mat),y
+
+   ldx #8
Font_DrawStrip_Line:
    ldy Font_Line
    lda Font_Scale
    cmp #2
    beq Font_DrawStrip_Double
    lda Font_Lead
    beq ++
    tya                           ; leading: line 0 blank, line 1 = line 0
    beq Font_DrawStrip_Skip
    cmp #1
    bne +
    ldy #0
+
+   lda (zp_ft_glyph),y
    jmp Font_DrawStrip_Byte
; 2x: source line = line / 2, one nibble of it, each bit doubled -- and
; smoothed: where two set pixels touch only at a corner (a staircase), the
; inner corner of the doubled stair is filled with one drawn pixel. An odd
; (lower) drawn line compares the source line with the one below, an even
; (upper) one with the one above; the same two masks serve both:
;   D1 = cur & nb>>x+1 & ~cur>>x+1 & ~nb   -> the right half of pixel x
;   D2 = cur>>x+1 & nb & ~cur & ~nb>>x+1   -> the left half of pixel x+1
; (bit 7 is the leftmost pixel, so "pixel x+1" is the byte shifted left).
Font_DrawStrip_Double:
    tya
    lsr
    sta Font_SrcY
    tay
    lda (zp_ft_glyph),y
    sta Font_Cur
    lda #0
    sta Font_Nb
    lda Font_Line
    and #1
    bne Font_Double_Below
    ldy Font_SrcY                 ; upper half: the line above
    beq Font_Double_Masks
    dey
    jmp Font_Double_Read
Font_Double_Below:
    ldy Font_SrcY                 ; lower half: the line below
    iny
    cpy zp_ft_lines
    bcs Font_Double_Masks
Font_Double_Read:
    lda (zp_ft_glyph),y
    sta Font_Nb
Font_Double_Masks:
    lda Font_Cur
    asl
    sta Font_Rc
    lda Font_Nb
    asl
    sta Font_Rn
    lda Font_Rc                   ; D1
    ora Font_Nb
    eor #$ff
    and Font_Cur
    and Font_Rn
    sta Font_D1
    lda Font_Cur                  ; D2, moved onto pixel x+1
    ora Font_Rn
    eor #$ff
    and Font_Rc
    and Font_Nb
    lsr
    sta Font_D2
    lda Font_Cur
    jsr Font_Nibble
    lda Font_Double,y
    sta Font_Out
    lda Font_D1
    jsr Font_Nibble
    lda Font_RightHalves,y
    ora Font_Out
    sta Font_Out
    lda Font_D2
    jsr Font_Nibble
    lda Font_LeftHalves,y
    ora Font_Out
Font_DrawStrip_Byte:
    beq Font_DrawStrip_Skip       ; an empty line changes nothing
    ldy #0
    sty zp_ft_right
    ldy zp_ft_shift
    beq +
-   lsr
    ror zp_ft_right
    dey
    bne -
+   sta zp_ft_tmp
    lda Font_Line
    and #7
    tay
    lda zp_ft_tmp
    ora (zp_ft_dst),y
    sta (zp_ft_dst),y
    lda zp_ft_right
    beq Font_DrawStrip_Skip
    tya
    ora #8
    tay
    lda zp_ft_right
    ora (zp_ft_dst),y
    sta (zp_ft_dst),y
Font_DrawStrip_Skip:
    inc Font_Line
    dex
    bne Font_DrawStrip_Line
    lda Font_Line
    cmp Font_OutLines
    bcs Font_DrawStrip_Done
    lda zp_ft_dst                 ; second band: one cell row down
    clc
    adc #<320
    sta zp_ft_dst
    lda zp_ft_dst_high
    adc #>320
    sta zp_ft_dst_high
    lda zp_ft_mat
    clc
    adc #40
    sta zp_ft_mat
    bcc Font_DrawStrip_Band
    inc zp_ft_mat_high
    bcs Font_DrawStrip_Band
Font_DrawStrip_Done:
    rts

; Y = the nibble of A this half of a 2x strip draws.
Font_Nibble:
    ldy Font_Half
    bne +
    lsr
    lsr
    lsr
    lsr
+   and #$0f
    tay
    rts

Font_Line   .byte 0             ; pixel line of the strip (0 to lines-1)
Font_DxHigh .byte 0
Font_Scale  .byte 1
Font_Lead   .byte 0             ; $80: leading (see the font layout)
Font_OutLines .byte 8
Font_Half   .byte 0             ; 2x: 0 = the strip's left nibble, 1 = right
Font_Double .byte $00,$03,$0c,$0f,$30,$33,$3c,$3f,$c0,$c3,$cc,$cf,$f0,$f3,$fc,$ff
Font_RightHalves .byte $00,$01,$04,$05,$10,$11,$14,$15,$40,$41,$44,$45,$50,$51,$54,$55
Font_LeftHalves  .byte $00,$02,$08,$0a,$20,$22,$28,$2a,$80,$82,$88,$8a,$a0,$a2,$a8,$aa
Font_SrcY   .byte 0
Font_Cur    .byte 0
Font_Nb     .byte 0
Font_Rc     .byte 0
Font_Rn     .byte 0
Font_D1     .byte 0
Font_D2     .byte 0
Font_Out    .byte 0
Font_Row40_Low:
    .for _r = 0, _r < 25, _r += 1
    .byte <(Graphics_ColorMatrix + _r * 40)
    .next
Font_Row40_High:
    .for _r = 0, _r < 25, _r += 1
    .byte >(Graphics_ColorMatrix + _r * 40)
    .next
Font_Row320_Low:
    .for _r = 0, _r < 25, _r += 1
    .byte <(Graphics_Bitmap + _r * 320)
    .next
Font_Row320_High:
    .for _r = 0, _r < 25, _r += 1
    .byte >(Graphics_Bitmap + _r * 320)
    .next
.endif

.if Flag_Screen_DrawFontText
Screen_DrawFontText:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_ft_color
    #stack_pull_pointer zp_ft_glyph
    #stack_pull_pointer zp_ft_text
    #stack_pull_int zp_ft_row
    #stack_pull_int16 zp_ft_x
    lda #1
    sta zp_ft_draw
    #gfx_ram_on
    jsr Font_Run
    #gfx_ram_off
    lda zp_ft_x_high
    pha
    lda zp_ft_x
    pha
    #stack_return_to_saved_address zp_tmp1_low
.endif

.if Flag_Screen_FontTextWidth
Screen_FontTextWidth:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_ft_glyph
    #stack_pull_pointer zp_ft_text
    lda #0
    sta zp_ft_draw
    sta zp_ft_color
    sta zp_ft_x
    sta zp_ft_x_high
    jsr Font_Run
    lda zp_ft_x_high
    pha
    lda zp_ft_x
    pha
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.RemapCellColorsFrom(source, table): every cell's matrix byte becomes
; source's byte for that cell (1000 bytes in screen order, e.g. a copy of
; Graphics_ColorMatrix made with C64.CopyMemory) with both colours replaced
; through the 16-byte table, as RemapCellColors does. Fades: save the
; screen's colours once, then show them through a series of darker or
; lighter tables -- in either direction, since the saved copy is never
; changed. source may be Graphics_ColorMatrix itself (an in-place remap of
; the whole screen). Colour RAM is not touched. About 50 cycles per cell:
; 2.5 frames for the screen.
; ---------------------------------------------------------------------------
.if Flag_Screen_RemapCellColorsFrom
zp_rf_src      = $02
zp_rf_src_high = $03
zp_rf_dst      = $04
zp_rf_dst_high = $05
zp_rf_tmp      = $06
zp_rf_pages    = $07
Screen_RemapCellColorsFrom:
    #stack_save_return_adress zp_tmp1_low
    pla                           ; table
    sta Screen_RemapCellColorsFrom_T1+1
    sta Screen_RemapCellColorsFrom_T2+1
    pla
    sta Screen_RemapCellColorsFrom_T1+2
    sta Screen_RemapCellColorsFrom_T2+2
    #stack_pull_pointer zp_rf_src
    lda #<Graphics_ColorMatrix
    sta zp_rf_dst
    lda #>Graphics_ColorMatrix
    sta zp_rf_dst_high
    lda #4                        ; 4 x 250 cells
    sta zp_rf_pages
Screen_RemapCellColorsFrom_Page:
    ldy #249
Screen_RemapCellColorsFrom_Cell:
    lda (zp_rf_src),y
    pha
    and #$0f
    tax
Screen_RemapCellColorsFrom_T1:
    lda $ffff,x
    and #$0f
    sta zp_rf_tmp
    pla
    lsr
    lsr
    lsr
    lsr
    tax
Screen_RemapCellColorsFrom_T2:
    lda $ffff,x
    asl
    asl
    asl
    asl
    ora zp_rf_tmp
    sta (zp_rf_dst),y
    dey
    cpy #$ff
    bne Screen_RemapCellColorsFrom_Cell
    lda zp_rf_src
    clc
    adc #250
    sta zp_rf_src
    bcc +
    inc zp_rf_src_high
+   lda zp_rf_dst
    clc
    adc #250
    sta zp_rf_dst
    bcc +
    inc zp_rf_dst_high
+   dec zp_rf_pages
    bne Screen_RemapCellColorsFrom_Page
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.DrawTiles(column, row, width, height, tiles, index): copies raw
; 8-byte cells into the bitmap -- a width x height block of cells whose
; top-left cell is (column, row), from consecutive tiles of a tile set,
; row by row. `tiles` is the address of the set (8 bytes a tile, top pixel
; row first), `index` the first tile to use: the source is tiles + index*8.
; No colours are touched and nothing is read from the bitmap, so the tiles
; mean whatever the cells' mode makes of the bits (hi-res or multicolour).
; width is at most 31 (width*8 must fit a byte); width and height at least 1.
; ---------------------------------------------------------------------------
.if Flag_Screen_DrawTiles
zp_tiles_src_low  = zp_gfx_endx_low   ; $0A  the next tile row's bytes
zp_tiles_src_high = zp_gfx_endx_high
zp_tiles_bytes    = zp_gfx_endy       ; $0C  bytes per cell row (width*8)
zp_tiles_h        = zp_gfx_endy_high  ; $0D  cell rows left
zp_tiles_dst_low  = zp_gfx_dx_low     ; $0E  bitmap address of the current cell row
zp_tiles_dst_high = zp_gfx_dx_high
zp_tiles_tmp      = zp_gfx_dy         ; $10

Screen_DrawTiles:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_tiles_tmp  ; index
    #stack_pull_pointer zp_tiles_src_low
    lda #0                        ; source = tiles + index*8
    asl zp_tiles_tmp
    rol
    asl zp_tiles_tmp
    rol
    asl zp_tiles_tmp
    rol
    tax
    lda zp_tiles_tmp
    clc
    adc zp_tiles_src_low
    sta zp_tiles_src_low
    txa
    adc zp_tiles_src_high
    sta zp_tiles_src_high
    #stack_pull_int zp_tiles_h
    #stack_pull_int zp_tiles_bytes
    #stack_pull_int zp_cell_y
    #stack_pull_int zp_cell_x
    asl zp_tiles_bytes
    asl zp_tiles_bytes
    asl zp_tiles_bytes
    jsr Cells_ComputeIndex
    lda zp_cell_index_high        ; bitmap address = Graphics_Bitmap + index*8
    sta zp_tiles_dst_high
    lda zp_cell_index_low
    asl
    rol zp_tiles_dst_high
    asl
    rol zp_tiles_dst_high
    asl
    rol zp_tiles_dst_high
    sta zp_tiles_dst_low
    lda zp_tiles_dst_high
    clc
    adc #>Graphics_Bitmap
    sta zp_tiles_dst_high
Screen_DrawTiles_Row:
    ldy #0
Screen_DrawTiles_Byte:
    lda (zp_tiles_src_low),y
    sta (zp_tiles_dst_low),y
    iny
    cpy zp_tiles_bytes
    bne Screen_DrawTiles_Byte
    tya                           ; next tile row; the cell row below (320 bytes on)
    clc
    adc zp_tiles_src_low
    sta zp_tiles_src_low
    bcc +
    inc zp_tiles_src_high
+   lda zp_tiles_dst_low
    clc
    adc #<320
    sta zp_tiles_dst_low
    lda zp_tiles_dst_high
    adc #>320
    sta zp_tiles_dst_high
    dec zp_tiles_h
    bne Screen_DrawTiles_Row
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.SetSplit(row, lowerMode) / Screen.ClearSplit(): a raster split.
; From cell row `row` down, the screen is shown in lowerMode (Bitmap =
; hi-res, MultiColor) while the rows above keep the mode they have -- e.g. a
; multicolour picture over a hi-res status panel. Both parts are the same
; bitmap and matrix; the only thing that differs is $D016's multicolour bit,
; rewritten twice a frame by Graphics_SplitIrq.
;
; While a split is on, the raster interrupt is the machine's only interrupt:
; CIA 1's timer interrupt is turned off, and whatever was on the IRQ vector
; before (the KERNAL's keyboard scan / jiffy clock, a C64.Interrupt
; subscriber) is called from here instead, once per frame, in the bottom
; border. An unrelated interrupt running across the split line would
; otherwise delay the split and make it flicker.
; ---------------------------------------------------------------------------
.if Flag_Screen_SetSplit | Flag_Screen_ClearSplit
GRAPHICS_SPLIT_BOTTOM_LINE = 252   ; after line 251, which Screen.WaitForVBlank polls for

graphics_split_active .byte 0       ; nonzero while Graphics_SplitIrq is installed
graphics_split_phase  .byte 0       ; which raster interrupt comes next: 0 = bottom border, 1 = the split
graphics_split_chain  .word 0       ; the IRQ vector it replaced
graphics_split_line   .byte 0       ; raster line of the split interrupt
graphics_split_wait   .byte 0       ; last raster line of the upper part
graphics_split_upper  .byte 0       ; $D016 above the split
graphics_split_lower  .byte 0       ; $D016 below it

; Entered through ($0314), so A, X and Y are already saved (KERNAL entry).
Graphics_SplitIrq:
    lda $d019
    and #$01
    bne Graphics_SplitIrq_Raster
    jmp (graphics_split_chain)    ; not a raster interrupt: not ours
Graphics_SplitIrq_Raster:
    sta $d019                     ; acknowledge it
    lda graphics_split_phase
    beq Graphics_SplitIrq_Bottom
    dec graphics_split_phase

    ; The interrupt comes two lines early. Wait for the last line of the
    ; upper part, let its 40 visible columns go by, and switch in the right
    ; border -- so the first line of the lower part is drawn in the new
    ; mode. (If something held this interrupt off until that line had
    ; already begun, switch at once instead of waiting a whole frame.)
    bit $d011
    bmi Graphics_SplitIrq_Switch  ; raster line 256 or more: very late
    lda $d012
    cmp graphics_split_wait
    bcs Graphics_SplitIrq_Switch
    lda graphics_split_wait
Graphics_SplitIrq_Wait:
    cmp $d012
    bne Graphics_SplitIrq_Wait
    ldx #10                       ; 51 cycles
Graphics_SplitIrq_Delay:
    dex
    bne Graphics_SplitIrq_Delay
Graphics_SplitIrq_Switch:
    lda graphics_split_lower
    sta $d016
    lda #GRAPHICS_SPLIT_BOTTOM_LINE
    sta $d012
.if KERNAL_RAM
    jmp IrqExit
.else
    jmp $ea81                     ; KERNAL: restore Y, X, A and RTI
.endif

Graphics_SplitIrq_Bottom:
    lda graphics_split_upper
    sta $d016
    lda $d011                     ; raster compare bit 8 off (lines < 256)
    and #%01111111
    sta $d011
    lda graphics_split_line
    sta $d012
    inc graphics_split_phase
    jmp (graphics_split_chain)    ; the once-a-frame system interrupt
.endif

.if Flag_Screen_SetSplit
Screen_SetSplit:
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_gfx_on     ; lowerMode: 1 = Bitmap (hi-res), 2 = MultiColor
    #stack_pull_int zp_gfx_y      ; row
    sei
    lda zp_gfx_y
    asl
    asl
    asl
    clc
    adc #48                       ; row's first line is 51 + row*8: interrupt 3 lines before,
    sta graphics_split_line
    adc #2                        ; switch at the end of the line before it
    sta graphics_split_wait
    lda graphics_split_active
    bne Screen_SetSplit_Hooked
    lda $d016
    sta graphics_split_upper
    lda $0314
    sta graphics_split_chain
    lda $0315
    sta graphics_split_chain+1
    lda #<Graphics_SplitIrq
    sta $0314
    lda #>Graphics_SplitIrq
    sta $0315
    inc graphics_split_active
Screen_SetSplit_Hooked:
    lda graphics_split_upper
    and #%11101111
    ldx zp_gfx_on
    cpx #2
    bne +
    ora #%00010000
+   sta graphics_split_lower
    lda #$7f                      ; CIA 1: all interrupt sources off...
    sta $dc0d
    lda $dc0d                     ; ...and anything pending acknowledged
    lda $d011
    and #%01111111
    sta $d011
    lda #GRAPHICS_SPLIT_BOTTOM_LINE
    sta $d012
    lda #0
    sta graphics_split_phase
    lda $d01a
    ora #%00000001                ; VIC: raster interrupt on
    sta $d01a
    lda #$01
    sta $d019
    cli
    #stack_return_to_saved_address zp_tmp1_low
.endif

.if Flag_Screen_ClearSplit
Screen_ClearSplit:
    #stack_save_return_adress zp_tmp1_low
    sei
    lda graphics_split_active
    beq Screen_ClearSplit_Done
    lda $d01a
    and #%11111110
    sta $d01a
    lda #$01
    sta $d019
    lda graphics_split_chain
    sta $0314
    lda graphics_split_chain+1
    sta $0315
    lda graphics_split_upper
    sta $d016
    lda #$81                      ; CIA 1 timer A interrupt back on
    sta $dc0d
    lda #0
    sta graphics_split_active
Screen_ClearSplit_Done:
    cli
    #stack_return_to_saved_address zp_tmp1_low
.endif
