VCR2            = $D016 ;VIC Control Register 2

; zp_param0_low  - Position low
; zp_param0_high - Position high
; zp_param1_low  - X
; zp_param2_low  - Y
; zp_param3_low  - char
; zp_param4_low  - Color
; (see asm/helper/zeropage.asm for every other claimant of these bytes)

; C64_Set_Screen_Ptr/C64_SetChar_Core/C64_GetChar_Core are asm-internal-only
; helpers -- never a direct C# call target, only reached via jsr/jmp from
; Screen_SetChar/Screen_GetChar/Screen_Write below, so ILLibraryUsagePass's
; Call/Callvirt scan can never see them directly. Rather than giving each of
; these its own Flag_ and wiring it up from a lookup table on the C# side
; (which a future asm-only edit could silently forget to update), each one's
; .if condition just directly references its caller(s)' own flag(s) --
; the dependency lives here, next to the code that has it, and needs no
; separate bookkeeping to stay correct.
.if Flag_Screen_SetChar | Flag_Screen_GetChar | Flag_Screen_Write

C64_Set_Screen_Ptr

    ; add Y*40
    lda zp_param2_low
    asl
    asl
    adc zp_param2_low
    asl
    asl
    bcc +
    inc zp_param0_high
    inc zp_param0_high
+   asl
    bcc +
    inc zp_param0_high
+   sta zp_param0_low
    ; +X
    lda zp_param1_low
    clc
    adc zp_param0_low
    bcc +
    inc zp_param0_high
+   sta zp_param0_low
    rts
.endif

.if Flag_Screen_SetChar

C64_SetChar_Core

    ; Init
    lda #$00
    sta zp_param0_low
    lda #$d8
    sta zp_param0_high

    jsr C64_Set_Screen_Ptr
    ldy #0
    lda zp_param4_low
    sta (zp_param0_low),y
    lda zp_param0_high
    sec
    sbc #$d4
    sta zp_param0_high
    lda zp_param3_low
    cmp #$ff
    beq +
    sta (zp_param0_low),y
+   #stack_return_to_saved_address zp_tmp1_low
.endif

.if Flag_Screen_GetChar

C64_GetChar_Core

    ; Init
    lda #$00
    sta zp_param0_low
    lda #$04
    sta zp_param0_high

    jsr C64_Set_Screen_Ptr
    ldy #0
    lda (zp_param0_low),y
    sta zp_param3_low
    rts
.endif

.weak
Flag_Screen_SetChar = 0
.endweak
.if Flag_Screen_SetChar

Screen_SetChar
    sta zp_param4_low               ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_param3_low
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param1_low

    jmp C64_SetChar_Core
.endif

.weak
Flag_Screen_GetChar = 0
.endweak
.if Flag_Screen_GetChar

Screen_GetChar
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param1_low
    jsr C64_GetChar_Core
    #stack_push_var zp_param3_low
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_Write = 0
.endweak
.if Flag_Screen_Write

Screen_Write
    sta zp_param4_low               ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_param3_low
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param1_low

    lda #0
    sta zp_param0_low
    lda #4
    sta zp_param0_high
    jsr C64_Set_Screen_Ptr

    lda zp_param0_high
    clc
    adc #$d4
    sta zp_param1_high
    lda zp_param0_low
    sta zp_param1_low

    ldy #0
-   lda (zp_param3_low),Y
    beq +
    sta (zp_param0_low),Y
    lda zp_param4_low
    sta (zp_param1_low),Y
    iny
    bne -
+
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_SetBorderColor = 0
.endweak
.if Flag_Screen_SetBorderColor

Screen_SetBorderColor
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_a
    sta $D020
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_SetBackgroundColor = 0
.endweak
.if Flag_Screen_SetBackgroundColor

Screen_SetBackgroundColor
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_a
    sta $D021
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_GetBorderColor = 0
.endweak
.if Flag_Screen_GetBorderColor

Screen_GetBorderColor
    #stack_save_return_adress zp_tmp1_low
    #stack_push_var $D020

    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_SetCharSet = 0
.endweak
.if Flag_Screen_SetCharSet

