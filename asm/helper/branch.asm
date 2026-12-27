
; branch_true/branch_false default to the 1-byte form (every truthiness test
; here used to be exactly 1 byte: bool, or an ordinary object reference,
; which is a 1-byte object-table handle) -- kept as a bare alias so nothing
; that already names "branch_true"/"branch_false" directly needs to change.
branch_true .macro label
    #branch_true8 \label
.endm

branch_true8 .macro label
    #stack_pull_int_a
    bne \label
.endm

; string is the one reference type wider than 1 byte (a real 2-byte
; pointer, not an object-table handle -- TypeExtensions.GetStorageBytes),
; so `if (s == null)`/`if (s != null)` (which Roslyn compiles straight to
; brtrue.s/brfalse.s on s, no Ceq involved) need a 2-byte truthiness test:
; nonzero if EITHER byte is nonzero. zp_tmp3 is scratch, dead between any
; two compiler-emitted instructions (asm/helper/zeropage.asm).
branch_true16 .macro label
    #stack_pull_int_a
    sta zp_tmp3
    #stack_pull_int_a
    ora zp_tmp3
    bne \label
.endm

branch_equal8 .macro label 
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    beq \label
.endm

branch_equal_const .macro value, label 
    #stack_pull_int_a
    cmp #\value
    beq \label
.endm

branch_equal16 .macro label

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    lda zp_param1_low
    cmp zp_param2_low
    bne +
    lda zp_param1_high
    cmp zp_param2_high
    beq \label
+
.endm

branch_not_equal8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    bne \label
.endm

branch_not_equal16 .macro label 

    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    lda zp_param1_low
    cmp zp_param2_low
    bne \label
    lda zp_param1_high
    cmp zp_param2_high
    bne \label
.endm

branch_not_equal_const .macro value, label 
    #stack_pull_int_a
    cmp #\value
    bne \label
.endm

branch_less8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    sec                         ; a - b
    sbc zp_param0_low
    #branch_after_sbc_less \label
.endm

branch_less_const .macro value, label
    #stack_pull_int_a
    #branch_a_less_const \value, \label
.endm

branch_less_unsigned8 .macro label 
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    bcc \label
.endm

; Signed 16-bit relational branches -- previously missing entirely (only
; 8-bit signed and 16-bit UNSIGNED existed below), meaning Blt/Ble/Bgt/Bge
; on a long/ulong-width signed operand (this compiler's long/ulong are 2
; bytes -- TypeExtensions.GetStorageBytes) emitted a reference to a macro
; that simply didn't exist, failing only as a confusing 64tass "not
; defined symbol" error at assembly time (Compiler/CommandMap.cs's
; Blt/Ble/Bgt/Bge entries already pick the "16" suffix purely from operand
; width, same as every other branch family here -- no C#-level
; NotSupportedException guards this the way most other unsupported
; constructs are guarded).
;
; Same overflow-corrected-subtraction technique arithmetic.asm's
; compareLess16/compareGreater16 already use for Clt/Cgt (see those for the
; fuller derivation): CMP the low bytes (sets the borrow SBC needs), SBC
; the high bytes, then XOR the result's sign with V whenever V is set --
; the standard 6502 signed-16-bit-compare idiom, where V catches a raw
; two's-complement overflow and the XOR corrects N back to the
; subtraction's TRUE mathematical sign in that case. Once corrected, N
; precisely reflects "negative" for the full signed difference, for every
; input including the a==b case (a zero difference is never negative) --
; so unlike the _unsigned16 macros below (which need a separate low/high
; double-check for their "or equal" variants), less-or-equal/
; greater-or-equal here just reuse the OTHER macro's (operand-swapped)
; subtraction with the opposite branch: "a <= b" is "NOT (b < a)", i.e.
; "(b - a) is not negative" -- the exact same subtraction
; branch_greater16 does, just testing bpl instead of bmi.
branch_less16 .macro label
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param2_low
    cmp zp_param1_low
    lda zp_param2_high
    sbc zp_param1_high
    bvc +
    eor #$80
