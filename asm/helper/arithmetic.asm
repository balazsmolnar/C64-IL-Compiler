; "_tail" macros: everything AFTER an op's own operand-pulling, unchanged
; from the combined macros below -- split out purely so
; ILMethodIntOperandFusionOptimizer's fused operand classes
; (Compiler/Operands/OperandIntFusion.cs) can reuse the exact same
; computation after copying each operand directly into place themselves,
; without duplicating this logic. A zero-cost refactor: the non-fused
; macros below still just chain straight into their own "_tail", so their
; expansion is byte-for-byte identical to before.
add16_tail .macro
    clc
    lda zp_param2_low
    adc zp_param1_low
    sta zp_param2_low
    lda zp_param2_high
    adc zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

add16 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high

    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #add16_tail
.endm

; ---------------------------------------------------------------------------
; 16-bit add / subtract straight from where the operands are to where the
; result goes (ILMethodIntOperandFusionOptimizer, OpFusedInt16Direct and
; OpFusedInt16Stack), instead of add16's copy of both into zp_param1/2 and
; a push of the result: 14-17 bytes where that is 32 and more.
;
; An operand is a pair (kind, v): kind 0 = the constant v, kind 1 = the
; 16-bit local or parameter at rel_pos v (localsStack.asm's ls_op: a static
; frame slot from 256 up, else localsStack,y). `sub` is 0 to add, 1 to
; subtract (a - b). X is used to hold the low byte of a pushed result.
; ---------------------------------------------------------------------------

; One byte (k = 0 low, 1 high) of an operand, as the operand of `op`.
arith16_byte .macro op, kind, v, k
  .if \kind == 0
    .if \k == 0
      \op #<(\v)
    .else
      \op #>(\v)
    .endif
  .else
    #ls_op \op, \v, \k
  .endif
.endm

; Y = stackPointer if either operand is a local in a dynamic frame.
arith16_ldy .macro akind, a, bkind, b
  .if (\akind == 1 && \a < 256) || (\bkind == 1 && \b < 256)
    ldy stackPointer
  .endif
.endm

arith16_carry .macro sub
  .if \sub
    sec
  .else
    clc
  .endif
.endm

arith16_op .macro sub, kind, v, k
  .if \sub
    #arith16_byte sbc, \kind, \v, \k
  .else
    #arith16_byte adc, \kind, \v, \k
  .endif
.endm

; a + b / a - b, both operands a constant or a local: the result on the
; evaluation stack.
arith16_direct .macro sub, akind, a, bkind, b
    #arith16_ldy \akind, \a, \bkind, \b
    #arith16_carry \sub
    #arith16_byte lda, \akind, \a, 0
    #arith16_op \sub, \bkind, \b, 0
    tax
    #arith16_byte lda, \akind, \a, 1
    #arith16_op \sub, \bkind, \b, 1
    pha
    txa
    #stack_push_tos
.endm

; The same, the result stored in the 16-bit local at rel_pos dest. A local
; in a static frame changed by a constant below 256 (x += 2) only touches
; its high byte on a carry.
arith16_store .macro sub, akind, a, bkind, b, dest
  .if \akind == 1 && \a == \dest && \dest >= 256 && \bkind == 0 && (\b) >= 0 && (\b) < 256
    #arith16_carry \sub
    #ls_op lda, \dest, 0
    #arith16_op \sub, 0, \b, 0
    #ls_op sta, \dest, 0
    .if \sub
      bcs +
      #ls_op dec, \dest, 1
    .else
      bcc +
      #ls_op inc, \dest, 1
    .endif
+
  .else
    .if (\akind == 1 && \a < 256) || (\bkind == 1 && \b < 256) || \dest < 256
      ldy stackPointer
    .endif
    #arith16_carry \sub
    #arith16_byte lda, \akind, \a, 0
    #arith16_op \sub, \bkind, \b, 0
    #ls_op sta, \dest, 0
    #arith16_byte lda, \akind, \a, 1
    #arith16_op \sub, \bkind, \b, 1
    #ls_op sta, \dest, 1
  .endif
.endm

; [a 16-bit value on the evaluation stack] + b / - b, b a constant or a
; local: the result back on the stack.
arith16_stack .macro sub, bkind, b
    #arith16_ldy 0, 0, \bkind, \b
    #stack_pull_int_a
    #arith16_carry \sub
    #arith16_op \sub, \bkind, \b, 0
    tax
    pla
    #arith16_op \sub, \bkind, \b, 1
    pha
    txa
    #stack_push_tos