Screen_SetCharSet
    #stack_save_return_adress zp_tmp1_low
    lda $D018
    and #%11110001
    sta $D018
    #stack_pull_int_a
    #stack_pull_int_a

    lsr
    lsr
    ora $D018
    sta $D018
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_CopyMemory = 0
.endweak
.if Flag_C64_CopyMemory

; C64.CopyMemory(dest, source, size): bytes source .. source+size-1 to
; dest .. dest+size-1, size 1-255, 0 = 256. Copies from the last byte down,
; so an overlapping copy to a HIGHER address (dest > source) is correct; one
; to a lower address is not. Y runs size-1 .. 1 in the loop (lda sets Z, so
; the loop tests dey's), then offset 0 after it.
C64_CopyMemory
    tay                          ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_param3_low
    #stack_pull_pointer zp_param4_low
    dey
    beq +
-   lda (zp_param3_low),y
    sta (zp_param4_low),y
    dey
    bne -
+   lda (zp_param3_low),y
    sta (zp_param4_low),y

    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.WaitForRasterLine(line): returns when the raster beam starts line
; `line` (0-255) of a frame.
; ---------------------------------------------------------------------------
.weak
Flag_Screen_WaitForRasterLine = 0
.endweak
.if Flag_Screen_WaitForRasterLine

Screen_WaitForRasterLine
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int zp_param0_low
-   lda $d011
    bmi -                       ; lines 256 and up
    lda $d012
    cmp zp_param0_low
    bne -
    lda $d011
    bmi -
    #stack_return_to_saved_address zp_tmp1_low
.endif

; ---------------------------------------------------------------------------
; Screen.ScrollTextLeft / ScrollTextRight(column, row, width, height,
; newChars, newColours): moves a rectangle of the text screen -- characters
; and colour RAM -- one column to the left / right, and fills the column
; that comes free from newChars / newColours: the cell for the rectangle's
; first row, the next rows' cells 40 bytes further on each (a column of an
; off-screen copy of the screen).
;
; 23 cycles a cell, about 1130 a row of 40: slower than the beam, which
; takes 504 a row. Started just after the beam has passed the rectangle's
; first row (Screen.WaitForRasterLine(51 + 8 * row + 9)), the copy therefore
; stays behind the beam all the way down and is finished with every row
; before the beam comes back to it: the frame on screen shows the picture
; before the step, the next one after it, and nothing in between.
;
; The cell loops are self-modifying (absolute,x on addresses set per row).
; ---------------------------------------------------------------------------
.weak
Flag_Screen_ScrollTextLeft = 0
Flag_Screen_ScrollTextRight = 0
.endweak
.if Flag_Screen_ScrollTextLeft | Flag_Screen_ScrollTextRight