+   bmi \label
.endm

branch_greater_equal16 .macro label
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param2_low
    cmp zp_param1_low
    lda zp_param2_high
    sbc zp_param1_high
    bvc +
    eor #$80
+   bpl \label
.endm

branch_greater16 .macro label
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param1_low
    cmp zp_param2_low
    lda zp_param1_high
    sbc zp_param2_high
    bvc +
    eor #$80
+   bmi \label
.endm

branch_less_equal16 .macro label
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param1_low
    cmp zp_param2_low
    lda zp_param1_high
    sbc zp_param2_high
    bvc +
    eor #$80
+   bpl \label
.endm

branch_less_unsigned16 .macro label

        #stack_pull_int zp_param1_low
        #stack_pull_int zp_param1_high
        #stack_pull_int zp_param2_low
        #stack_pull_int zp_param2_high

        lda zp_param2_high
        cmp zp_param1_high
        bcc \label
        bne +
        lda zp_param2_low
        cmp zp_param1_low
        bcc \label
+       
.endm

branch_less_unsigned_const .macro value, label 
    #stack_pull_int_a
    cmp #\value
    bcc \label
.endm

branch_less_equal8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    clc                         ; a - b - 1: negative for a <= b
    sbc zp_param0_low
    #branch_after_sbc_less \label
.endm

branch_less_equal_const .macro value, label
    #stack_pull_int_a
  .if (\value & $ff) == $7f     ; (everything is <= 127)
    jmp \label
  .else
    #branch_a_less_const \value + 1, \label
  .endif
.endm

branch_less_equal_unsigned8 .macro label 
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    bcc \label
    beq \label
.endm

branch_less_equal_unsigned16 .macro label 
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high
    lda zp_param2_high
    cmp zp_param1_high
    bcc \label
    bne+
    lda zp_param2_low
    cmp zp_param1_low
    bcc \label
    beq \label
+
.endm

branch_less_equal_unsigned_const .macro value, label 
    #stack_pull_int_a
  .if (\value & $ff) == $ff
    cmp #\value
    bcc \label
    beq \label
  .else
    cmp #(\value & $ff) + 1     ; x <= c is x < c + 1
    bcc \label
  .endif
.endm

branch_greater_equal_unsigned8 .macro label 
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    bcs \label
.endm

branch_greater_equal_unsigned16 .macro label 
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param1_high
    cmp zp_param2_high
    bcc \label
    bne +
    lda zp_param2_low
    cmp zp_param1_low
    bcs \label
    beq \label
+
.endm


branch_greater_equal_unsigned_const .macro value, label 
    #stack_pull_int_a
    cmp #\value
    bcs \label
.endm

; Strictly greater (here and in the _const / signed 8-bit forms below): the
; compare leaves the "or equal" flag (C set / N clear) on a == b too, so
; equality is excluded first. `if (a <= b)` compiles to this branch round the
; then-part and `while (a > b)` to it (Test.Runtime/GreaterBranchEqualityTests).
branch_greater_unsigned8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    cmp zp_param0_low
    beq +
    bcs \label
+
.endm

branch_greater_unsigned16 .macro label
    #stack_pull_int zp_param1_low
    #stack_pull_int zp_param1_high
    #stack_pull_int zp_param2_low
    #stack_pull_int zp_param2_high

    lda zp_param1_high
    cmp zp_param2_high
    bcc \label
    bne +
    lda zp_param1_low
    cmp zp_param2_low
    bcc \label
+
.endm

branch_greater_unsigned_const .macro value, label
    #stack_pull_int_a
  .if (\value & $ff) != $ff     ; (nothing is greater than 255)
    cmp #(\value & $ff) + 1     ; x > c is x >= c + 1
    bcs \label
  .endif
