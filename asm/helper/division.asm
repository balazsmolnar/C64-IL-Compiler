; ============================================================================
; Integer division/modulo -- Div/Div_un/Rem/Rem_un (Compiler/CommandMap.cs
; maps all four straight to OpArithmetic2, same as Add/Sub/Mul; its own
; SizeSuffix picks "8"/"16" the same way it already does for those).
;
; Real subroutines, not macros with an inline loop the way mul8/mul16 are --
; unlike those, division needs its shift-subtract loop reachable from EIGHT
; distinct call shapes (div/rem x signed/unsigned x 8/16-bit), and the
; signed wrappers need MULTIPLE separate conditional two's-complement
; negations in one expansion; keeping each as its own real subroutine
; (jsr'd, `.macro`'s automatic per-expansion scoping isn't needed since
; these are defined once) avoids both the code-size blowup of inlining the
; loop at every call site and the risk of 64tass's anonymous +/- labels
; between the two source files (../ arithmetic.asm is macro-only and lives
; in the pre-#start_at, no-real-code zone -- see this file's own .include
; comment in ProgramEntry.asm/UnitTestEntry.asm for why division needs to
; sit here instead, alongside float.asm, rather than in arithmetic.asm
; resolving to the wrong target across several negations in the same macro
; expansion (see git history for the specific bug this replaced).
;
; Signed division truncates toward zero and the remainder takes the
; dividend's sign (or is zero) -- matches C#/.NET's own int/long division
; semantics, and is what these signed wrappers implement: negate both
; operands to their unsigned magnitude, run the shared unsigned core, then
; correct the quotient's sign (negative iff exactly one operand was
; negative) or the remainder's sign (negative iff the dividend was).
; -128/-32768 (this compiler's int/long minimums) negate to themselves
; (two's complement has no positive counterpart for the minimum value) --
; not specially guarded, same as this codebase's other silent-overflow
; arithmetic (add8/sub8/etc in arithmetic.asm).
;
; Division by zero is undefined (whatever the raw shift-subtract loop
; produces -- for the unsigned core that's a quotient of all 1-bits and
; the dividend itself as the remainder, since every trial subtraction
; against a zero divisor always succeeds), not guarded against or thrown
; -- this compiler has no exceptions, consistent with every other
; arithmetic op here never checking for overflow either.
; ============================================================================

; Unsigned 8-bit divide. Input: zp_param2_low = dividend, zp_param1_low =
; divisor. Output: zp_param2_low = quotient, zp_param0_low = remainder.
; Standard shift-subtract restoring division: each iteration shifts the
; next dividend bit out of zp_param2_low (via asl) and into the remainder
; (via rol A), then subtracts the divisor if it fits, recording that as
; the new quotient bit. The "inc zp_param2_low to set the quotient bit"
; step is safe because the asl immediately above it always clears that
; same (now-vacated) bit first.
Divide8Core .proc
    lda #0
    ldx #8
-   asl zp_param2_low
    rol
    cmp zp_param1_low
    bcc +
    sbc zp_param1_low
    inc zp_param2_low
+   dex
    bne -
    sta zp_param0_low
    rts
  .pend

; Same algorithm as Divide8Core, widened to 16 bits -- one logical 32-bit
; left-rotate-with-carry-in per iteration across all four bytes (dividend
; low/high, remainder low/high), extracting the dividend's MSB into the
; remainder's LSB each time. The trial subtraction (sec/sbc chain, using Y
; to hold the low-byte result until the high-byte SBC's final carry says
; whether to commit) is the standard 16-bit "subtract first, keep the
; result only if it didn't borrow" idiom -- avoids computing the subtract
; twice (once to check, once to commit).
; Input: zp_param2_low/high = dividend, zp_param1_low/high = divisor.
; Output: zp_param2_low/high = quotient, zp_param0_low/high = remainder.
;
; Fast paths (same results, fewer cycles): a divisor below 256 keeps the
; remainder in A (about 30 cycles per bit instead of 45), and a dividend
; below 256 skips its eight leading zero bits.
Divide16Core .proc
    lda #0
    sta zp_param0_low
    sta zp_param0_high
    ldx zp_param1_high
    bne Divide16Core_Wide
    ldx #16
    ldy zp_param2_high
    bne Divide16Core_Narrow
    ldy zp_param2_low           ; dividend < 256: start 8 bits in
    sty zp_param2_high
    sta zp_param2_low
    ldx #8
Divide16Core_Narrow:
    ; A = remainder (the bit shifted out of it, if any, means it is >= 256
    ; and so certainly >= the divisor; sbc then wraps to the right value)
-   asl zp_param2_low
    rol zp_param2_high
    rol a
    bcs +
    cmp zp_param1_low
    bcc ++
+   sbc zp_param1_low
    inc zp_param2_low
+   dex
    bne -
    sta zp_param0_low
    rts
Divide16Core_Wide:
    ldx #16
-   asl zp_param2_low
    rol zp_param2_high
    rol zp_param0_low
    rol zp_param0_high
    sec
    lda zp_param0_low
    sbc zp_param1_low
    tay
    lda zp_param0_high
    sbc zp_param1_high
    bcc +
    sta zp_param0_high
    sty zp_param0_low
    inc zp_param2_low
+   dex
    bne -
    rts
  .pend

; Unconditionally two's-complement-negates zp_param2_low in place -- used by
; div8/rem8's signed wrappers for the FINAL sign-correction step. That step
; must always flip the sign (Divide8Core's raw result is always a positive
; magnitude, and the final result needs to become negative whenever the
; php/plp-carried flag says so), unlike NegateParam2If8Negative below (which
; is a no-op on an already-positive value) -- reusing the conditional
; version here was the actual bug this replaced: it silently did nothing
; because the quotient/remainder coming out of Divide8Core is never
; negative, so "negate only if negative" never fired (see git history).
NegateParam2_8 .proc
    lda zp_param2_low
    eor #$FF
    clc
    adc #$1
    sta zp_param2_low
    rts
  .pend

; Conditionally two's-complement-negates zp_param2_low in place (only if
; currently negative) -- used by div8/rem8's signed wrappers to convert the
; dividend to its unsigned magnitude before Divide8Core. Real subroutine
; rather than inlined in div8/rem8 directly so each of their several
; negation points can share one already-correct implementation instead of
; repeating (and risking a copy/paste mistake in) the same few instructions.
NegateParam2If8Negative .proc
    lda zp_param2_low
    bmi +
    rts
