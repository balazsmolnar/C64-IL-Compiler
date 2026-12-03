
; Resolves an object handle (X) into a pointer at tmpPointer/tmpPointer+1.
; Preserves X. Shared by every macro in heap.asm/optimized.asm that
; dereferences an object handle -- factored out since the load/store pair
; was duplicated inline nearly 800 times across those two files.
;
; Lives here (not in heap.asm, where those macros are defined) because this
; file is .include'd AFTER the #start_at/*= org directive in every entry
; point (main.asm/unittest.asm/presentation.asm), while heap.asm is
; included before it. heap.asm's contents were previously all .macro
; bodies -- which emit no bytes on their own -- so the org's placement
; relative to it never mattered until this subroutine (real code, not a
; macro) needed to live somewhere.
; The shared ends of #stack_return_to_saved_address (asm/helper/stack.asm),
; each assembled only in a program that uses it (.proc).
SHARED_RETURNS = 1
Return_ZpTmp1 .proc
  lda zp_tmp1_low+1
  pha
  lda zp_tmp1_low
  pha
  rts
  .pend
Return_ZpTmp2 .proc
  lda zp_tmp2_low+1
  pha
  lda zp_tmp2_low
  pha
  rts
  .pend

resolveObjPtr
  lda objTableLow,x
  sta tmpPointer
  lda objTableHigh,x
  sta tmpPointer+1
  rts

; Decrements objTableRootCount for handle X, but ONLY if that slot is
; currently allocated (objTableHigh[X] != 0) -- guards every "release
; whatever used to be here" site (localsStack.asm's locals_pull_value8
; "dec old" step, and method_exit/method_exit_inline/
; method_exit_inline_fallthrough's own ref_list decrement loop) against
; misreading a STALE byte as a live handle.
;
; localsStack (asm/helper/objectTables.asm's `.fill 256`) is one shared,
; reused region across every call at every depth -- zero-filled once at
; program load, but NEVER re-zeroed between calls. Once a program has
; run long enough for two unrelated calls to share the same physical
; stack depth, a local's "old" byte before its OWN first real write (or
; before an early-return method_exit, if it was never assigned on that
; particular path) is just whatever the slot's PREVIOUS, unrelated
; occupant left behind -- not necessarily 0/null. Unconditionally
; decrementing objTableRootCount at that stale value corrupts a
; CURRENTLY LIVE, unrelated object's refcount if its handle number
; happens to have been recycled (findEmptySlot, asm/helper/object.asm,
; always reuses the lowest-numbered free slot, making recycling the
; common case, not a rare one) -- the next GC.Collect() then frees that
; object while something else still legitimately references it.
;
; Confirmed as a real, reproducible bug (not just a theoretical one)
; via Test.Runtime: call a method with a ref-typed local that gets
; allocated+dropped, GC.Collect() to free its handle, allocate and hold
; a DIFFERENT object (which reuses that same recycled handle number),
; then call a second, unrelated method whose own ref-typed local's
; first write lands on the same physical stack depth -- the held
; object was observably freed by the following GC.Collect() despite
; still being referenced, before this fix.
;
; Input: X = handle to maybe decrement. Preserves A/X/Y.
DecRefCountIfAllocated
  pha
  lda objTableHigh,x
  beq +
  dec objTableRootCount,x
+ pla
  rts

;
; Creates a new object on the heap
; Inputs:
; A: Size: Size of the object
; Y: ReferenceFields: Number of .fields references to other objects (always the first fields)
; Output:
; Newly created object id --> A
;
; Destroys: X, Y, A
newObjL

  ; store input parameters
  sta zp_param2_low  ; Size
  sty zp_param2_high  ; Reference fields

  ; Fault instead of running off the end of the heap
  jsr Runtime_CheckHeapRoom

  ; Find an empty entry in the object table --> X
  jsr findEmptySlot

  ; Clear memory for the object in the heap
  ldy #0
- lda #0
  sta (heapPointer),y
  iny
  cpy zp_param2_low
  bne -
  jmp setObjParams

;
; Creates a new object on the heap, initializes with initial values
; Inputs:
; A: Size: Size of the object
; Y: ReferenceFields: Number of .fields references to other objects (always the first fields)
; zp_param1_low Init values low byte
; zp_param1_high Init values high byte
; Output:
; Newly created object id --> A
;
; Destroys: X, Y, A
newObjLInit

  ; store input parameters
  sta zp_param2_low  ; Size
  sty zp_param2_high  ; Reference fields

  ; Fault instead of running off the end of the heap
  jsr Runtime_CheckHeapRoom

  ; Find an empty entry in the object table --> X
  jsr findEmptySlot

  ; Copy values
  ldy #0
- lda (zp_param1_low),y
  sta (heapPointer),y
  iny
  cpy zp_param2_low
  bne -
  jmp setObjParams

