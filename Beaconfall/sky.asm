; The sky (Sky.cs), drawn by the raster interrupt with the eight sprites, all
; of them behind the bitmap's lines and shown at twice their size: 48 x 42.
;
;   upper sky     stars and the planet, just above the skyline
;   the skyline   a glow of six bands of colour with black mountains in front
;                 of it, down to the horizon -- exact to the pixel, which the
;                 cells' colours could not be -- and the ten lines of ground
;                 below that, two colours more
;   the panel     rows 21-24 are always shown from buffer 0, so what is on it
;                 is drawn once
;
; The sky is 20 columns of 48 pixels round (960 to a full turn); eight cover
; the screen at any offset. The interrupt also plays the music and counts the
; ticks (50 a second) that the game moves by.
;
; It takes over from the KERNAL's interrupt: no keyboard scan, no jiffy clock.
; Fields of Sky.cs it reads: Column, Offset, HorizonRow (taken over only as
; the buffers are swapped, so they change together with the picture), Stage,
; Shown, Moved, Hit; Flash it counts down, Ticks it counts up.

SKY_ABOVE = 32                  ; lines of glow above the horizon
SKY_TOP = 51                    ; the raster line of pixel row 0
SKY_PANEL_LINE = SKY_TOP + 21*8      ; the panel's first line
SKY_LAST_LINE = 254                ; after line 251, where Screen.SwapBuffers works

; The glow's bands: how far below the skyline's first line each starts.
sky_band_at .byte 0, 7, 12, 17, 22, 27, SKY_ABOVE, SKY_ABOVE+5
SKY_BANDS = 8

; Their colours, by Stage (the beacons lit); then two flashes: lightning, and
; a blow to the craft. The last two are the ground: its reflection of the
; glow, and the ground itself (Paint.GroundColor).
sky_palette
    .byte 0, 6, 6, 11, 4, 2, 9, 11
    .byte 6, 6, 11, 4, 2, 8, 2, 11
    .byte 6, 11, 4, 2, 8, 10, 2, 11
    .byte 6, 4, 4, 8, 10, 7, 8, 11
    .byte 6, 4, 14, 10, 10, 7, 8, 11
    .byte 6, 14, 14, 15, 7, 7, 10, 11
    .byte 14, 14, 3, 13, 7, 1, 3, 11
SKY_FLASHES = * - sky_palette
    .byte 14, 3, 1, 1, 3, 1, 3, 11
    .byte 2, 2, 10, 10, 7, 1, 10, 11

; By column, and once more the first eight.
sky_line_frame
    .for i = 0, i < 28, i = i + 1
    .byte frm_Sky + (i % 20) % 10
    .next
sky_upper_frame
    .for i = 0, i < 28, i = i + 1
    .byte frm_Sky + ((i % 20) == 4 ? 13 : (i % 20) == 5 ? 14 : 10 + (i * 7 % 20) % 3)
    .next
sky_upper_color
    .for i = 0, i < 28, i = i + 1
    .byte (i % 20) == 4 || (i % 20) == 5 ? 10 : (i & 1) != 0 ? 15 : 14
    .next

sky_vector .word sky_irq        ; Sky.Install copies it to $0314

sky_picture .byte $ff           ; Sky.Picture when the fields were taken over
sky_first .byte 0               ; the skyline's first raster line
sky_column .byte 0
sky_band .byte 0                ; the next band
sky_colors .fill SKY_BANDS      ; this frame's

sky_next .macro line, handler
    lda #\line
    sta $d012
    #sky_then \handler
.endm
sky_then .macro handler
    lda #<\handler
    sta sky_jump+1
    lda #>\handler
    sta sky_jump+2
.endm

; From the KERNAL's entry, through $0314: A, X and Y are saved.
sky_irq
    lda $d019
    and #1
    bne +
    lda $dc0d
    jmp IrqExit
+   sta $d019
sky_jump
    jmp sky_bottom

; ---- in the bottom border: everything for the coming frame -----------------
sky_bottom
    lda #0
    sta $d015
    lda Beaconfall_Sky_field_Picture
    bne _buffer1
    ldx #%00111000
    stx $d018
    tax
    lda $dd00
    ora #%00000011
    bne _bank
_buffer1
    ldx #%10000000
    stx $d018
    tax
    lda $dd00
    and #%11111100
    ora #%00000010
_bank
    sta $dd00
    cpx sky_picture
    bne _new
    lda Beaconfall_Sky_field_Moved
    beq +
_new
    lda #1
    sta Beaconfall_Sky_field_Swapped
    lda #0
    sta Beaconfall_Sky_field_Moved
    stx sky_picture
    jsr sky_take_over
+
    inc Beaconfall_Sky_field_Ticks
    ldx #SKY_FLASHES            ; the palette: 8 * Stage, or a flash
    lda Beaconfall_Sky_field_Flash
    beq _stage
    dec Beaconfall_Sky_field_Flash
    lda Beaconfall_Sky_field_Hit
    beq _palette
    ldx #SKY_FLASHES + 8
    bne _palette