; Pulls the six arguments. Out: zp_param0 / zp_param1 = the rectangle's
; first cell in screen and colour RAM, zp_param3 / zp_param4 = newChars /
; newColours, zp_param2_low = height, zp_param2_high = width - 1; Z set when
; there is nothing to do (width < 2 or no rows).
Text_ScrollArguments
    ; (the arguments are under this routine's own return address)
    pla
    clc
    adc #1
    sta Text_ScrollArguments_ret+1
    pla
    adc #0
    sta Text_ScrollArguments_ret+2
    #stack_pull_pointer zp_param4_low
    #stack_pull_pointer zp_param3_low
    #stack_pull_int zp_param2_low
    pla
    sec
    sbc #1
    sta zp_param2_high
    pla
    tay                         ; row
    pla                         ; column
    sta zp_param0_low
    lda #$04
    sta zp_param0_high
    cpy #0
    beq Text_ScrollArguments_top
-   ldx #zp_param0_low
    jsr Text_NextRow
    dey
    bne -
Text_ScrollArguments_top
    lda zp_param0_low
    sta zp_param1_low
    lda zp_param0_high
    clc
    adc #$d4
    sta zp_param1_high
    ldx zp_param2_low
    beq Text_ScrollArguments_ret
    ldx zp_param2_high
Text_ScrollArguments_ret
    jmp $ffff                   ; (back to the caller; flags from the ldx)

; Adds 40 to the pointer at zero page address X.
Text_NextRow
    clc
    lda 0,x
    adc #40
    sta 0,x
    bcc +
    inc 1,x
+   rts

; All four pointers a row further.
Text_ScrollNextRow
    ldx #zp_param0_low
    jsr Text_NextRow
    ldx #zp_param1_low
    jsr Text_NextRow
    ldx #zp_param3_low
    jsr Text_NextRow
    ldx #zp_param4_low
    jmp Text_NextRow
.endif

.if Flag_Screen_ScrollTextLeft

Screen_ScrollTextLeft
    #stack_save_return_adress zp_tmp1_low
    jsr Text_ScrollArguments
    beq Screen_ScrollTextLeft_done
    ; X runs from 256 - (width - 1) up to 0, so the loop needs no compare:
    ; the addresses are that much lower.
    lda zp_param2_high
    sta Screen_ScrollTextLeft_last+1
    sta Screen_ScrollTextLeft_last2+1
    eor #$ff
    clc
    adc #1
    sta Screen_ScrollTextLeft_start+1
    sta Screen_ScrollTextLeft_bias+1
Screen_ScrollTextLeft_row
    ; destination = pointer - bias, source = destination + 1
    sec
    lda zp_param0_low
Screen_ScrollTextLeft_bias
    sbc #$ff
    sta Screen_ScrollTextLeft_sd+1
    lda zp_param0_high
    sbc #0
    sta Screen_ScrollTextLeft_sd+2
    clc
    lda Screen_ScrollTextLeft_sd+1
    adc #1
    sta Screen_ScrollTextLeft_ss+1
    lda Screen_ScrollTextLeft_sd+2
    adc #0
    sta Screen_ScrollTextLeft_ss+2
    clc
    lda Screen_ScrollTextLeft_sd+2
    adc #$d4
    sta Screen_ScrollTextLeft_cd+2
    lda Screen_ScrollTextLeft_sd+1
    sta Screen_ScrollTextLeft_cd+1
    clc
    lda Screen_ScrollTextLeft_ss+2
    adc #$d4
    sta Screen_ScrollTextLeft_cs+2
    lda Screen_ScrollTextLeft_ss+1
    sta Screen_ScrollTextLeft_cs+1
Screen_ScrollTextLeft_start
    ldx #$ff
Screen_ScrollTextLeft_ss
-   lda $ffff,x
Screen_ScrollTextLeft_sd
    sta $ffff,x
Screen_ScrollTextLeft_cs
    lda $ffff,x
Screen_ScrollTextLeft_cd
    sta $ffff,x
    inx
    bne -
    ; the new last column
    ldy #0
    lda (zp_param3_low),y
Screen_ScrollTextLeft_last
    ldy #$ff
    sta (zp_param0_low),y
    ldy #0
    lda (zp_param4_low),y
Screen_ScrollTextLeft_last2
    ldy #$ff
    sta (zp_param1_low),y
    jsr Text_ScrollNextRow
    dec zp_param2_low
    bne Screen_ScrollTextLeft_row
Screen_ScrollTextLeft_done
    #stack_return_to_saved_address zp_tmp1_low
.endif

.if Flag_Screen_ScrollTextRight

Screen_ScrollTextRight
    #stack_save_return_adress zp_tmp1_low
    jsr Text_ScrollArguments
    beq Screen_ScrollTextRight_done
Screen_ScrollTextRight_row
    ; destination = pointer, source = pointer - 1; X runs width - 1 .. 1
    lda zp_param0_low
    sta Screen_ScrollTextRight_sd+1
    sta Screen_ScrollTextRight_cd+1
    sec
    sbc #1
    sta Screen_ScrollTextRight_ss+1
    sta Screen_ScrollTextRight_cs+1
    lda zp_param0_high
    sta Screen_ScrollTextRight_sd+2
    sbc #0
    sta Screen_ScrollTextRight_ss+2
    clc
    adc #$d4
    sta Screen_ScrollTextRight_cs+2
    lda zp_param1_high
    sta Screen_ScrollTextRight_cd+2
    ldx zp_param2_high
Screen_ScrollTextRight_ss
-   lda $ffff,x
Screen_ScrollTextRight_sd
    sta $ffff,x
Screen_ScrollTextRight_cs
    lda $ffff,x
Screen_ScrollTextRight_cd
    sta $ffff,x
    dex
    bne -
    ; the new first column
    ldy #0
    lda (zp_param3_low),y
    sta (zp_param0_low),y
    lda (zp_param4_low),y
    sta (zp_param1_low),y
    jsr Text_ScrollNextRow
    dec zp_param2_low
    bne Screen_ScrollTextRight_row
Screen_ScrollTextRight_done
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_CopyMemoryForward = 0
.endweak
.if Flag_C64_CopyMemoryForward

; C64.CopyMemoryForward(dest, source, size): as C64.CopyMemory, but from the
; first byte up, so an overlapping copy to a LOWER address (dest < source)
; is correct. size 1-255, 0 = 256.
C64_CopyMemoryForward
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_x
    #stack_pull_pointer zp_param3_low
    #stack_pull_pointer zp_param4_low
    ldy #0
-   lda (zp_param3_low),y
    sta (zp_param4_low),y
    iny
    dex
    bne -

    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_FillMemory = 0
.endweak
.if Flag_C64_FillMemory

; C64.FillMemory(dest, value, size): value into dest .. dest+size-1, size
; 1-255, 0 = 256. sta leaves the flags alone: bne tests dey's result.
C64_FillMemory
    tay                          ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_x
    #stack_pull_pointer zp_param4_low
    txa
-   dey
    sta (zp_param4_low),y
    bne -

    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_GetMemory = 0
.endweak
.if Flag_C64_GetMemory

C64_GetMemory
    tay                          ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_param4_low
    lda (zp_param4_low),y
    stack_push_int_a
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_GetWord = 0
.endweak
.if Flag_C64_GetWord

; C64.GetWord(address, index): the word at address + index * 2 (index 0-127).
C64_GetWord
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_a
    asl
    tay
    #stack_pull_pointer zp_param4_low
    iny
    lda (zp_param4_low),y
    pha                             ; high byte first, like #stack_push_var16
    dey
    lda (zp_param4_low),y
    pha
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_Random = 0
.endweak
.if Flag_C64_Random

; 8-bit maximal-length Galois LFSR (period 255, every nonzero byte value
; visited exactly once per cycle) -- $1D is the tap byte for THIS exact
; left-shift-then-conditionally-EOR formulation, found by brute-force
; search over all 255 candidate taps rather than trusted from a
; remembered/textbook value (an initial guess of $B8, plausible-looking
; and cited in some LFSR references, turned out NOT to be maximal-length
; for this specific left-shift construction -- Test/RandomTests.cs's
; FullPeriod_NoRepeatsNoZero caught it immediately). Verified empirically:
; 255 consecutive calls from the fixed seed below visit every value 1..255
; exactly once and never produce 0.
; c64_rng_state needs real backing storage with a genuine nonzero initial
; value (not objectTables.asm's zero-cost .virtual scratch buffers, which
; exist purely to claim an address with no real data) -- an ordinary
; labeled byte, costing 1 real byte in the assembled program same as any
; other small piece of static data here. A zero seed would make the LFSR
; degenerate (0 forever), so the (already non-zero) constant below matters;
; never reseed this with a runtime-computed 0.
c64_rng_state .byte $A5

C64_Random
    #stack_save_return_adress zp_tmp1_low
    lda c64_rng_state
    asl
    bcc +
    eor #$1D
+   sta c64_rng_state
    stack_push_int_a
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_C64_Delay = 0
.endweak
.if Flag_C64_Delay

; The jiffy tick (c64_delay_last_lo/hi) Delay() returned at -- NOT a
; computed future target. Each call just measures real ticks elapsed
; since this fixed, already-past point and waits for at least s50 of
; them, then stores the real "now" back here for next time -- no
; accumulating schedule, so a call that overshoots (other code ran long
; between Delay calls) never leaves anything to "catch up" on afterward.
;
; Seeded from the REAL jiffy clock on the first call ever (c64_delay_init
; below), not a fixed 0: a real program always does some real work (title
; screen, setup) before its first Delay call, so by then the jiffy clock
; is already well past 0 -- confirmed as a real, reproduced bug, not
; theorized: Hunchback's enemy ball ran with no pacing at all right after
; a level start, then suddenly correct. A fixed-0 start, even with this
; same elapsed-since-last design, would still make that very first call
; return immediately (elapsed looks huge) -- seeding avoids even that.
;
; 16-bit (the jiffy clock's middle and low bytes, $A1:$A2), not just the
; low byte: C64.Delay is ONE shared timer across every call site in the
; whole program (the ball's own pacing, a level-transition fade loop,
; title-screen pacing, ...), so "how long ago did the clock last get
; stored" can easily exceed several seconds -- e.g. a 30-iteration fade
; loop elsewhere calling Delay(8) runs for ~4.8s on its own. With only
; the 8-bit low byte, elapsed wraps every ~5.1s, so a stale last from a
; different call site could occasionally read back smaller than the true
; gap, delaying "already passed" detection by up to s50 extra ticks
; (confirmed as a real source of felt non-determinism, not just a
; theoretical concern -- the ball's first wait after a level transition
; varied depending on exactly where some unrelated pacing loop had left
; the shared clock). 16 bits (65536 ticks, ~21 minutes) makes elapsed
; exact for any realistic real-world gap between call sites, removing
; that residual coupling entirely rather than merely bounding it.
c64_delay_init .byte 0
c64_delay_last_lo .byte 0
c64_delay_last_hi .byte 0
c64_delay_s50 .byte 0

C64_Delay
    tax                          ; X = s50, the last argument: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    stx c64_delay_s50

    lda c64_delay_init
    bne +
    lda $a2                      ; KERNAL jiffy clock low byte -- alive
                                  ; since this codebase never issues a
                                  ; blanket SEI (see zeropage.asm's own
                                  ; comment on $90-$ff)
    sta c64_delay_last_lo
    lda $a1                      ; jiffy clock middle byte
    sta c64_delay_last_hi
    lda #1
    sta c64_delay_init
+

-   lda $a2
    sec
    sbc c64_delay_last_lo
    tay                           ; stash elapsed's low byte
    lda $a1
    sbc c64_delay_last_hi         ; elapsed's high byte (16-bit subtract, borrow propagated)
    bne +                         ; high byte != 0 -> elapsed >= 256, always >= any s50 (max 255) -> done
    tya
    cmp c64_delay_s50
    bcc -                         ; high byte == 0 and low byte < s50 -> not yet, keep polling
+
    lda $a2
    sta c64_delay_last_lo         ; last = now, for next call
    lda $a1
    sta c64_delay_last_hi

    #stack_return_to_saved_address zp_tmp1_low
.endif

; CIA2 Timer A ($DD04/$DD05 counter+latch, $DD0E control register) --
; CIA1's own Timer A is intentionally left alone, since it's already what
; drives the KERNAL's jiffy-clock IRQ (see C64.Delay's own comment;
; reconfiguring it would break that). See C64.Stopwatch's own doc comment
; for the full design (why CIA2, the ~65536-cycle wrap range, when to use
; this instead of the jiffy clock).
.weak
Flag_Stopwatch_Start = 0
.endweak
.if Flag_Stopwatch_Start

Stopwatch_Start
    #stack_save_return_adress zp_tmp1_low
    lda #$FF
    sta $dd04                   ; latch low
    sta $dd05                   ; latch high
    lda #%00010001               ; START(bit0) + FORCE LOAD(bit4, a one-shot
                                  ; strobe -- loads the counter from the
                                  ; latch right now, regardless of prior
                                  ; state) + CONTINUOUS(bit3=0) + count
                                  ; phi2/system clock, not CNT(bit5=0)
    sta $dd0e
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Stopwatch_Elapsed = 0
.endweak
.if Flag_Stopwatch_Elapsed