.endm

branch_greater8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    clc                         ; a - b - 1: negative for a <= b
    sbc zp_param0_low
    #branch_after_sbc_greater_equal \label
.endm

branch_greater_const .macro value, label
    #stack_pull_int_a
  .if (\value & $ff) != $7f     ; (nothing is > 127)
    #branch_a_greater_equal_const \value + 1, \label
  .endif
.endm

branch_greater_equal8 .macro label
    #stack_pull_int zp_param0_low
    #stack_pull_int_a
    sec                         ; a - b
    sbc zp_param0_low
    #branch_after_sbc_greater_equal \label
.endm

branch_greater_equal_const .macro value, label
    #stack_pull_int_a
    #branch_a_greater_equal_const \value, \label
.endm

; A 16-bit value against a constant (ILMethodBranchConstOptimizer: `ldc;
; conv.i8/u8; b<cc>`). value is the constant's 16-bit pattern, 0..65535.
; The value is pulled low byte first (its top byte, so a producer can leave
; it in A: TopOfStackInA); cmp on the low byte, then sbc on the high byte,
; gives a 16-bit compare in C (pla leaves C alone). Strictly greater and
; less-or-equal compare with value+1 instead, except at the top of the
; range, where the answer is fixed.
branch_equal_const16 .macro value, label
    #stack_pull_int_a
    eor #<\value
    sta zp_tmp3
    #stack_pull_int_a
    eor #>\value
    ora zp_tmp3
    beq \label
.endm

branch_not_equal_const16 .macro value, label
    #stack_pull_int_a
    eor #<\value
    sta zp_tmp3
    #stack_pull_int_a
    eor #>\value
    ora zp_tmp3
    bne \label
.endm

branch_less_unsigned_const16 .macro value, label
    #stack_pull_int_a
    cmp #<\value
    #stack_pull_int_a
    sbc #>\value
    bcc \label
.endm

branch_greater_equal_unsigned_const16 .macro value, label
    #stack_pull_int_a
    cmp #<\value
    #stack_pull_int_a
    sbc #>\value
    bcs \label
.endm

branch_greater_unsigned_const16 .macro value, label
  .if \value == $ffff
    #stack_pull_int_a           ; never greater: drop the value
    pla
  .else
    #branch_greater_equal_unsigned_const16 (\value + 1), \label
  .endif
.endm

branch_less_equal_unsigned_const16 .macro value, label
  .if \value == $ffff
    #stack_pull_int_a           ; always: drop the value
    pla
    jmp \label
  .else
    #branch_less_unsigned_const16 (\value + 1), \label
  .endif
.endm

branch_less_const16 .macro value, label
    #stack_pull_int_a
    cmp #<\value
    #stack_pull_int_a
    sbc #>\value
    bvc +
    eor #$80
+   bmi \label
.endm

branch_greater_equal_const16 .macro value, label
    #stack_pull_int_a
    cmp #<\value
    #stack_pull_int_a
    sbc #>\value
    bvc +
    eor #$80
+   bpl \label
.endm

; (For -1, $ffff + 1 is $10000, whose two bytes are 0: -1 + 1 = 0.)
branch_greater_const16 .macro value, label
  .if \value == $7fff
    #stack_pull_int_a           ; never greater: drop the value
    pla
  .else
    #branch_greater_equal_const16 (\value + 1), \label
  .endif
.endm

branch_less_equal_const16 .macro value, label
  .if \value == $7fff
    #stack_pull_int_a           ; always: drop the value
    pla
    jmp \label
  .else
    #branch_less_const16 (\value + 1), \label
  .endif
.endm