.endm

; A 16-bit variable (its two bytes at lo and hi) changed by a constant below
; 256: the high byte only on a carry (Compiler/DirectOperands.cs).
add16_small .macro lo, hi, value
  .if (\value) == 1
    inc \lo
    bne +
  .else
    clc
    lda \lo
    adc #\value
    sta \lo
    bcc +
  .endif
    inc \hi
+
.endm

sub16_small .macro lo, hi, value
    sec
    lda \lo
    sbc #\value
    sta \lo
    bcs +
    dec \hi
+
.endm

add8_tail .macro
    clc
    adc zp_param1_low
    #stack_push_tos
.endm

add8 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int_a

    #add8_tail
.endm

sub8_tail .macro
    sec
    sbc zp_param1_low
    #stack_push_tos
.endm

sub8 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int_a

    #sub8_tail
.endm

sub16_tail .macro
    sec
    lda zp_param2_low
    sbc zp_param1_low
    sta zp_param2_low
    lda zp_param2_high
    sbc zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

sub16 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high

    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #sub16_tail
.endm

; The 6502 has no hardware multiply -- both of these are the standard
; shift-and-add algorithm, unrolled into a counted loop. They only ever
; produce the *truncated* low N bits of the product (8 bits for mul8, 16
; for mul16), which is all this compiler's arithmetic ever keeps anyway
; (see add8/sub8 above discarding carry the same way). Truncated
; multiplication is bit-identical for signed and unsigned operands (it's
; modular arithmetic mod 2^N either way), so one implementation serves
; both int and uint -- no _unsigned variant needed, unlike the compares.
mul8_tail .macro
    jsr Multiply8                  ; asm/helper/division.asm
    #stack_push_tos
.endm

mul8 .macro
    #stack_pull_int zp_param1_low  ; one operand, shifted right a bit at a time
    #stack_pull_int_a
    sta zp_param2_low              ; other operand, doubled a bit at a time
    #mul8_tail
.endm

; Needs a genuine third register pair for the accumulator: zp_param1 and
; zp_param2 both stay busy all the way through the loop (one shifting
; right for the next bit, one doubling for the next partial product), so
; unlike mul8 the running total can't just live in A. zp_param0 isn't
; used anywhere else in arithmetic.asm -- see zeropage.asm's ownership
; comment for this macro's entry there.
mul16_tail .macro
    jsr Multiply16                 ; asm/helper/division.asm
    lda zp_param0_high
    #stack_push_int_a
    #stack_push_var zp_param0_low
.endm

mul16 .macro
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #mul16_tail
.endm

; Compile-time-constant multiply by a power of two (ILMethodMulConstOptimizer,
; x*1 up to x*128), as a fixed, unrolled shift with no runtime loop at all --
; unlike #shift_left, whose count is a runtime stack value it has to loop on.
mul_shift_const8 .macro shift
    #stack_pull_int_a
    .if \shift > 0
    .rept \shift
        asl
    .next
    .endif
    #stack_push_tos
.endm

mul_shift_const16 .macro shift
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    .if \shift >= 8
    ; x << (8 + n): the low byte, shifted n more, becomes the high byte.
    lda zp_param1_low
    .rept \shift - 8
        asl
    .next
    #stack_push_int_a
    lda #0
    #stack_push_tos
    .elsif \shift >= 6
    ; x << 6 or 7 = (x << 8) >> (8 - shift): the three bytes x_high, x_low,
    ; 0 shifted right twice or once; the result is the lower two. (Fewer
    ; bytes from 6 on than 4 for every asl/rol pair.)
    lda #0
    .rept 8 - \shift
        lsr zp_param1_high
        ror zp_param1_low
        ror a
    .next
    sta zp_param1_high          ; the result's low byte
    lda zp_param1_low
    #stack_push_int_a
    #stack_push_var zp_param1_high
    .else
    .if \shift > 0
    .rept \shift
        asl zp_param1_low
        rol zp_param1_high
    .next
    .endif
    lda zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param1_low
    .endif
.endm