; Timer A counts DOWN from $FFFF, and the 6526 doesn't latch the high
; byte when the low byte is read (unlike the VIC-II raster counter), so a
; read can tear if the pair rolls over between the two byte reads --
; read high, read low, read high again, retry until two consecutive high
; reads agree (then the low byte read in between is guaranteed to belong
; to that same high-byte "epoch").
Stopwatch_Elapsed
    #stack_save_return_adress zp_tmp1_low
    lda $dd05
-   sta zp_param0_high
    lda $dd04
    ldx $dd05
    cpx zp_param0_high
    bne -
    sta zp_param0_low            ; coherent pair: zp_param0_low/high = raw (ticks remaining)

    ; Ascending elapsed-cycles value, not the raw countdown: $FFFF - raw,
    ; byte-independent (no borrow between bytes needed -- subtracting from
    ; a byte of all 1-bits is exactly that byte XOR $FF).
    lda zp_param0_low
    eor #$FF
    sta zp_param0_low
    lda zp_param0_high
    eor #$FF
    sta zp_param0_high

    lda zp_param0_high
    pha
    lda zp_param0_low
    pha
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_SetMultiColor = 0
.endweak
.if Flag_Screen_SetMultiColor

Screen_SetMultiColor
    #stack_save_return_adress zp_tmp1_low

    lda VCR2
    ora #%00010000          ; multi-colour mode on
    sta VCR2
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_SetCharBackgroundColor = 0
.endweak
.if Flag_Screen_SetCharBackgroundColor