+   eor #$FF
    clc
    adc #$1
    sta zp_param2_low
    rts
  .pend

; Same as above, for zp_param1_low (the divisor) -- div8/rem8 need both
; operands negated independently before Divide8Core sees them.
NegateParam1If8Negative .proc
    lda zp_param1_low
    bmi +
    rts
+   eor #$FF
    clc
    adc #$1
    sta zp_param1_low
    rts
  .pend

; 16-bit counterpart of NegateParam2_8 above -- unconditional, for div16/
; rem16's final sign-correction step.
NegateParam2_16 .proc
    lda zp_param2_high
    eor #$FF
    sta zp_param2_high
    lda zp_param2_low
    eor #$FF
    clc
    adc #$1
    bcc +
    inc zp_param2_high
+   sta zp_param2_low
    rts
  .pend

; 16-bit counterparts of the two conditional negates above, same two's-
; complement sequence negate16 (arithmetic.asm) uses, just conditional and
; operating in place rather than pulled from/pushed to the eval stack.
NegateParam2If16Negative .proc
    lda zp_param2_high
    bmi +
    rts
+   eor #$FF
    sta zp_param2_high
    lda zp_param2_low
    eor #$FF
    clc
    adc #$1
    bcc +
    inc zp_param2_high
+   sta zp_param2_low
    rts
  .pend

NegateParam1If16Negative .proc
    lda zp_param1_high
    bmi +
    rts
+   eor #$FF
    sta zp_param1_high
    lda zp_param1_low
    eor #$FF
    clc
    adc #$1
    bcc +
    inc zp_param1_high
+   sta zp_param1_low
    rts
  .pend