; branch_*_const16 on a 16-bit variable read where it is, instead of pushed
; first and pulled back (ConstBranchFusion, after the emit). cc: eq, ne,
; lt, le, gt, ge, and lt_u, le_u, gt_u, ge_u unsigned. mode: 0 = a local
; with Y already holding stackPointer (locals_push_value16_ky), 1 = a local
; (locals_push_value16), 2 = an absolute or zero-page address
; (stack_push_var16). cc is passed quoted ("lt_u"). Same compares as
; branch_*_const16 above.
branch_mem_const16 .macro cc, mode, where, value, label
  .if \mode == 1
    #ls_ldy1 \where
  .endif
    #branch_mem_const16_body \cc, \mode, \where, \value, \label
.endm

mem16_lda .macro mode, where, k
  .if \mode == 2
    lda \where+\k
  .else
    #ls_op lda, \where, \k
  .endif
.endm

branch_mem_const16_body .macro cc, mode, where, value, label
  .if \cc == "eq"
    #mem16_lda \mode, \where, 0
    cmp #<\value
    bne +
    #mem16_lda \mode, \where, 1
    cmp #>\value
    beq \label
+
  .elsif \cc == "ne"
    #mem16_lda \mode, \where, 0
    cmp #<\value
    bne \label
    #mem16_lda \mode, \where, 1
    cmp #>\value
    bne \label
  .elsif \cc == "lt_u" || \cc == "ge_u" || \cc == "lt" || \cc == "ge"
    #mem16_lda \mode, \where, 0
    cmp #<\value
    #mem16_lda \mode, \where, 1
    sbc #>\value
    .if \cc == "lt_u"
    bcc \label
    .elsif \cc == "ge_u"
    bcs \label
    .else
    bvc +
    eor #$80
+
      .if \cc == "lt"
    bmi \label
      .else
    bpl \label
      .endif
    .endif
  .elsif \cc == "gt_u"
    .if \value != $ffff         ; (a > 65535 never holds)
    #branch_mem_const16_body "ge_u", \mode, \where, (\value + 1), \label
    .endif
  .elsif \cc == "le_u"
    .if \value == $ffff         ; (a <= 65535 always holds)
    jmp \label
    .else
    #branch_mem_const16_body "lt_u", \mode, \where, (\value + 1), \label
    .endif
  .elsif \cc == "gt"
    .if \value != $7fff
    #branch_mem_const16_body "ge", \mode, \where, (\value + 1), \label
    .endif
  .elsif \cc == "le"
    .if \value == $7fff
    jmp \label
    .else
    #branch_mem_const16_body "lt", \mode, \where, (\value + 1), \label
    .endif
  .else
    .error "branch_mem_const16: unknown compare ", \cc
  .endif
.endm

branch_false .macro label
    #branch_false8 \label
.endm

branch_false8 .macro label
    #stack_pull_int_a
    beq \label
.endm

; See branch_true16's comment.
branch_false16 .macro label
    #stack_pull_int_a
    sta zp_tmp3
    #stack_pull_int_a
    ora zp_tmp3
    beq \label
.endm

; Float compare-and-branch, for Roslyn's fused "if (a < b)"-style IL (Beq/
; Blt/etc. instead of a separate Ceq/Clt + Brtrue) -- see
; asm/helper/float.asm for Float_Compare (a real subroutine, not inlined
; here, for the same reason every other ROM-calling float op is a
; subroutine: the bank-in/call-ROM/bank-out sequence must live at one fixed
; address below $a000). Reuses the exact same A=0/1/$FF convention the
; compareXflt macros in float.asm already test.
;
; No SEI/CLI here -- see float.asm's identical note above its own macros:
; interrupt-time safety is centralized in asm/C64.asm's OnInterrupt now,
; and a macro-level CLI would be actively wrong if this macro were ever
; expanded inside a compiled interrupt handler's own body.
branch_equalflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    beq \label
.endm

branch_not_equalflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bne \label
.endm

branch_lessflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi \label
.endm

branch_less_equalflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi \label
    beq \label
.endm

branch_greater_equalflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bpl \label
.endm