Screen_SetCharBackgroundColor
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int_x
    #stack_pull_int_y
    txa
    sta $D022, y
    #stack_return_to_saved_address zp_tmp1_low
.endif

; C64.Interrupt (C64Lib/C64.cs) is a parameterless delegate (InterruptHandler,
; not EventHandler -- see that file's comment), and single-subscriber only:
; a second `+=` just overwrites zp_interrupt_address_low/high, same as a
; second call here would. The value arriving here is a bare 2-byte method
; pointer (Compiler/Operands/OperandBase.cs's OpNewObj delegate special
; case + #stack_construct_static_delegate in asm/helper/stack.asm already
; unwrapped `ldnull; ldftn M; newobj ...` down to just that pointer -- no
; heap object, no sender/EventArgs to receive).
.weak
Flag_C64_add_Interrupt = 0
.endweak
.if Flag_C64_add_Interrupt

C64_add_Interrupt
    sei
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_pointer zp_interrupt_address_low
.if Flag_Screen_SetSplit
    ; A raster split (Screen.SetSplit, asm/C64Graphics.asm) must stay first
    ; on the IRQ vector: it calls what it replaced once per frame. So while
    ; one is on, the subscriber is put behind it instead of in front.
    lda graphics_split_active
    beq C64_add_Interrupt_Direct
    lda graphics_split_chain
    sta interrupt_saved_low
    lda graphics_split_chain+1
    sta interrupt_saved_high
    lda #< OnInterrupt
    sta graphics_split_chain
    lda #> OnInterrupt
    sta graphics_split_chain+1
    jmp C64_add_Interrupt_Done
C64_add_Interrupt_Direct
.endif
    lda $0314
    sta interrupt_saved_low
    lda $0315
    sta interrupt_saved_high

    lda #< OnInterrupt
    sta $0314
    lda #> OnInterrupt
    sta $0315
C64_add_Interrupt_Done
    cli
    #stack_return_to_saved_address zp_tmp1_low
.endif

; Dispatches into the subscriber's compiled method -- a single, fixed
; subroutine (never a macro expanded per callsite), so this is the one
; place interrupt-time zero-page safety needs solving, instead of every
; macro in the codebase defending itself individually (the previous
; approach, still visible in git history as SEI/CLI wrapping every
; asm/helper/float.asm and branch.asm macro body -- removed once this
; existed, since it was both narrower than the real problem and actively
; wrong: a macro's own `cli` would have prematurely re-enabled interrupts
; while still inside this handler if that macro were ever called from a
; subscriber's own code).
;
; Saves $01 (the ROM banking register) and the whole transient zero-page
; scratch range before running the subscriber's code, restores it after,
; so the subscriber can safely call into arithmetic/heap/GC/C64Lib/float
; code without corrupting whatever the interrupted mainline code had
; in-flight in that same scratch. See zeropage.asm's
; zp_interrupt_save_start/zp_interrupt_save_len for exactly what's
; covered and why stackPointer/heapPointer are deliberately excluded.
; $01 specifically: if mainline was mid-float-op with BASIC ROM banked in
; (asm/helper/floatBanking.asm's bank_in_basic_rom, $01=$07) when
; interrupted, and the subscriber's own code also does a float op, its
; bank_out_basic_rom would otherwise bank ROM back OUT ($01=$06) while
; the interrupted code is still mid-Float_Add, expecting $01 to still be
; $07 for its own subsequent MOVMF read.
;
; Asm-internal-only (see the note above C64_Set_Screen_Ptr) -- only ever
; reached by C64_add_Interrupt poking its address into the IRQ vector, so
; it just reuses that single caller's own flag directly instead of getting
; one of its own.
.if Flag_C64_add_Interrupt

OnInterrupt
    lda $01
    pha
    ; zp_local4-7 ($49/$4a/$4c/$4d) sit just outside the
    ; zp_interrupt_save_start/len contiguous block above and below
    ; stackPointer ($4b, deliberately never saved -- see that name's own
    ; comment), so they get their own small, explicit push/pop pair here
    ; instead of being folded into the main loop, which would otherwise
    ; need a mid-loop skip for stackPointer. See zp_local0's own comment
    ; in zeropage.asm for why these 4 need protecting here at all.
    lda zp_local0               ; $53, also outside the block
    pha
    lda zp_local4
    pha
    lda zp_local5
    pha
    lda zp_local6
    pha
    lda zp_local7
    pha
    ldx #0
-   lda zp_interrupt_save_start,x
    pha
    inx
    cpx #zp_interrupt_save_len
    bne -
    lda zp_ctor_result
    pha
    lda zp_field_value_low
    pha
    lda zp_field_value_high
    pha
    ; Run the subscriber's frames well above whatever frame the interrupted
    ; code was in the middle of building or tearing down (a prologue
    ; writes its slots before it raises stackPointer, an epilogue reads its
    ; return address after lowering it).
    lda stackPointer
    pha
    clc
    adc #48
    sta stackPointer

    lda #> On_Interrupt_Ret-1
    pha
    lda #< On_Interrupt_Ret-1
    pha
    jmp (zp_interrupt_address_low)
On_Interrupt_Ret
    pla
    sta stackPointer
    pla
    sta zp_field_value_high
    pla
    sta zp_field_value_low
    pla
    sta zp_ctor_result
    ldx #zp_interrupt_save_len-1
-   pla
    sta zp_interrupt_save_start,x
    dex
    bpl -
    pla
    sta zp_local7
    pla
    sta zp_local6
    pla
    sta zp_local5
    pla
    sta zp_local4
    pla
    sta zp_local0
    pla
    sta $01
    jmp (interrupt_saved_low)
    rti
.endif

; Read-modify-write, touching only DEN (bit 4) -- NOT a flat "$d011 = $0B/
; $1B" overwrite like this pair used to be (that was safe only as long as
; nothing else in this codebase ever wrote $d011; asm/C64Graphics.asm's
; Screen_EnableBitmapMode now sets bit 5, BMM, which a flat overwrite here
; would silently clear back off). Preserves BMM/ECM/RSEL/YSCROLL either way.
.weak
Flag_Screen_BeginUpdate = 0
.endweak
.if Flag_Screen_BeginUpdate

Screen_BeginUpdate:
    #stack_save_return_adress zp_tmp1_low
    lda $d011
.if Flag_Screen_SetSplit
    and #%01101111          ; also keep the raster compare's bit 8 clear -- see Graphics_SplitIrq
.else
    and #%11101111
.endif
    sta $d011
    #stack_return_to_saved_address zp_tmp1_low
.endif

.weak
Flag_Screen_EndUpdate = 0
.endweak
.if Flag_Screen_EndUpdate

Screen_EndUpdate:
    #stack_save_return_adress zp_tmp1_low
    lda $d011
.if Flag_Screen_SetSplit
    and #%01111111
.endif
    ora #%00010000
    sta $d011
    #stack_return_to_saved_address zp_tmp1_low
.endif

.include "./c64sprite.asm"
.include "./c64Joystick.asm"
.include "./C64Sound.asm"
.if !KERNAL_RAM
.include "./C64Music.asm"
.endif
.include "./C64Disk.asm"
.include "./c64Keys.asm"
.include "./C64Debug.asm"
.include "./C64Graphics.asm"