; #newObjArrayInit (heap.asm). Linked only when the compiler emitted one
; (Compiler/ILObjectArrayInitializerOptimizer.cs registers the flag).
; Inputs:
; A/Y: descriptor address (low/high):
;   size, referenceFields, count, first index, vtable low, vtable high,
;   then count * size initial bytes, one object after the other
; Top of the evaluation stack: the array (read, not pulled)
; Each object is allocated by newObjLInit (exactly as #newObjInit does) and
; its handle stored into array[index] as a plain byte (exactly as #stelemRef
; does: references held by heap objects are traced by the GC, not counted).
; Uses zp_param0..4 and zp_field_value_low. Destroys A, X, Y.
.weak
Flag_NewObjArrayInit = 0
.endweak
.if Flag_NewObjArrayInit
NewObjArrayInitL
  sta zp_param1_low
  sty zp_param1_high

  ; header -> zp_param2_low (size), zp_param2_high (reference fields),
  ; zp_param3_low (count), zp_param3_high (index), zp_param4 (vtable)
  ldy #5
- lda (zp_param1_low),y
  sta zp_param2_low,y
  dey
  bpl -
  lda zp_param4_low
  sta zp_param0_low
  lda zp_param4_high
  sta zp_param0_high

  ; the array: top of the evaluation stack, just under our return address
  tsx
  lda $0103,x
  sta zp_param4_low

  lda #6                    ; skip the header
NewObjArrayInit_Next
  clc
  adc zp_param1_low
  sta zp_param1_low
  bcc +
  inc zp_param1_high
+ lda zp_param2_low
  ldy zp_param2_high
  jsr newObjLInit           ; A = X = the new object
  sta zp_field_value_low

  ldx zp_param4_low
  jsr resolveObjPtr
  ldy zp_param3_high
  lda zp_field_value_low
  sta (tmpPointer),y
  inc zp_param3_high

  lda zp_param2_low         ; on to the next object's bytes
  dec zp_param3_low
  bne NewObjArrayInit_Next
  rts
.endif

; #newObjCtor (heap.asm) with constructor arguments: puts the new object's
; handle twice under the Y argument bytes on top of the hardware stack, by
; moving our return address and the arguments two bytes down. Linked only
; when the compiler emitted one (OpNewObj, Compiler/Operands/OperandBase.cs).
; Inputs: A = handle, Y = argument bytes (1..). Destroys A, X, Y.
.weak
Flag_NewObjInsertThis = 0
.endweak
.if Flag_NewObjInsertThis
NewObjInsertThis
  sta zp_ctor_result
  tsx
  dex
  dex
  txs                       ; two new bytes; nothing below SP is touched
  iny
  iny                       ; the return address + the arguments
- lda $0103,x
  sta $0101,x
  inx
  dey
  bne -
  lda zp_ctor_result        ; X: the two freed bytes, just under the arguments
  sta $0101,x
  sta $0102,x
  rts
.endif

; Copies all of array `src` into array `dest`, from element `start` on --
; one spread of a collection expression ([.. a, x, .. b] into an array,
; Compiler/SpreadSupport.cs), via #arrayCopyInto (heap.asm). A plain byte
; copy for every element type: a reference element is its 1-byte handle
; (the GC traces array elements, they hold no root counts), a string its
; 2-byte pointer. Nothing is allocated, so neither pointer can move.
; Stack: src, dest, start (top). Y = bytes per element. Linked only when used.
.weak
Flag_Array_CopyInto = 0
.endweak
.if Flag_Array_CopyInto
Array_CopyInto
  sty zp_param0_low         ; bytes per element
  #stack_save_return_adress zp_tmp1_low
  #stack_pull_int_a         ; start (element index)
  tay
  lda #0
  cpy #0
  beq +
- clc
  adc zp_param0_low
  dey
  bne -
+ sta zp_param0_high        ; byte offset into dest
  #stack_pull_int_x         ; dest
  jsr resolveObjPtr
  clc
  lda tmpPointer
  adc zp_param0_high
  sta zp_param2_low
  lda tmpPointer+1
  adc #0
  sta zp_param2_high
  #stack_pull_int_x         ; src
  lda objTableSize,x        ; its size in bytes
  beq +
  sta zp_param0_low
  jsr resolveObjPtr
  ldy #0
- lda (tmpPointer),y
  sta (zp_param2_low),y
  iny
  cpy zp_param0_low
  bne -
+ #stack_return_to_saved_address zp_tmp1_low
.endif

findEmptySlot
  ; Find an empty entry in the object table --> X
  ldx #0
- inx
  beq out_of_memory
  lda objTableHigh,x
  bne -
  rts
out_of_memory
  lda #FAULT_TOO_MANY_OBJECTS
  jmp Runtime_Fault

setObjParams
  ; set values in the tables: Size, referenceFieldCount, pointer
  lda zp_param0_low
  sta objTableDescLow,x
  lda zp_param0_high
  sta objTableDescHigh,x

  lda zp_param2_low
  sta objTableSize,x
  lda zp_param2_high
  sta objTableReferences,x
  lda #0
  sta objTableRootCount, x
  lda heapPointer
  sta objTableLow,x
  lda heapPointer+1
  sta objTableHigh,x

  ; Increase heap counter
  lda heapPointer
  clc
  adc zp_param2_low
  sta heapPointer
  bcc +
  inc heapPointer+1
+ txa
  rts

callVirt .macro methodIndex, objStackPos
  tsx
  lda $0100+\objStackPos, x
  tax
  lda #\methodIndex

  jsr callVirtL
  
.endm

;
; A - methodIndex
;
callVirtL

  asl
  tay

  lda objTableDescLow,x
  sta zp_param0_low
  lda objTableDescHigh,x
  sta zp_param0_high

  lda (zp_param0_low),y
  sta mod+1
  iny
  lda (zp_param0_low),y
  sta mod+2

mod:
  jmp 0