_stage
    lda Beaconfall_Sky_field_Stage
    asl
    asl
    asl
    tax
_palette
    .for i = 0, i < SKY_BANDS, i = i + 1
    lda sky_palette+i,x
    sta sky_colors+i
    .next

    lda Beaconfall_Sky_field_Shown
    bne _shown
    #sky_next SKY_PANEL_LINE-4, sky_panel
    jmp _music
_shown
    lda sky_first               ; no upper sky if the skyline is at the top
    cmp #SKY_TOP + 8
    bcc _switch
    sbc #49                     ; its 42 lines end 6 above the skyline
    .for i = 0, i < 8, i = i + 1
    sta $d001 + 2*i
    .next
    ldx sky_column
    .for i = 0, i < 8, i = i + 1
    lda sky_upper_frame+i,x
    sta Graphics_ColorMatrix+$3f8+i
    clc
    adc #DB_SPRITE_DELTA
    sta Graphics_ColorMatrix2+$3f8+i
    lda sky_upper_color+i,x
    sta $d027+i
    .next
    lda #$ff
    sta $d015
_switch
    lda sky_first
    sec
    sbc #6
    tax
    stx $d012
    #sky_then sky_switch
_music
    jsr Music_Tick
    jmp IrqExit

; ---- the skyline takes the sprites over from the upper sky -------------------
sky_switch
    ldx sky_first
    dex
    .for i = 0, i < 8, i = i + 1
    stx $d001 + 2*i
    .next
    lda #$ff
    sta $d015
    .for i = 0, i < 8, i = i + 1

    lda sky_pointers+i
    sta Graphics_ColorMatrix+$3f8+i
    clc
    adc #DB_SPRITE_DELTA
    sta Graphics_ColorMatrix2+$3f8+i
    .next
    lda sky_colors
    .for i = 0, i < 8, i = i + 1
    sta $d027+i
    .next
    lda #1
    sta sky_band
    #sky_then sky_change
    lda sky_irq_lines+1
    sta $d012
    jmp IrqExit

; ---- a new colour for all eight at the start of a line -----------------------
sky_change
    ldx sky_band
    ldy sky_lines,x
    inx
    cpx #SKY_BANDS
    beq _last
    stx sky_band
    lda sky_irq_lines,x
    sta $d012
    bne _wait
_last
    #sky_next SKY_PANEL_LINE-4, sky_panel
_wait
    dey
    lda sky_colors-1,x
-   cpy $d012
    bcs -
    .for i = 0, i < 8, i = i + 1
    sta $d027+i
    .next
    jmp IrqExit

; ---- the panel: buffer 0, from the right border of the line above it --------
sky_panel
    ldy #SKY_PANEL_LINE-2
-   cpy $d012
    bcs -
    ldx #9
-   dex
    bne -
    lda #%00111000
    sta $d018
    lda $dd00
    ora #%00000011
    sta $dd00
    #sky_next SKY_LAST_LINE, sky_bottom
    jmp IrqExit

; ---- the fields of Sky.cs for the picture now shown --------------------------
sky_take_over
    lda Beaconfall_Sky_field_HorizonRow
    clc
    adc #SKY_TOP - SKY_ABOVE
    sta sky_first
    ; Each band's first line, but not one the VIC takes 40 cycles of (lines
    ; 3, 11, 19...); and the interrupt for it 2 lines earlier, or 3 when one
    ; of those is such a line.
    ldx #SKY_BANDS-1
-   lda sky_first
    clc
    adc sky_band_at,x
    tay
    and #7
    cmp #3
    bne +
    iny
+   tya
    sta sky_lines,x
    and #7
    lsr                         ; 4 or 5: 2
    cmp #2
    beq _three
    dey
    bne +
_three
    dey
    dey
+   dey
    tya
    sta sky_irq_lines,x
    dex
    bne -
    ldx Beaconfall_Sky_field_Column
    stx sky_column
    .for i = 0, i < 8, i = i + 1
    lda sky_line_frame+i,x
    sta sky_pointers+i
    .next
    ; Sprite i's left edge is at 24 + 48 * i - Offset (0-47); below 0 for
    ; the first is 504 more.
    ldy #%11000000
    lda #24
    sec
    sbc Beaconfall_Sky_field_Offset
    bcs +
    adc #<504
    iny
+   sta $d000
    lda #<264
    sec
    sbc Beaconfall_Sky_field_Offset
    sta $d00a
    bcc +
    tya
    ora #%00100000
    tay
+   sty $d010
    sec
    .for i = 1, i < 5, i = i + 1
    lda #24 + 48*i
    sbc Beaconfall_Sky_field_Offset
    sta $d000 + 2*i
    .next
    .for i = 6, i < 8, i = i + 1
    lda #<(24 + 48*i)
    sec
    sbc Beaconfall_Sky_field_Offset
    sta $d000 + 2*i
    .next
    rts
sky_pointers .fill 8
sky_lines .fill SKY_BANDS
sky_irq_lines .fill SKY_BANDS