div_unsigned8 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param2_low
    jsr Divide8Core
    #stack_push_var zp_param2_low
.endm

rem_unsigned8 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param2_low
    jsr Divide8Core
    #stack_push_var zp_param0_low
.endm

; php/plp carries the sign decision (the N flag from the eor below) across
; the jsr calls -- both Divide8Core and the Negate* subroutines only ever
; push/pop the hardware stack in matched jsr/rts pairs, so a php pushed
; before them and popped after stays correctly aligned.
div8 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param2_low

    lda zp_param2_low
    eor zp_param1_low
    php

    jsr NegateParam2If8Negative
    jsr NegateParam1If8Negative
    jsr Divide8Core

    plp
    bpl +
    jsr NegateParam2_8
+   #stack_push_var zp_param2_low
.endm

rem8 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param2_low

    lda zp_param2_low
    php

    jsr NegateParam2If8Negative
    jsr NegateParam1If8Negative
    jsr Divide8Core

    lda zp_param0_low
    sta zp_param2_low

    plp
    bpl +
    jsr NegateParam2_8
+   #stack_push_var zp_param2_low
.endm

div_unsigned16 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    jsr Divide16Core
    lda zp_param2_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

rem_unsigned16 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    jsr Divide16Core
    lda zp_param0_high
    #stack_push_int_a
    #stack_push_var zp_param0_low
.endm

div16 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param2_high
    eor zp_param1_high
    php

    jsr NegateParam2If16Negative
    jsr NegateParam1If16Negative
    jsr Divide16Core

    plp
    bpl +
    jsr NegateParam2_16
+   lda zp_param2_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

rem16 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param2_high
    php

    jsr NegateParam2If16Negative
    jsr NegateParam1If16Negative
    jsr Divide16Core

    lda zp_param0_low
    sta zp_param2_low
    lda zp_param0_high
    sta zp_param2_high

    plp
    bpl +
    jsr NegateParam2_16
+   lda zp_param2_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

; ============================================================================
; Integer multiply (arithmetic.asm's mul8_tail/mul16_tail jsr here instead
; of expanding their loop at every Mul). Multiply8 stops as soon as the
; remaining multiplier bits are zero, so a small multiplier (a loop index, a
; depth, a percentage) costs a few iterations instead of a fixed 8.
; Touch only A, X and zp_param0..2 -- never Y, never tmpPointer (see
; ILMethodCachedFieldAccessPass's allowlist, which treats integer Mul as
; transparent). .proc: only assembled in a program that multiplies.

; A = zp_param2_low * zp_param1_low (low 8 bits). zp_param1_low and
; zp_param2_low are consumed.
Multiply8 .proc
    lda #0
    ldx zp_param1_low
    beq done
-   lsr zp_param1_low
    bcc +
    clc
    adc zp_param2_low
+   asl zp_param2_low
    ldx zp_param1_low
    bne -
done
    rts
.pend

; zp_param0 = zp_param2 * zp_param1 (low 16 bits, so signed or unsigned).
; zp_param1/zp_param2 are consumed.
;   low1 * low2 in full (8 steps, the product shifted in from the top),
;   + 256 * (high1 * low2 + high2 * low1), of which only the low byte counts.
; A high byte is nearly always 0 or, for a small negative number, $ff = -1:
; nothing to do, or one subtraction. A zero operand returns at once.
Multiply16 .proc
    lda zp_param1_low
    beq low1_zero
check2
    lda zp_param2_low
    beq low2_zero
multiply
    lda zp_param1_low
    lsr a
    sta zp_param0_low           ; C = the multiplier's next bit
    lda #0
    ldx #2
steps
    .rept 4
    bcc +
    clc
    adc zp_param2_low
+   ror a
    ror zp_param0_low
    .next
    dex
    bne steps
    ; A = high byte of low1 * low2
    ldx zp_param1_high
    beq high1_done
    inx
    bne high1_any
    sec                         ; -1
    sbc zp_param2_low
high1_done
    ldx zp_param2_high
    beq done
    inx
    bne high2_any
    sec                         ; -1
    sbc zp_param1_low
done
    sta zp_param0_high
    rts