; Unsigned divide / remainder by a constant 3..255 that is not a power of
; two (ILMethodDivConstOptimizer). Each divisor used gets its own routine,
; DivConst8_<d> / DivConst16_<d>, emitted once into generated.asm by the
; compiler (div_const8_body / div_const16_body below): a shift-subtract loop
; with the divisor as an immediate operand, the quotient bits rotated into
; the dividend's own bytes, and the first bits of the dividend -- which can
; never reach the divisor -- shifted in without a compare. About 40% faster
; than the general Divide16Core. Quotient in zp_param2, remainder in A.
div_const8 .macro d
    #stack_pull_int zp_param2_low
    jsr DivConst8_\d
    #stack_push_var zp_param2_low
.endm

rem_const8 .macro d
    #stack_pull_int zp_param2_low
    jsr DivConst8_\d
    #stack_push_tos
.endm

div_const16 .macro d
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    jsr DivConst16_\d
    lda zp_param2_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

rem_const16 .macro d
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    jsr DivConst16_\d
    tax
    lda #0
    #stack_push_int_a
    txa
    #stack_push_int_a
.endm

; One byte of the dividend (\byte, in zero page) through the loop: A holds
; the running remainder (< d) on entry and exit, C must be clear on entry
; and is clear on exit, \byte ends up holding that byte of the quotient.
; \skip leading bits are only shifted in: valid while the remainder is still
; known to stay below d (the top bits of the dividend's first byte).
div_const_byte .macro byte, d, skip
    .if \skip > 0
    ldx #\skip
-   asl \byte
    rol a
    dex
    bne -
    .endif
    ldx #8 - \skip
-   rol \byte               ; next dividend bit out, last quotient bit in
    rol a
    bcs +                   ; 9-bit remainder: certainly >= d
    cmp #\d
    bcc ++                  ; quotient bit 0 (C clear)
+   sbc #\d
    sec                     ; quotient bit 1
+   dex
    bne -
    rol \byte               ; the last quotient bit (C ends clear: it was 0 on entry)
.endm

div_const8_body .macro d, skip
    lda #0
    clc
    #div_const_byte zp_param2_low, \d, \skip
    rts
.endm

div_const16_body .macro d, skip
    lda #0
    clc
    #div_const_byte zp_param2_high, \d, \skip
    #div_const_byte zp_param2_low, \d, 0
    rts
.endm

; Unsigned remainder by a power of two up to 256: a mask.
rem_mask8 .macro mask
    #stack_pull_int_a
    and #\mask
    #stack_push_tos
.endm

rem_mask16 .macro mask
    #stack_pull_int_a
    and #<\mask
    tax
    #stack_pull_int_a           ; the high byte: always 0 for a mask below 256
    lda #0
    #stack_push_int_a
    txa
    #stack_push_int_a
.endm

; Compile-time-constant UNSIGNED divide by a power of two
; (ILMethodDivConstOptimizer only ever emits shift=0/1/2, for
; x/1, x/2, x/4), as a fixed, unrolled logical right shift -- same
; mirrored-direction idea as mul_shift_const8/16 above, but ONLY valid
; for unsigned operands: lsr/ror zero-fill from the top regardless of
; the operand's own sign bit, which matches truncating division exactly
; for an unsigned value (no sign to get wrong), but silently corrupts a
; negative signed one into an unrelated large positive number instead
; (not merely a rounding difference). ILMethodDivConstOptimizer's own
; comment is the single source of truth for why it only ever matches
; Div_un, never the signed Div, for exactly this reason.
div_shift_const8 .macro shift
    #stack_pull_int_a
    .if \shift > 0
    .rept \shift
        lsr
    .next
    .endif
    #stack_push_tos
.endm

; x >> n of a signed value (int, sbyte, long: Shr), by a constant: an
; arithmetic shift, the sign bit copied in from the left (cmp #$80 sets C to
; it), so a negative value stays negative (-8 >> 1 = -4). ILMethodMulConstOptimizer.
sar_shift_const8 .macro shift
    #stack_pull_int_a
    .rept \shift
        cmp #$80
        ror
    .next
    #stack_push_tos
.endm

sar_shift_const16 .macro shift
    .if \shift >= 8
    ; The high byte, shifted n - 8 more, is the low byte; the high byte is
    ; the sign: asl moves it into C, and 0 + $ff + C is 0 for a negative
    ; value, $ff otherwise, inverted by the eor.
    #stack_pull_int_a
    #stack_pull_int_a
    .rept \shift - 8
        cmp #$80
        ror
    .next
    tax
    asl
    lda #0
    adc #$ff
    eor #$ff
    pha
    txa
    #stack_push_tos
    .elsif \shift >= 5
    ; x >> n is x << (8 - n) without its low byte: one left shift moves the
    ; sign into C (made the third byte as above), 7 - n more shift all three.
    #stack_pull_int zp_param1_low
    #stack_pull_int_a
    asl zp_param1_low
    rol
    sta zp_param1_high
    lda #0
    adc #$ff
    eor #$ff
    .rept 7 - \shift
        asl zp_param1_low
        rol zp_param1_high
        rol
    .next
    #stack_push_int_a
    #stack_push_var zp_param1_high
    .else
    #stack_pull_int zp_param1_low
    #stack_pull_int_a
    .rept \shift
        cmp #$80
        ror
        ror zp_param1_low
    .next
    #stack_push_int_a
    #stack_push_var zp_param1_low
    .endif
.endm

div_shift_const16 .macro shift
    .if \shift >= 8
    ; x / 2^(8+n): the high byte, shifted n more, and a zero high byte.
    #stack_pull_int_a
    #stack_pull_int_a
    .rept \shift - 8
        lsr
    .next
    tax
    lda #0
    pha
    txa
    #stack_push_tos
    .elsif \shift == 7
    ; x << 1 without its low byte.
    #stack_pull_int_a
    asl
    #stack_pull_int_a
    rol
    tax
    lda #0
    rol
    pha
    txa
    #stack_push_tos
    .else
    #stack_pull_int zp_param1_low
    #stack_pull_int_a
    .rept \shift
        lsr
        ror zp_param1_low
    .next
    #stack_push_int_a
    #stack_push_var zp_param1_low
    .endif
.endm

negate16 .macro

    ; 16-bit pull/push (stack_pull_int/stack_push_var are the 8-bit ones: with
    ; them a long's high byte never came off the stack, so -x was wrong)
    #stack_pull_int16 zp_param2_low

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
    #stack_push_var16 zp_param2_low
.endm

; Bitwise complement (C#'s ~x). Like every macro here it costs nothing unless a
; program actually uses it.
not8 .macro
    #stack_pull_int_a
    eor #$FF
    #stack_push_tos
.endm

not16 .macro
    #stack_pull_int16 zp_param2_low
    lda zp_param2_high
    eor #$FF
    sta zp_param2_high
    lda zp_param2_low
    eor #$FF
    sta zp_param2_low
    #stack_push_var16 zp_param2_low
.endm

negate8 .macro

    #stack_pull_int_a

    eor #$FF
    clc
    adc #$1
    #stack_push_tos
.endm

compareLess16 .macro
; signed 16-bit a < b. zp_param2_low/zp_param2_high = a (low/high), zp_param1_low/zp_param1_high = b (low/high).
; Full 16-bit subtract (a - b) via chained CMP/SBC, with the standard
; overflow-corrected N-flag check for a signed result (a plain CMP/BCC
; chain, as used by the _unsigned16 variants below, is only valid for
; unsigned comparison). Relies on SBC's V flag being computed correctly
; (see SimpleEmulator/Emulator.cs ADC/SBC cases, fixed alongside this).
        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high

        ldx #0
        lda zp_param2_low
        cmp zp_param1_low
        lda zp_param2_high
        sbc zp_param1_high
        bvc +
        eor #$80
+       bpl l1
        inx
l1
        #stack_push_int_x
.endm

compareGreater16 .macro
; signed 16-bit a > b, implemented as signed (b - a) < 0. See compareLess16.
        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high

        ldx #0
        lda zp_param1_low
        cmp zp_param2_low
        lda zp_param1_high
        sbc zp_param2_high
        bvc +
        eor #$80
+       bpl l1
        inx
l1
        #stack_push_int_x
.endm

compareGreater_unsigned16 .macro

        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high

        ldx #0
        lda zp_param1_high
        cmp zp_param2_high
        bcc +
        bne l1
        lda zp_param1_low
        cmp zp_param2_low
        bcs l1
+       inx
l1      
        #stack_push_int_x
.endm

compareLess_unsigned16 .macro

        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high
        ; #stack_pull_int zp_param2_high ends on "pla / sta zp_param2_high" -- A already holds
        ; that value, so no need to reload it before the compare below.

        ldx #0
        cmp zp_param1_high
        bcc +
        bne l1
        lda zp_param2_low
        cmp zp_param1_low
        bcs l1
+       inx
l1      
        #stack_push_int_x
.endm

compareLess8 .macro
        #stack_pull_int zp_param2_low
        #stack_pull_int_a
        sec
        sbc zp_param2_low
        #bool_after_sbc_less
        #stack_push_tos
.endm

compareLess_unsigned8 .macro 
        #stack_pull_int zp_param2_low
        #stack_pull_int_a

        ldx #0
        cmp zp_param2_low
        bcs +
        inx
+        txa
         #stack_push_tos
.endm

compareGreater8 .macro
        #stack_pull_int zp_param2_low
        #stack_pull_int_a
        clc                 ; a - b - 1: negative for a <= b
        sbc zp_param2_low
        #bool_after_sbc_less
        eor #1
        #stack_push_tos
.endm

compareGreater_const8 .macro value
        #stack_pull_int_a
  .if ((\value) & $ff) == $7f   ; (nothing is > 127)
        lda #0
  .else
        #bool_a_less_const \value + 1
        eor #1
  .endif
        #stack_push_tos
.endm

compareGreater_unsigned8 .macro 
        #stack_pull_int zp_param2_low
        #stack_pull_int_a

        ldx #0
        cmp zp_param2_low
        bcc +
        beq +
        inx
+       txa
        #stack_push_tos
.endm

compareGreater_unsigned_const8 .macro value
        #stack_pull_int_a

        ldx #0
        cmp #\value
        bcc +
        beq +
        inx
+       txa
        #stack_push_tos
.endm

compareLess_const8 .macro value
        #stack_pull_int_a
        #bool_a_less_const \value
        #stack_push_tos
.endm

compareLess_unsigned_const8 .macro value
        #stack_pull_int_a

        ldx #0
        cmp #\value
        bcs +
        inx
+       txa
        #stack_push_tos
.endm

compareEqual16 .macro 
        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high

        ldx #0
        lda zp_param1_low
        cmp zp_param2_low
        bne +
        lda zp_param1_high
        cmp zp_param2_high
        bne +
        inx
+
        #stack_push_int_x 
.endm

compareEqual8 .macro
        #stack_pull_int zp_param2_low
        #stack_pull_int_a

        ldx #0
        cmp zp_param2_low
        bne +
        inx
+
        txa
        #stack_push_tos
.endm

compareEqual_const8 .macro value
        #stack_pull_int_a

        ldx #0
        cmp #\value
        bne +
        inx
+
        txa
        #stack_push_tos
.endm

; x << n / x >> n by a count only known at run time. A count of 0 leaves
; the value as it is (the loop would otherwise run 256 times).
shift_left8 .macro 

    #stack_pull_int_x
    #stack_pull_int_a
    cpx #0
    beq +
-   asl
    dex
    bne -
+
    #stack_push_int_a
.endm

shift_right8 .macro 

    #stack_pull_int_x
    #stack_pull_int_a
    cpx #0
    beq +
-   lsr
    dex
    bne -
+
    #stack_push_int_a
.endm

; The same for a signed value (int, sbyte): an arithmetic shift.
shift_right_signed8 .macro

    #stack_pull_int_x
    #stack_pull_int_a
    cpx #0
    beq +
-   cmp #$80
    ror
    dex
    bne -
+
    #stack_push_int_a
.endm

; And/Or/Xor. The "_tail" macros (first operand in A, second in
; zp_param1_low; 16-bit: first in zp_param2_low/high, second in
; zp_param1_low/high) are what ILMethodIntOperandFusionOptimizer's fused
; operand copies (OpFusedIntBinOp) chain into, same as add8_tail above.
;
; The "_const" macros take the second operand as an assembly-time constant
; (OpFusedIntConstOp): "and8_const c" works on the value already on the
; stack (pla / and #c / pha: 4 bytes instead of pushing c and calling and8,
; 10), "and8_const_tail c" on a first operand already in A. and_imm8 &
; co. are the byte operation itself: an identity constant (and #$ff, ora
; #0, eor #0) emits nothing and an absorbing one (and #0, ora #$ff) a plain
; lda, so the 16-bit forms only touch the bytes the constant changes.

and_imm8 .macro value
  .if ((\value) & $ff) == 0
    lda #0
  .elsif ((\value) & $ff) != $ff
    and #<(\value)
  .endif
.endm

ora_imm8 .macro value
  .if ((\value) & $ff) == $ff
    lda #$ff
  .elsif ((\value) & $ff) != 0
    ora #<(\value)
  .endif
.endm

eor_imm8 .macro value
  .if ((\value) & $ff) != 0
    eor #<(\value)
  .endif
.endm

; A byte the constant leaves unchanged: and with $ff, or/xor with 0.
logic_identity8 .function op, value
.endf (op == 0 && ((value) & $ff) == $ff) || (op != 0 && ((value) & $ff) == 0)

; Shared body of and16_const/or16_const/xor16_const (op: 0 and, 1 or,
; 2 xor). The value's low byte is on top of the stack, its high byte below
; it; only the bytes the constant changes are touched.
logic16_const .macro op, value
  .if logic_identity8(\op, (\value) >> 8)
    ; high byte unchanged: only the top byte
    pla
    #logic_imm8 \op, \value
    pha
  .elsif logic_identity8(\op, \value)
    ; low byte unchanged: only the byte below the top
    tsx
    .if (\op == 0 && ((\value) & $ff00) == 0) || (\op == 1 && ((\value) & $ff00) == $ff00)
      #logic_imm8 \op, (\value) >> 8
    .else
      lda $102,x
      #logic_imm8 \op, (\value) >> 8
    .endif
    sta $102,x
  .else
    pla
    #logic_imm8 \op, \value
    sta zp_param1_low
    pla
    #logic_imm8 \op, (\value) >> 8
    pha
    lda zp_param1_low
    pha
  .endif
.endm

logic_imm8 .macro op, value
  .if \op == 0
    #and_imm8 \value
  .elsif \op == 1
    #ora_imm8 \value
  .else
    #eor_imm8 \value
  .endif
.endm

and8_tail .macro
    and zp_param1_low
    #stack_push_tos
.endm

and8 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int_a

    #and8_tail
.endm

and8_const_tail .macro value
    #and_imm8 \value
    #stack_push_tos
.endm

and8_const .macro value
    #stack_pull_int_a
    #and8_const_tail \value
.endm

and16_tail .macro
    lda zp_param2_low
    and zp_param1_low
    sta zp_param2_low
    lda zp_param2_high
    and zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

; and8 had no 16-bit counterpart before Or/Xor were added alongside it here --
; `long & long`/`ulong & ulong` would have hit the exact same undefined-
; symbol assembler error the missing or16/xor16 would have, so this closes
; that gap too while giving And the same 8/16 coverage Or/Xor get below.
and16 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high

    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #and16_tail
.endm

and16_const .macro value
    #logic16_const 0, \value
.endm

or8_tail .macro
    ora zp_param1_low
    #stack_push_tos
.endm

or8 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int_a

    #or8_tail
.endm

or8_const_tail .macro value
    #ora_imm8 \value
    #stack_push_tos
.endm

or8_const .macro value
    #stack_pull_int_a
    #or8_const_tail \value
.endm

or16_tail .macro
    lda zp_param2_low
    ora zp_param1_low
    sta zp_param2_low
    lda zp_param2_high
    ora zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

or16 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high

    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #or16_tail
.endm

or16_const .macro value
    #logic16_const 1, \value
.endm

xor8_tail .macro
    eor zp_param1_low
    #stack_push_tos
.endm

xor8 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int_a

    #xor8_tail
.endm

xor8_const_tail .macro value
    #eor_imm8 \value
    #stack_push_tos
.endm

xor8_const .macro value
    #stack_pull_int_a
    #xor8_const_tail \value
.endm

xor16_tail .macro
    lda zp_param2_low
    eor zp_param1_low
    sta zp_param2_low
    lda zp_param2_high
    eor zp_param1_high
    #stack_push_int_a
    #stack_push_var zp_param2_low
.endm

xor16 .macro

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high

    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    #xor16_tail
.endm

xor16_const .macro value
    #logic16_const 2, \value
.endm

conv_8_16 .macro

    #stack_pull_int_x
    lda #0
    stack_push_int_a
    txa
    #stack_push_tos

.endm

; Conv_i8 of a signed 1-byte value (int, sbyte): the high byte copies its
; sign bit (Compiler/Operands/OperandConv.cs's OpConv_8_16).
conv_i8_16 .macro

    #stack_pull_int_x
    lda #0
    cpx #$80
    bcc +
    lda #$ff
+   #stack_push_int_a
    txa
    #stack_push_tos

.endm

conv_16_8 .macro

    #stack_pull_int_x
    #stack_pull_int_a
    txa
    #stack_push_tos
.endm