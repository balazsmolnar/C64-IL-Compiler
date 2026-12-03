

; SEI/PLP (not SEI/CLI) around the whole collection -- zero-page save/
; restore (asm/C64.asm's OnInterrupt) protects scratch *values*, not the
; *consistency of heap contents mid-mutation*: the compaction physically
; moves objects, and an interrupt landing mid-move whose handler triggers
; another allocation or another GC.Collect() would walk/move objects
; through a half-moved heap regardless of zero-page protection. PLP (not
; a blind CLI) so this nests correctly if GC.Collect() is ever called from
; inside a compiled interrupt handler -- see floatBanking.asm's
; bank_in_basic_rom/bank_out_basic_rom for the identical reasoning.
;
; One routine, four phases in a row (each used only here, so they fall
; through into each other instead of being called): mark, the sort table,
; sort, sweep and compact.
GC_Collect
    php
    sei

; ---- mark: finds all objects which can be reached from roots ----
; Sets the high bit (the mark) of objTableRootCount for each of them. The
; objects still to be followed are kept on the hardware stack, above a 0.

    lda #0
    pha                      ; the end of the walk

    lda #$80
    sta objTableRootCount    ; null: marked, so it is never followed

    ; 1 for roots, 0 for others; push the roots
    ldx #1
-   lda objTableRootCount, X
    asl                      ; the mark out
    beq +                    ; root count 0: not a root (and A = 0, unmarked)
    sec
    ror                      ; the count again, marked
    tay
    txa
    pha                      ; a root: to be followed
    tya
+   sta objTableRootCount, X
    inx
    bne -                    ; 1-255

    ; Pull an object and mark (and push) what its references point to:
    ; its first objTableReferences bytes, taken from the last.
markNext
    pla
    beq markDone             ; the end of the walk
    tax
    jsr resolveObjPtr        ; the object -> tmpPointer
    ldy objTableReferences,X
    beq markNext             ; no references
-   dey
    lda (tmpPointer), y
    tax
    lda objTableRootCount, x ; marked already? (N = bit 7)
    bmi +                    ; yes: nothing to do
    ora #$80                 ; mark it
    sta objTableRootCount, x
    txa
    pha                      ; and follow it
+   tya
    bne -
    beq markNext
markDone

; ---- the sort table ----
; The live objects' handles, at the free end of the heap, ending with a 0;
; Y = their count.

    tax                             ; A = 0 (the end of the walk)
    tay
-   inx                             ; 0th element (null) can be skipped
    beq +                           ; X wrapped: scanned all 255 slots, done
    lda objTableHigh,X              ; if the high part of the pointer is 0 the object is not used
    beq -                           ; get next object
    txa
    sta (heapPointer),Y
    iny
    bne -
+   txa                             ; (X = 0)
    sta (heapPointer),Y             ; the trailing 0

; ---- insertion sort: sorts the sort table by the objects' heap addresses ----
; Allocation bumps heapPointer upwards and hands out the lowest free handle,
; so the table (in handle order) is mostly in address order already, and
; this takes little more than one pass over it. SORT_* are defined in
; asm/helper/zeropage.asm, alongside every other zero-page claim in the
; codebase -- see that file for why these bytes are safe to share with the
; scratch-parameter bank used elsewhere.

    cpy #2
    bcc sorted                      ; 0 or 1 objects: sorted
    dey
    sty SORT_LAST                   ; the last index
    ldy #0
    sty SORT_I

sortNext                            ; inserts element i+1 into 0..i
    ldy SORT_I
    cpy SORT_LAST
    beq sorted
    iny
    sty SORT_I
    lda (heapPointer),y
    sta SORT_VALUE
    tax
    lda objTableLow,x
    sta SORT_KEY_LOW
    lda objTableHigh,x
    sta SORT_KEY_HIGH
sortShift                           ; Y = where it would go
    dey
    lda (heapPointer),y             ; the element before that
    tax
    lda objTableHigh,x
    cmp SORT_KEY_HIGH
    bne +
    lda objTableLow,x
    cmp SORT_KEY_LOW
+   beq sortStop                    ; at or below the new one's address:
    bcc sortStop                    ;   it goes after it
    txa
    iny
    sta (heapPointer),y             ; above: moves up one
    dey
    bne sortShift
    .byte $24                       ; (at 0: bit zp skips the iny)
sortStop
    iny
sortPlace
    lda SORT_VALUE
    sta (heapPointer),y
    bne sortNext                    ; (a handle is never 0)

; GC_SORT_TABLE and TMP are also defined in asm/helper/zeropage.asm -- see
; that file for the full sharing picture across the rest of the codebase.
; The compaction's read pointer (tmpPointer) and write pointer (heapPointer
; itself) must never alias: they once did (both pointers on the same bytes),
; which silently turned the copy into a self-copy and lost live objects --
; see zeropage.asm.

; ---- sweep and compact ----
; In address order: an unmarked object's slot is freed, a marked one moves
; down to the end of the ones kept so far (never upwards, so copying from
; its first byte on is safe however the two places overlap). heapPointer
; is the end of the ones kept: the sort table above them is read through
; GC_SORT_TABLE, and the copies never reach it.
sorted
    lda heapPointer
    sta GC_SORT_TABLE
    lda heapPointer+1
    sta GC_SORT_TABLE+1
    lda #<heap
    sta heapPointer
    lda #>heap
    sta heapPointer+1
    ldy #0

sweepNext
    lda (GC_SORT_TABLE),y
    beq sweepend                        ; trailing zero found
    tax
    lda objTableRootCount, X
    bmi keep
    ; Not marked (so its root count is 0, and A is): free the slot. A free
    ; slot is one whose objTableHigh is 0 -- everything that looks at a
    ; slot checks that first, and allocation sets all of its other fields.
    sta objTableHigh,x
    beq tail                            ; (A = 0) always taken
keep
    tya
    pha
    jsr resolveObjPtr                   ; where it is -> tmpPointer
    lda heapPointer                     ; where it goes
    sta objTableLow, X
    lda heapPointer+1
    sta objTableHigh, x

    lda objTableSize, X
    beq l1
    sta TMP
    ldy #$00
-   lda (tmpPointer), y
    sta (heapPointer),y
    iny
    cpy TMP
    bne -
    tya                                 ; (the size)
l1  clc
    adc heapPointer
    sta heapPointer
    bcc +
    inc heapPointer+1
+   pla
    tay
tail
    iny
    bne sweepNext                       ; (the trailing 0 is at most at 255)
sweepend
    plp
    rts