high1_any
-   lsr zp_param1_high
    bcc +
    clc
    adc zp_param2_low
+   asl zp_param2_low
    ldx zp_param1_high
    bne -
    beq high1_done
high2_any
-   lsr zp_param2_high
    bcc +
    clc
    adc zp_param1_low
+   asl zp_param1_low
    ldx zp_param2_high
    bne -
    beq done
low1_zero
    lda zp_param1_high
    bne check2
    beq zero
low2_zero
    lda zp_param2_high
    bne multiply
zero                            ; A = 0
    sta zp_param0_low
    sta zp_param0_high
    rts
.pend

; ---------------------------------------------------------------------------
; C64Lib.FixedPoint: a signed 16-bit value times an 8-bit fraction, the
; 24-bit product's upper 16 bits (rounded toward 0).
;   Scale256(value, fraction): fraction / 256, 0..255
;   Scale128(value, fraction): fraction / 128, -127..127 (done as twice the
;   magnitude / 256)
; a * b = f(a + b) - f(|a - b|) with f(n) = n * n / 4 (rounded down: a + b
; and a - b are both odd or both even, so what is dropped cancels out). The
; two table pointers start at entry `fraction`, so (pointer),y with Y = a is
; entry a + b. Pointers in the zp_param bank, not patched operands: that bank
; is saved around an interrupt handler, so a handler may call these too.
; ---------------------------------------------------------------------------
.weak
Flag_FixedPoint_Scale256 = 0
Flag_FixedPoint_Scale128 = 0
Flag_Perspective_Project = 0
.endweak
.if Flag_FixedPoint_Scale256 | Flag_FixedPoint_Scale128 | Flag_Perspective_Project

fixed_f_low  = zp_param4_low        ; -> fixed_squares_low + fraction
fixed_f_high = zp_param0_low        ; -> fixed_squares_high + fraction
fixed_sign   = zp_param3_low        ; bit 7: the result is negative
fixed_part   = zp_param3_high
fixed_value  = zp_param2_low

; X = |Y - fraction|
fixed_difference .macro
    tya
    sec
    sbc fixed_f_low
    bcs +
    eor #$FF
    adc #1                          ; (carry clear)
+   tax
.endm

; C64Lib.Perspective.Project(right, down, distance): right and down times
; 160 / distance. The distance is brought to 128..255 (its top bit set) by
; shifting it `persp_shift` places down (or up: below 0); persp_inverse has
; 80 * 256 / that; so a result is value * inverse / 128 shifted down as many.
.if Flag_Perspective_Project
persp_distance = zp_param1_low
persp_shift    = zp_param1_high
persp_middle   = zp_param2_low          ; the product: persp_low, _middle, _high
persp_high     = zp_param2_high
persp_low      = zp_param3_high

Perspective_Project
    sta persp_distance              ; last argument byte: in A (OpCall.ArgInARoutines)
    #stack_save_return_adress zp_tmp1_low
    ldx #0
    pla
    beq _near
-   lsr a
    ror persp_distance
    inx
    tay
    bne -
_near
    lda persp_distance
    bmi _found
    bne _double
    lda #1                          ; 0: nonsense, but no endless loop
_double
    dex
    asl a
    bpl _double
_found
    stx persp_shift
    tay
    lda persp_inverse-128,y
    sta fixed_f_low
    sta fixed_f_high
    lda #>fixed_squares_low
    sta fixed_f_low+1
    lda #>fixed_squares_high
    sta fixed_f_high+1
    #stack_pull_int16 persp_middle
    jsr Perspective_Scale
    sta persp_y
    stx persp_y+1
    #stack_pull_int16 persp_middle
    jsr Perspective_Scale
    sta persp_x
    stx persp_x+1
    #stack_return_to_saved_address zp_tmp1_low

; In: the value in persp_middle/_high. Out: A/X.
Perspective_Scale
    lda persp_high
    sta fixed_sign
    bpl _positive
    sec
    lda #0
    sbc persp_middle
    sta persp_middle
    lda #0
    sbc persp_high
    sta persp_high