branch_greterflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi +
    beq +
    jmp \label
+
.endm

; Float has no real unsigned concept -- these exist because IL's Bge_un/
; Blt_un/etc. double as "unordered-or-..." for floating-point operands
; (Roslyn uses the _un family for a negated float branch, e.g. compiling
; "if (a < b) ... else ..." with Bge_un_s testing the inverse), which only
; differs from the plain signed version when a NaN is involved -- Mflpt.cs
; already refuses to convert NaN/Infinity at compile time, so that case
; can never actually arise here. Identical logic to the non-_un macros
; above, just under the name IL asks for.
branch_less_unsignedflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi \label
.endm

branch_less_equal_unsignedflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi \label
    beq \label
.endm

branch_greater_equal_unsignedflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bpl \label
.endm

branch_greater_unsignedflt .macro label
    #stack_pull_mflpt zp_flt_b
    #stack_pull_mflpt zp_flt_a
    jsr Float_Compare
    cmp #0
    bmi +
    beq +
    jmp \label
+
.endm

; IL switch: an index of `count` or more (unsigned, so also a negative one,
; e.g. Roslyn's `value - 1` for a switch whose first case is 1) is not a
; case and falls through to the instruction after the macro: the default.
switch .macro jump_table, count
    .cerror \count > 128, "switch: more than 128 cases (asl/tax indexes 256 bytes)"
    #stack_pull_int_a
    cmp #\count
    bcs +
    asl
    tax
    lda \jump_table+1,x
    pha
    lda \jump_table,x
    pha
    rts
+
.endm

; ---------------------------------------------------------------------------
; Ends of the comparisons Compiler/DirectOperands.cs builds from plain
; instructions (the operands compared where they are).
; ---------------------------------------------------------------------------

; After `cmp`: strictly greater, C / N telling "or equal".
branch_after_cmp_greater_unsigned .macro label
    beq +
    bcs \label
+
.endm

; A (signed) against a constant. The sign of A - c is wrong when the two are
; more than 127 apart, so both get their sign bit flipped, which orders them
; as unsigned numbers. Against 0 the sign of A itself decides.
branch_a_less_const .macro value, label
  .if ((\value) & $ff) == 0
    cmp #0
    bmi \label
  .else
    eor #$80
    cmp #((\value) & $ff) ^ $80
    bcc \label
  .endif
.endm

branch_a_greater_equal_const .macro value, label
  .if ((\value) & $ff) == 0
    cmp #0
    bpl \label
  .else
    eor #$80
    cmp #((\value) & $ff) ^ $80
    bcs \label
  .endif
.endm

; The same as a value: 1 in A when it is less.
bool_a_less_const .macro value
  .if ((\value) & $ff) == 0
    asl a
    lda #0
    rol a
  .else
    eor #$80
    cmp #((\value) & $ff) ^ $80
    lda #0
    rol a
    eor #1
  .endif
.endm

; After an sbc (8-bit) or cmp/sbc (16-bit): the sign of the true (signed) difference.
branch_after_sbc_less .macro label
    bvc +
    eor #$80
+   bmi \label
.endm

branch_after_sbc_greater_equal .macro label
    bvc +
    eor #$80
+   bpl \label
.endm

; After `ldx #0 / cmp`: the comparison's result, 0 or 1, in A.
bool_after_cmp_equal .macro
    bne +
    inx
+   txa
.endm

bool_after_cmp_greater_unsigned .macro
    bcc +
    beq +
    inx
+   txa
.endm

; After an sbc (8-bit) or cmp/sbc (16-bit): 1 when the signed difference is negative.
bool_after_sbc_less .macro
    bvc +
    eor #$80
+   asl a
    lda #0
    rol a
.endm

; After an instruction that sets Z from A: 1 when A is 0.
bool_if_zero .macro
    cmp #1                      ; C clear only for 0
    lda #0
    rol a
    eor #1
.endm