_positive
    ldy persp_middle
    #fixed_difference
    sec
    lda (fixed_f_low),y
    sbc fixed_squares_low,x
    sta persp_low
    lda (fixed_f_high),y
    sbc fixed_squares_high,x
    sta persp_middle
    ldy persp_high
    beq _shift
    #fixed_difference
    sec
    lda (fixed_f_low),y
    sbc fixed_squares_low,x
    pha
    lda (fixed_f_high),y
    sbc fixed_squares_high,x
    sta persp_high
    pla
    clc
    adc persp_middle
    sta persp_middle
    bcc _shift
    inc persp_high
_shift
    ldx persp_shift                 ; the upper 16 bits are the product / 256
    dex
    beq _signed
    bmi _up
-   lsr persp_high
    ror persp_middle
    dex
    bne -
    beq _signed
_up
-   asl persp_low
    rol persp_middle
    rol persp_high
    inx
    bne -
_signed
    lda persp_middle
    ldx persp_high
    bit fixed_sign
    bpl +
    eor #$FF
    clc
    adc #1
    tay
    txa
    eor #$FF
    adc #0
    tax
    tya
+   rts

; C# reads these in place (OpCall.LibraryVariables).
persp_x .word 0
persp_y .word 0
persp_inverse
.for i = 128, i < 256, i = i + 1
    .byte (80 * 256 + i / 2) / i
.next
.endif

.if Flag_FixedPoint_Scale256
FixedPoint_Scale256
    sta fixed_f_low                 ; last argument byte: in A (OpCall.ArgInARoutines)
    lda #0
    sta fixed_sign
.if Flag_FixedPoint_Scale128
    beq FixedPoint_Scale
.endif
.endif
.if Flag_FixedPoint_Scale128
FixedPoint_Scale128
    tax
    and #$80
    sta fixed_sign
    beq +
    txa
    eor #$FF
    tax
    inx
+   txa
    asl a
    sta fixed_f_low
.endif

.if Flag_FixedPoint_Scale256 | Flag_FixedPoint_Scale128
FixedPoint_Scale
    #stack_save_return_adress zp_tmp1_low
    #stack_pull_int16 fixed_value
    lda fixed_f_low
    sta fixed_f_high
    lda #>fixed_squares_low
    sta fixed_f_low+1
    lda #>fixed_squares_high
    sta fixed_f_high+1

    lda fixed_value+1
    bpl FixedPoint_Positive
    eor #$FF
    tax
    sec
    lda #0
    sbc fixed_value
    sta fixed_value
    bne +                           ; -$xx00: the complement, + 1
    inx
+   stx fixed_value+1
    lda fixed_sign
    eor #$80
    sta fixed_sign
FixedPoint_Positive

    ; the low byte's product: only its high byte counts
    ldy fixed_value
    #fixed_difference
    lda (fixed_f_low),y
    cmp fixed_squares_low,x
    lda (fixed_f_high),y
    sbc fixed_squares_high,x
    sta fixed_value

    ; + the high byte's
    ldy fixed_value+1
    beq FixedPoint_Signed
    #fixed_difference
    sec
    lda (fixed_f_low),y
    sbc fixed_squares_low,x
    sta fixed_part
    lda (fixed_f_high),y
    sbc fixed_squares_high,x
    tay
    clc
    lda fixed_part
    adc fixed_value
    sta fixed_value
    bcc +
    iny
+   sty fixed_value+1

FixedPoint_Signed
    lda fixed_sign
    bmi FixedPoint_Negative
    lda fixed_value+1
    pha
    lda fixed_value
    pha
    #stack_return_to_saved_address zp_tmp1_low
FixedPoint_Negative
    sec
    lda #0
    sbc fixed_value
    tax
    lda #0
    sbc fixed_value+1
    pha
    txa
    pha
    #stack_return_to_saved_address zp_tmp1_low
.endif

    .align 256
fixed_squares_low
.for i = 0, i < 512, i = i + 1
    .byte <(i * i / 4)
.next
fixed_squares_high
.for i = 0, i < 512, i = i + 1
    .byte >((i * i / 4) & $FFFF)
.next
.endif
