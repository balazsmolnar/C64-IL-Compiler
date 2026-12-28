; ===========================================================================
; Zero page allocation map -- every byte below $90 that this codebase's
; hand-written asm touches is named here, once, so a new routine claiming a
; byte can be checked against every existing claim in one place instead of
; grepping the whole tree for bare "$XX" literals.
;
; This file must be the FIRST .include in every entry point (main.asm,
; hunchback.asm, presentation.asm, unittest.asm), before heap.asm/GC.asm/
; object.asm/etc., so every name here is already defined by the time
; anything else references it.
;
; Sharing a byte across routines that never run at the same time is fine
; and is the normal case below (this is a single-threaded interpreter
; outside of IRQs). What's NOT fine is two roles that could be live at the
; same time within one call chain sharing a byte -- that exact mistake
; (HEAP_POINTER_ORIG aliasing HEAP_POINTER_COMPACTED in sweepAndCompact)
; silently corrupted live heap objects once real .cctor execution added a
; zero-size live object to the heap; see that commit for the full story.
; Before adding a new claim to any byte below, check every existing
; claimant's comment for whether it could ever be live across a call into
; the new one (most likely via GC.Collect() or a C64.Interrupt handler --
; see the warning on C64.Interrupt in C64Lib/C64.cs).
;
; $90-$ff is never claimed here: it's the KERNAL/BASIC's own zero page,
; touched every tick by the default raster/CIA IRQ handler (jiffy clock,
; SCNKEY, cursor blink), which keeps running on real hardware/VICE since
; this codebase never issues a blanket SEI. Nothing below may ever move
; into that range.
;
; $00/$01 is the 6510 CPU port (hardware register, not scratch): $01 is
; written once by #disable_basic_rom (asm/helper/banking.asm) for bank
; switching, then again on every ROM-banked float call (asm/helper/
; floatBanking.asm's bank_in_basic_rom/bank_out_basic_rom), and is also
; saved/restored around every interrupt dispatch (asm/C64.asm's
; OnInterrupt -- see zp_interrupt_save_start below) since a subscriber's
; own float op could otherwise bank ROM back out from under mainline code
; that was itself mid-float-op when interrupted. $00 (the port's
; data-direction register) is never touched at all -- KERNAL's own reset
; already leaves it correctly configured.
; ===========================================================================

; ---------------------------------------------------------------------------
; Bitmap graphics scratch (asm/C64Graphics.asm) -- $02-$1f, the one
; genuinely free, contiguous, never-otherwise-claimed block in this file
; (everything else below starts at $20). Only ever live while
; Screen_SetPixel/DrawLine/DrawRectangle/DrawCircle's own routines are
; executing, which never nest into each other or into anything else that
; claims zero page, so there's no cross-subsystem reasoning needed here
; the way the $30-$39 param bank below requires.
; ---------------------------------------------------------------------------
zp_gfx_ptr_low    = $02   ; ComputePixelAddress/SetPixel_Core: computed bitmap byte address
zp_gfx_ptr_high   = $03
zp_gfx_mask       = $04   ; SetPixel_Core: bit mask (1 bit set) for the target pixel's column
zp_gfx_on         = $05   ; SetPixel_Core: nonzero = set the bit, zero = clear it

zp_gfx_x_low      = $06   ; current/target X (0-319) being plotted
zp_gfx_x_high     = $07
zp_gfx_y          = $08   ; current/target Y (0-199, fits one byte)
zp_gfx_y_high     = $09   ; Y's stack-pulled high byte -- ulong is 2 bytes on the stack
                           ; machine even though Y's real range fits in zp_gfx_y alone;
                           ; expected always 0, never read after the pull.

zp_gfx_endx_low   = $0A   ; DrawLine: x1 -- DrawRectangle/DrawCircle: right edge / cx+radius
zp_gfx_endx_high  = $0B
zp_gfx_endy       = $0C   ; DrawLine: y1 -- DrawRectangle/DrawCircle: bottom edge / cy+radius
zp_gfx_endy_high  = $0D   ; throwaway pull target, see zp_gfx_y_high

zp_gfx_dx_low     = $0E   ; DrawLine: dx = |x1-x0|
zp_gfx_dx_high    = $0F
zp_gfx_dy         = $10   ; DrawLine: dy = |y1-y0|
zp_gfx_dy_high    = $11   ; throwaway pull target, see zp_gfx_y_high
zp_gfx_sx         = $12   ; DrawLine: x step direction, 1=increasing/0=decreasing
                           ; (a flag, not a signed +-1 byte -- x is 16-bit, so
                           ; stepping is a plain inc/dec branch, not a signed add)
                           ; Also: Graphics_HLine_Core's own throwaway scratch
                           ; (temp swap, then the fast interior fill's byte
                           ; value) -- never concurrent with DrawLine, which
                           ; doesn't call HLine_Core.
zp_gfx_sy         = $13   ; DrawLine: y step direction, 1=increasing/0=decreasing.
                           ; Also: Graphics_HLine_Core's throwaway scratch, same
                           ; reasoning as zp_gfx_sx above.
zp_gfx_err_low    = $14   ; DrawLine: Bresenham error term (signed 16-bit -- 2*dx can reach 638).
                           ; Also: Graphics_HLine_Core's end-byte-address scratch
                           ; (holds it for the whole call), same reasoning.
zp_gfx_err_high   = $15

; Horizontal-span scratch (Graphics_SpanSetup/SpanRow/HLine_Core/FillRect_Core
; in asm/C64Graphics.asm): DrawLine's own registers reused under new names.
; Safe because DrawLine never runs inside a span, and nothing that calls
; HLine_Core (DrawCircle: dx_low/dy; DrawRectangle: endy, cx/cy) keeps
; anything in these across the call.
zp_gfx_span_notHead  = zp_gfx_sx        ; AND mask for the first byte
zp_gfx_span_fillHead = zp_gfx_sy        ; OR value for the first byte
zp_gfx_span_notTail  = zp_gfx_err_low   ; same two, for the last byte
zp_gfx_span_fillTail = zp_gfx_err_high
zp_gfx_span_count    = zp_gfx_dy_high   ; bytes after the first (0 = one byte)
zp_gfx_span_fill     = zp_gfx_endy_high ; value written to fully covered bytes
zp_gfx_line_count   = zp_gfx_dy_high   ; multicolor lines: pixels left to plot (dy_high is 0 and unused there)

zp_gfx_cx_low     = $16   ; DrawCircle: center X (0-319)
zp_gfx_cx_high    = $17
zp_gfx_cy         = $18   ; DrawCircle: center Y (0-199)
zp_gfx_radius     = $19   ; DrawCircle: radius (0-199, fits one byte)
zp_gfx_circle_x   = $1A   ; DrawCircle: midpoint algorithm's own x (0..radius)
zp_gfx_circle_y   = $1B   ; DrawCircle: midpoint algorithm's own y (radius..0)
zp_gfx_circle_d_low  = $1C  ; DrawCircle: decision variable (signed 16-bit)
zp_gfx_circle_d_high = $1D

; DrawRectangle reuses DrawCircle's center/edge registers as its own
; "pristine x0/y0" scratch (needed because Graphics_HLine_Core/VLine_Core
; destroy zp_gfx_x_low/high/zp_gfx_y while drawing each side) -- safe since
; the two never run concurrently.
zp_gfx_rect_x0_low   = zp_gfx_cx_low    ; $16
zp_gfx_rect_x0_high  = zp_gfx_cx_high   ; $17
zp_gfx_rect_y0       = zp_gfx_cy        ; $18

; DrawTrapezoid's own scratch (Graphics_Trapezoid_Core in
; asm/C64Graphics.asm): DrawLine's/DrawCircle's/DrawRectangle's registers
; reused under new names, same reasoning as the span scratch above -- none
; of those routines run while a trapezoid is being filled. Split across two
; edges (left steps zp_gfx_x_low/high every row, right steps
; zp_gfx_endx_low/high) plus one shared height; each edge's step/rem come
; from a ONE-TIME division (Divide16Core) during setup, not division per
; row -- see the routine's own comment for the DDA shape.
;
; The physical bytes are picked so nothing here is written before its own
; raw input value (topLeftX/topRightX/bottomLeftX/bottomRightX, pulled into
; zp_gfx_x/cx/endx/dx) has been read for the last time: the left edge's
; final state lands in circle_x/circle_y/dy/radius/cy (free from the very
; start), computed BEFORE zp_gfx_cx is copied into zp_gfx_endx; the right
; edge's final state reuses zp_gfx_dx/cx themselves (each only after that
; byte's own raw value has just been consumed by the delta subtraction on
; the same line) plus circle_d_low; height goes in circle_d_high, chosen
; because it is free from the start and never touched by either edge's
; state, since both divisions (and the whole row loop) need it to stay
; valid throughout.
zp_gfx_trap_left_step_low   = zp_gfx_circle_x      ; $1A
zp_gfx_trap_left_step_high  = zp_gfx_circle_y      ; $1B
zp_gfx_trap_left_rem        = zp_gfx_dy            ; $10
zp_gfx_trap_left_sign       = zp_gfx_radius        ; $19  ($00 = x increasing, $FF = decreasing)
zp_gfx_trap_left_error      = zp_gfx_cy            ; $18
zp_gfx_trap_right_step_low  = zp_gfx_dx_low        ; $0E
zp_gfx_trap_right_step_high = zp_gfx_dx_high       ; $0F
zp_gfx_trap_right_sign      = zp_gfx_cx_low        ; $16
zp_gfx_trap_right_rem       = zp_gfx_cx_high       ; $17
zp_gfx_trap_right_error     = zp_gfx_circle_d_low  ; $1C
zp_gfx_trap_height          = zp_gfx_circle_d_high ; $1D  (y1-y0, cached before either division or the row loop)

; FillQuad's (Graphics_FillQuad_Core) per-row edge state, in the same free
; bytes (it never runs together with a trapezoid, a line or a circle): two
; chains of edges walked down from the top vertex, A forwards through the
; vertices and B backwards. Each: its x, its DDA error (biased, see the
; routine) and remainder, and the row its current edge ends on.
zp_gfx_quad_a_x_low  = zp_gfx_circle_x       ; $1A
zp_gfx_quad_a_x_high = zp_gfx_circle_y       ; $1B
zp_gfx_quad_b_x_low  = zp_gfx_dx_low         ; $0E
zp_gfx_quad_b_x_high = zp_gfx_dx_high        ; $0F
zp_gfx_quad_a_error  = zp_gfx_cy             ; $18
zp_gfx_quad_b_error  = zp_gfx_circle_d_low   ; $1C
zp_gfx_quad_a_rem    = zp_gfx_dy             ; $10
zp_gfx_quad_b_rem    = zp_gfx_radius         ; $19
zp_gfx_quad_a_end    = zp_gfx_cx_low         ; $16
zp_gfx_quad_b_end    = zp_gfx_cx_high        ; $17
; Graphics_FillQuad_Narrow only, not kept across a flat edge's fill (these are
; free or scratch there): rows left in this run, the row it ends on (0: the
; bottom one is being drawn), the last byte of the row.
zp_gfx_quad_run_rows = zp_gfx_y_high         ; $09
zp_gfx_quad_run_end  = zp_gfx_endx_high      ; $0B
zp_gfx_quad_last     = zp_gfx_span_notTail   ; $14

; Bitmap blit scratch (Bitmap_Blit_Core/Bitmap_WriteMaskByte in
; asm/C64Graphics.asm): DrawLine's/DrawCircle's registers reused under new
; names, same reasoning as the span/trapezoid scratch above -- Graphics_
; ComputePixelPointer (the only thing Screen_DrawBitmap calls before
; these take over) only touches zp_gfx_x_low/high/zp_gfx_y/zp_gfx_ptr_*,
; none of which this block aliases, so there's no handoff conflict even
; while that call is still in flight.
zp_bmp_src_low             = zp_gfx_endx_low   ; $0A  compressed-stream read pointer
zp_bmp_src_high            = zp_gfx_endx_high  ; $0B
zp_bmp_bandBytes_low       = zp_gfx_endy       ; $0C  row-band reload value (= bitmap width, bytes)
zp_bmp_bandBytes_high      = zp_gfx_endy_high  ; $0D
zp_bmp_band_remaining_low  = zp_gfx_dx_low     ; $0E  bytes left in the current row-band
zp_bmp_band_remaining_high = zp_gfx_dx_high    ; $0F
zp_bmp_jump_low            = zp_gfx_dy         ; $10  320 - width (pointer step crossing a row-band)
zp_bmp_jump_high           = zp_gfx_dy_high    ; $11
zp_bmp_bytesLeft_low       = zp_gfx_sx         ; $12  total output bytes remaining (loop terminator)
zp_bmp_bytesLeft_high      = zp_gfx_sy         ; $13
zp_bmp_pattern             = zp_gfx_err_low    ; $14  mc_fill_pattern[colorSource], or $FF under hi-res
zp_bmp_mask                = zp_gfx_err_high   ; $15  scratch: this byte's decompressed mask
zp_bmp_scratch             = zp_gfx_cx_low     ; $16  scratch: (target AND NOT mask)

; Cell-level operations (Screen.DrawImage / SetCellColors / RemapCellColors /
; DrawText in asm/C64Graphics.asm): none of them calls a pixel routine, so
; they reuse the drawing registers under their own names.
zp_cell_index_low  = zp_gfx_x_low      ; $06  y*40 + x: the cell's index in screen order
zp_cell_index_high = zp_gfx_x_high     ; $07
zp_cell_x          = zp_gfx_y          ; $08  column (0-39)
zp_cell_y          = zp_gfx_y_high     ; $09  row (0-24)
zp_cell_mptr_low   = zp_gfx_ptr_low    ; $02  matrix pointer of the current row
zp_cell_mptr_high  = zp_gfx_ptr_high   ; $03
zp_cell_cptr_low   = zp_gfx_endx_low   ; $0A  colour RAM pointer of the current row
zp_cell_cptr_high  = zp_gfx_endx_high  ; $0B
zp_cell_w          = zp_gfx_endy       ; $0C  rectangle width in cells
zp_cell_h          = zp_gfx_endy_high  ; $0D  rows left
zp_cell_val_m      = zp_gfx_dx_low     ; $0E  SetCellColors: matrix byte
zp_cell_val_c      = zp_gfx_dx_high    ; $0F  SetCellColors: colour RAM byte
zp_cell_tmp        = zp_gfx_dy         ; $10  scratch
zp_cell_tmp2       = zp_gfx_dy_high    ; $11  scratch
; Image_Lz_Decode (the decompressor behind Screen.DrawImage).
zp_lz_dst_low      = zp_gfx_ptr_low    ; $02  write pointer
zp_lz_dst_high     = zp_gfx_ptr_high   ; $03
zp_lz_src_low      = zp_gfx_endx_low   ; $0A  compressed stream read pointer
zp_lz_src_high     = zp_gfx_endx_high  ; $0B
zp_lz_match_low    = zp_gfx_endy       ; $0C  where a match copies from
zp_lz_match_high   = zp_gfx_endy_high  ; $0D
zp_lz_off_low      = zp_gfx_dx_low     ; $0E  offset of the last match (kept for repeat matches)
zp_lz_off_high     = zp_gfx_dx_high    ; $0F
zp_lz_len          = zp_gfx_dy         ; $10  match length
zp_img_flags       = zp_gfx_dy_high    ; $11  which planes are still to come
; Image_Zx_Decode (the ZX0 decoder): the zp_lz_* pointers above, plus
zp_zx_len_low      = zp_gfx_sx         ; $12  Elias gamma value: a length or the offset's high part
zp_zx_len_high     = zp_gfx_sy         ; $13
zp_zx_bits         = zp_gfx_err_low    ; $14  bit buffer: the bits still to come, then a 1

; NOT aliased to zp_gfx_radius: DrawCircle needs radius and filled live at
; the same time (unlike DrawRectangle, which has no radius), so this gets
; its own byte out of the $1e-$1f spare pair.
zp_gfx_filled        = $1E   ; DrawRectangle/DrawCircle: fill flag, nonzero = filled
zp_gfx_color         = $1F   ; SetPixel/DrawLine/DrawRectangle/DrawCircle: pulled
                              ; BitmapColorSource argument -- multicolor mode only,
                              ; unused (but still pulled, to keep the stack balanced)
                              ; under hi-res mode.

; ---------------------------------------------------------------------------
; Return-address / stack-machine scratch
; ---------------------------------------------------------------------------
; zp_tmp1_low/high: the default "save my own return address" slot used by
; #stack_save_return_adress / #stack_return_to_saved_address at the top and
; bottom of nearly every C64Lib API macro (asm/C64.asm, c64sprite.asm,
; c64Joystick.asm, C64Sound.asm, C64Debug.asm, c64Keys.asm, system.asm) --
; needed because those macros pull their arguments off the stack machine
; after the real 6502 return address is already sitting on the hardware
; stack, so it has to be moved aside first.
zp_tmp1_low = $20
zp_tmp1_high = $21

; zp_tmp2_low/high: a second such slot, needed only where one of the
; routines above calls another one of them before returning (so the outer
; call's saved return address must survive the inner call using zp_tmp1_*
; for its own). Currently only asm/system.asm's Console_WriteLine (which
; calls Console_Write) needs this -- it uses the bare literal $22 rather
; than this name, but it's the exact same byte.
zp_tmp2_low = $22
zp_tmp2_high = $23

; General-purpose one-off scratch, each used by exactly one call site today
; (kept as separate names rather than folded into the param bank below
; since, unlike that bank, nothing else currently claims these bytes at
; all -- reusing them for something new is unusually low-risk).
zp_tmp3 = $2d
zp_tmp4_low = $2e
zp_tmp4_high = $2f
zp_tmp5 = $2c

; Not $24 (its home before this comment) -- the BASIC ROM's FCOMP routine
; overwrites $24 as its own internal scratch (confirmed empirically, not
; from any documentation), which corrupted this exact byte on every float
; comparison. Relocated instead of defensively saved/restored around every
; ROM call, unlike zp_interrupt_address below: nothing else in this
; project's zero page map, or in any C64Lib routine, refers to $24 by
; number, so moving the symbol's value here was a clean, self-contained
; fix with no wider blast radius. $4b was chosen from a full zero-page
; diff survey across every ROM float routine this project calls (see
; SimpleEmulator.Test's DEBUG_ZeroPageFootprintOfEveryRoutine, or just
; git log for this line) -- confirmed outside the touched set. That
; survey was incomplete; the full set, measured over every routine the
; runtime calls (SimpleEmulator.Test's RomZeroPageFootprintTests), is
; $07 $0d $12 $22-$2a $47 $4e-$52 $56-$72 (most of it from SQR/SIN/COS/FOUT).
stackPointer = $4b              ; index into the RAM evaluation stack (not the 6502 hardware stack)

; zp_interrupt_address is ALSO in that same touched set ($26, clobbered by
; FMULT specifically) -- unlike stackPointer, relocating this one isn't a
; self-contained fix (C64.Interrupt/C64_add_Interrupt's whole mechanism
; uses it, spanning asm/C64.asm and any C64Lib code that subscribes), so
; it's defensively saved/restored around the ROM-banked window instead --
; see flt_saved_interrupt_low/high above and floatBanking.asm. This
; also means bank_in_basic_rom/bank_out_basic_rom (floatBanking.asm) SEI/
; CLI their own critical section: OnInterrupt (asm/C64.asm) reads
; zp_interrupt_address_low/high to know where to dispatch, so an
; interrupt landing between bank_in_basic_rom's save and
; bank_out_basic_rom's restore -- while this byte legitimately holds
; FMULT's clobbered value, not the real subscriber address -- would
; otherwise jump to garbage.
zp_interrupt_address_low = $26  ; C64.Interrupt subscriber's address, set by C64_add_Interrupt
zp_interrupt_address_high = $27

; Not in zero page: the BASIC ROM's float routines write parts of it that
; this map once thought free (SimpleEmulator.Test's
; RomZeroPageFootprintTests measures exactly which bytes). $02a7-$02ff is
; RAM that neither the KERNAL nor BASIC uses, and a value read only now and
; then gains nothing from zero page.
;  - interrupt_saved: whatever was at $0314/$0315 before C64_add_Interrupt
;    installed OnInterrupt, which jumps through it on every interrupt. Was
;    $52/$53, which MathF.Sqrt's ROM routine (SQR) writes.
;  - flt_saved_interrupt: #bank_in_basic_rom/#bank_out_basic_rom's stash for
;    zp_interrupt_address across a ROM call. Was $47/$48, which
;    float.ToString's ROM routine (FOUT) writes, so the subscriber address
;    came back wrong.
interrupt_saved_low = $02a7
interrupt_saved_high = $02a8
flt_saved_interrupt_low = $02a9
flt_saved_interrupt_high = $02aa
;  - chrget_saved: BASIC's CHRGET routine and text pointer ($73-$8a, 24
;    bytes), kept here while static frames use those bytes (StaticFramesZp,
;    Compiler/Templates/ProgramEntry.asm), put back before returning to
;    BASIC.
chrget_saved = $02ab            ; to $02c2

; Where the static frames are, if in zero page (0 = in RAM; the generated
; code sets it, see ILStaticFramePass.ZeroPageWindow). Defaulted here, not
; in objectTables.asm, because floatBanking.asm checks it and is also
; assembled without generated code (SimpleEmulator.Test's FloatWrapperTests).
.weak
StaticFramesZp = 0
StaticFramesZpSize = 0
.endweak

; Interrupt safety -- the contiguous transient-scratch range OnInterrupt
; (asm/C64.asm) saves to the hardware stack and restores around every
; dispatch into a subscriber's compiled code, so the subscriber can freely
; call into arithmetic/heap/GC/C64Lib/float code without corrupting
; whatever the interrupted mainline code had in-flight in that same
; scratch (nearly every C64Lib macro relies on zp_tmp1/2 surviving intact
; across its own body, for instance -- see that name's own comment above;
; if a handler clobbers it mid-macro, the interrupted macro's eventual
; `rts` jumps to garbage). Covers zp_tmp1/2, zp_tmp3/4/5, heap_tmp_pointer,
; the zp_param0-4 bank and every GC alias onto it, GC_SORT_TABLE, and
; zp_flt_a/b below -- saved as
; one contiguous block (deliberately including the few currently-unclaimed
; bytes within it) rather than an exact enumerated list, so a *future*
; claim inside this range is automatically protected without anyone
; having to remember to update OnInterrupt. zp_ctor_result ($fa) and
; zp_field_value_low/high ($fd/$fe) are saved separately (not contiguous
; with this range, and must skip over heapPointer at $fb/$fc).
;
; Deliberately NOT covered: stackPointer ($4b) and heapPointer ($fb/$fc,
; see below) -- both are safe under interrupt nesting by construction (a
; handler's own balanced method calls/allocations just nest on top of
; whatever mainline had in progress, the same as any ordinary nested call
; would), and saving/restoring heapPointer specifically would actively
; break allocation made from inside a handler (its bump would silently
; get undone the moment the handler returns).
zp_interrupt_save_start = $20
zp_interrupt_save_len = $29     ; $20-$48 inclusive

heap_tmp_pointer = $28          ; resolveObjPtr's output pointer (asm/helper/object.asm) -- aka tmpPointer

; ---------------------------------------------------------------------------
; Generic scratch-parameter bank ($30-$39)
; ---------------------------------------------------------------------------
; Every one of these ten bytes follows the same pattern across four
; unrelated subsystems: pull argument(s) off the evaluation stack into
; here, then operate on them inline before the routine returns. None of
; these subsystems ever call into each other while a value is live here,
; so sharing the same ten bytes across all of them is safe -- but it means
; any new routine claiming one of these bytes must be checked against
; EVERY subsystem listed below, not just the most recently read file.
;
; $30/$31 (zp_param0_low/high) -- claimed by:
;   - object creation (asm/helper/heap.asm newObj/newObjInit/newArrInit,
;     asm/helper/object.asm setObjParams): new object's vtable/descriptor
;     pointer.
;   - screen drawing (asm/C64.asm C64_Set_Screen_Ptr/SetChar_Core/
;     GetChar_Core/C64_Write): computed screen RAM pointer.
;   - string output (asm/system.asm Console_Write/String_get_Length):
;     string character pointer.
;   - 8-bit branch compares (asm/helper/branch.asm branch_equal8 and
;     friends): the "other" operand -- $30 only, single byte, $31 unused
;     by these.
;   - 16-bit multiply (asm/helper/arithmetic.asm mul16): running product
;     accumulator, both bytes -- needed because mul16's other two operand
;     registers (zp_param1/zp_param2) both stay live for the whole loop,
;     unlike mul8 which can keep its accumulator in A alone. mul16 is a
;     leaf macro (calls nothing that also touches $30/$31), so this is
;     the same "sequential reuse, not concurrent" reasoning as the GC
;     entries below, not an actual conflict with any of the above.
zp_param0_low = $30
zp_param0_high = $31

; $32/$33 (zp_param1_low/high) -- claimed by:
;   - object creation (heap.asm newObjInit/newArrInit -> object.asm
;     newObjLInit): initial-values source pointer.
;   - arithmetic/compare (asm/helper/arithmetic.asm): 8-bit ops' single
;     operand ($32 only); 16-bit ops' operand B (the value pulled second).
;   - branch compares (branch.asm's *16 macros): operand B, same
;     convention as arithmetic.asm.
;   - screen drawing (C64.asm): X coordinate parameter ($32 only).
;   - sprite positioning (asm/c64sprite.asm Sprite_set_X): scratch byte
;     for the X-parameter's low bit.
;   - C64_Write (C64.asm): reused mid-routine (after the X-parameter use
;     above has already been consumed) as a second pointer's low/high --
;     sequential reuse within one routine, not a real second role.
zp_param1_low = $32
zp_param1_high = $33

; $34/$35 (zp_param2_low/high) -- claimed by:
;   - object creation (heap.asm newObjL, object.asm setObjParams): new
;     object's Size ($34) and ReferenceFields ($35).
;   - arithmetic/compare/branch (arithmetic.asm, branch.asm): 8-bit ops'
;     single operand ($34 only); 16-bit ops' operand A (the value pulled
;     first, i.e. the earlier-pushed one).
;   - screen drawing (C64.asm): Y coordinate parameter ($34 only).
;   - sprite data block (c64sprite.asm Sprite_set_DataBlock): scratch byte.
;   - keyboard scan (asm/c64Keys.asm C64_IsKeyPressed): key row index.
;   - GC's sort (asm/GC.asm): SORT_I/SORT_LAST -- see the GC section
;     below; GC_Collect calls none of the above, so this is sequential
;     reuse, not concurrent.
zp_param2_low = $34
zp_param2_high = $35

; $36/$37 (zp_param3_low/high) -- claimed by:
;   - screen drawing (C64.asm SetChar_Core/GetChar_Core): char parameter
;     ($36 only).
;   - memory/string routines (C64.asm C64_Write/C64_CopyMemory): source
;     pointer (both bytes, via #stack_pull_pointer).
;   - GC's sort (GC.asm): SORT_VALUE ($36 only).
;   - GC's sweep and compact (GC.asm): TMP ($36 only) -- runs after
;     the sort is done, same reasoning as the $34/$35 entry above.
zp_param3_low = $36
zp_param3_high = $37

; $38/$39 (zp_param4_low/high) -- claimed by:
;   - screen drawing (C64.asm SetChar_Core): color parameter ($38 only).
;   - memory routines (C64.asm C64_CopyMemory/FillMemory/GetMemory):
;     destination pointer (both bytes).
;   - GC's sort (GC.asm): SORT_KEY_LOW uses $39 only (SORT_KEY_HIGH
;     spills one byte past this bank into $3a -- see below).
zp_param4_low = $38
zp_param4_high = $39

; ---------------------------------------------------------------------------
; GC sort/sweep and compact -- own names, partly overlapping the param
; bank above (see each entry's reasoning there), partly extending past it
; into bytes nothing else claims.
; ---------------------------------------------------------------------------
SORT_I = zp_param2_low                          ; sort: the element being inserted
SORT_LAST = zp_param2_high                      ; sort: the last index
SORT_VALUE = zp_param3_low                      ; sort: the handle being inserted
SORT_KEY_LOW = zp_param4_high                   ; sort: its heap address (low)
SORT_KEY_HIGH = $3a                             ; sort: its heap address (high) -- not part of the param bank, unclaimed elsewhere

; The actual non-termination bug a zero-page-relocation test was run against
; here (confirmed the quicksort's pivot bytes, now SORT_KEY_LOW/HIGH,
; innocent -- moving them to $49/$4a changed
; nothing) turned out to be in asm/helper/objectTables.asm: the object/GC
; tables silently overlapping real VIC-II/SID/CIA I/O space ($d000-$dfff),
; not zero-page sharing. See that file's own comment and commit history.

TMP = zp_param3_low                             ; sweep and compact: kept object's size, during its copy loop

; The compaction once had its own write cursor, HEAP_POINTER_COMPACTED (now
; heapPointer itself), and read pointer, HEAP_POINTER_ORIG (now tmpPointer,
; via resolveObjPtr). These must NOT alias -- they previously both
; pointed at the same bytes, which silently turned the whole compaction
; copy into a self-copy (src and dst were the same pointer) and made the
; "compacted" pointer reset to each kept object's own original address
; instead of accumulating. Harmless (data-preserving no-op) as long as
; objects are processed in strictly increasing, non-overlapping address
; order, but whenever two live objects share the same starting address --
; e.g. a zero-size object (a static singleton with no fields, size 0
; passed to #newObj) sitting immediately before another live object --
; quicksort's tie-breaking can process them in either order, and if the
; zero-size one is processed last, HEAP_POINTER_COMPACTED regresses
; backward past the real object's true end. The next GC.Collect() then has
; fillSortTable write its scratch table straight into that
; wrongly-reclaimed, still-live object's field bytes. Confirmed via a
; diagnostic driver against
; GCTest.Repeated_Collect_On_Stable_Object_Does_Not_Corrupt_State:
; heapPointer regressed by exactly the live object's size after the first
; collect, and the second collect's fillSortTable scratch write landed on
; that object's Id field, changing it from 99 to 2.
GC_SORT_TABLE = $3b                             ; sweep and compact: the sort table (2 bytes), while heapPointer is the write cursor

; ---------------------------------------------------------------------------
; Heap allocation / field access scratch (asm/helper/heap.asm)
; ---------------------------------------------------------------------------
heapPointer = $fb                ; low byte / high byte: next free heap address (the allocation bump pointer)
                                  ; ($fc, paired via heapPointer+1 -- not given its own name)

zp_ctor_result = $fa             ; newObj/newObjInit: preserves the new object's id across "jsr \ctor"
zp_field_value_low = $fd         ; stfld8/16, stelem/stelemRef/stelem16: value being stored, low byte
zp_field_value_high = $fe        ; stfld16, stelem16: value being stored, high byte

; ---------------------------------------------------------------------------
; Float scratch (asm/helper/float.asm) -- two 5-byte MFLPT buffers.
; ---------------------------------------------------------------------------
; Every float op needs both its operands sitting in addressable memory at
; once (the BASIC ROM's FADD/FSUB/FMULT/FDIV/FCOMP all take one operand as
; FAC1, already loaded, and the other as a raw memory pointer) -- unlike the
; param bank above, these two names are claimed by float.asm alone, nothing
; else touches them, so there's no cross-subsystem reasoning needed here.
; Not aliased onto the param bank ($30-$39) despite the byte count matching
; (5+5=10) -- that bank IS shared across GC's mark/sort/sweep phases,
; and a float op happening to run while any of those has a value live there
; (e.g. during an allocation that triggers GC.Collect as a side effect of
; evaluating a float expression) would silently corrupt one or the other,
; the exact class of bug the param bank's own doc comment above warns about.
; zp_flt_a: arithmetic/compare/conv's earlier-pushed ("a") operand; also
;   reused by heap.asm's stfldflt/ldfldflt/stelemflt/ldelemflt as the
;   value-in-transit buffer (nothing arithmetic-related is live across a
;   field/element access, so this is sequential reuse, not concurrent).
; zp_flt_b: arithmetic/compare's later-pushed ("b") operand; also reused
;   (its first byte only) by heap.asm's stelemflt/ldelemflt/newArrflt as
;   one-off scratch while computing index*5 -- same reasoning.
zp_flt_a = $3d                   ; 5 bytes, $3d-$41
zp_flt_b = $42                   ; 5 bytes, $42-$46

; ($47/$48 were #bank_in_basic_rom's interrupt-address stash, now
; flt_saved_interrupt in RAM, see interrupt_saved above.)

; conv_int_to_float/conv_uint_to_float (float.asm) stash the 16-bit
; sign/zero-extended source value across the two zp_flt_a bytes before
; Float_FromInt overwrites them with the actual 5-byte MFLPT result --
; nothing needs the int value anymore once that conversion starts, so this
; is sequential reuse of zp_flt_a's own bytes, not a second concurrent role.
zp_flt_int_lo = zp_flt_a
zp_flt_int_hi = zp_flt_a + 1

; ---------------------------------------------------------------------------
; PROTOTYPE: promoted-locals pool (Compiler/ILMethodPromoteLocalsPass.cs) --
; a *local variable* (never a parameter or `this`, see that pass for why)
; that's a single byte, never reference-counted, never address-taken
; (no ldloca), and whose whole first-store..last-use span in a LEAF method
; (no Call/Callvirt/Newobj anywhere in the method at all -- not even a
; library call; see the pass) gets its ldloc/stloc pointed at one of these
; instead of a `localsStack-N,y` slot. Unlike the earlier (reverted)
; whole-method "fast locals" prototype, this never touches parameter
; passing, `this`, or the prologue/epilogue's return-address relocation --
; only individual local accesses mid-body change, so it can't repeat that
; prototype's bug (the fast prologue pulling params before lifting the jsr
; return address off the hardware stack; see git history / session notes).
;
; Only 4 bytes, not 8: this pool is deliberately restricted to addresses
; inside zp_interrupt_save_start's saved/restored range ($20-$48, see
; below) so OnInterrupt protects a resident value transparently -- "a
; future claim inside this range is automatically protected" is that
; comment's own words. Every candidate byte was checked three ways, not
; just grepped for a same-named equate:
;   1. Not claimed by any other equate in this file (checked).
;   2. Inside $20-$48 (checked) -- so OnInterrupt's save/restore covers it.
;   3. NOT in the BASIC ROM float-routine "touched set" (see
;      stackPointer's comment; then thought to be $22/$23/$24/$26/$61/$62/
;      $65/$66/$69/$6a/$6e/$6f, which missed $25, see zp_local0 below) -- $24 looked free by check 1 alone but is actually FCOMP
;      scratch; excluded for exactly that reason. A leaf method (no calls
;      at all, so no ROM float call can run during it) wouldn't strictly
;      need this check, but it's kept as a second independent safety net
;      rather than relying on "leaf" alone.
; That check found 4 candidates: $25, $29, $2a, $2b -- but $29 turned out
; to be unusable for a DIFFERENT reason than any of the three checks above
; cover, found only after ILMethodPromoteLocalsPass's own SafeOpCodes
; later grew to include Ldfld/Stfld: $29 is tmpPointer+1 (heap_tmp_pointer
; = $28, asm/helper/heap.asm), resolveObjPtr's own output register
; (asm/helper/object.asm) -- and EVERY field-access macro (pushfld8/16/
; flt, pushfld*_at, setfld8/16(_const), incfld, all asm/helper/
; optimized.asm) calls resolveObjPtr internally, overwriting it on every
; single field read or write. The three checks above only rule out
; COLLIDING EQUATES and ROM float-routine scratch -- they say nothing
; about a macro that writes through a *different*-looking name
; (tmpPointer+1, not "zp_local1") that just happens to resolve to the
; same numeric address. (The OLD comment here claimed $29 was safe
; because it "only shares its numeric value with zp_interrupt_save_len,
; a length constant... never dereferenced as an address" -- true of
; zp_interrupt_save_len specifically, but it missed tmpPointer+1
; entirely, a real collision, not a spurious one.) Confirmed via a real
; reproduction: a method with two promoted locals where the second
; (assigned $29) survived until after a field write, which silently
; stomped it with the resolved object's own pointer high byte -- caught
; via C64Presentation's own Title.Draw() drawing its title's underline
; rows at the wrong column (visually: a real screenshot regression, not
; just a test).
;
; That leaves exactly 3: $25, $2a, $2b -- zp_local1 (formerly $29) is
; retired, not reassigned elsewhere; renumbering the remaining 3 to close
; the gap was considered and rejected (every caller already names them by
; symbol, never by index, so a gap costs nothing and avoids an silent
; off-by-one if anything still assumed contiguous numbering).
;
; Since a leaf method (by this pass's definition) calls nothing at all,
; two promoted-local windows can never be concurrently active except via
; interrupt preemption -- already covered above. Reused freely across every
; leaf method in the whole program; if a method has more eligible locals
; than the pool size, the rest simply stay on the locals stack as before
; (a size/speed miss, never a correctness issue).
; zp_local0 was $25 until a float compare (FCOMP writes $24/$25) was found
; to clobber it: a method may compare floats (Clt/Blt are "safe" opcodes)
; while a promoted local is live. Every byte of the interrupt-saved range
; is claimed by something a promoted-local method may run (GC_Collect's
; sort table is $3b-$3c, for one), so it moved to $53, free since the saved
; IRQ vector went to RAM and written by no ROM routine; OnInterrupt
; (asm/C64.asm) saves it with zp_local4-7.
zp_local0 = $53
; zp_local2 was $2a, which FDIV/FOUT/SQR/SIN/COS write: harmless only
; because a method using them is never a promotion candidate (Div and
; calls are not "safe" opcodes). $48 (free since the interrupt stash moved
; to RAM) is written by no ROM routine and is in the interrupt-saved range.
zp_local2 = $48
zp_local3 = $2b

; zp_local4-7: a second batch, added later, from $49/$4a/$4c/$4d -- the
; only other genuinely free bytes in the whole map (confirmed free, not
; just unaudited: these were previously used for a C64_Set_Screen_Ptr
; row-pointer cache experiment that was correctness-verified via
; SimpleEmulator and only reverted for being slower than no caching at
; all, never for a correctness problem -- see the TRIED AND REVERTED
; note further down this file). Unlike $25/$2a/$2b, these sit OUTSIDE
; zp_interrupt_save_start/len's own contiguous block (bounded above by
; stackPointer at $4b, which that block deliberately never covers
; either), so OnInterrupt (asm/C64.asm) saves/restores them with their
; own small, separate push/pop pair instead of extending the main
; contiguous loop across stackPointer -- see that routine's own comment.
zp_local4 = $49
zp_local5 = $4a
zp_local6 = $4c
zp_local7 = $4d

; TRIED AND REVERTED: a one-entry row-pointer cache for C64_Set_Screen_Ptr
; (asm/C64.asm), keyed on (y, base) at $49/$4a/$4c/$4d (now zp_local4-7
; above -- these bytes are NOT free anymore, this note is kept only for
; the cycle-count history below), meant to skip the
; y*40 multiply for consecutive same-row SetChar/GetChar calls (confirmed
; every real loop in this codebase -- Wall.cs/PlayerStats.cs/LevelPlay.cs --
; holds y fixed across many calls). Implemented, correctness-verified via
; SimpleEmulator (Test.Runtime), and then hand-counted cycle by cycle:
; the multiply itself is 25 cycles, but a SAFE check-and-copy (interrupt-
; protected -- an unprotected version has a real race: an interrupt firing
; between validating the key and copying the cached pointer could let the
; handler's own SetChar call overwrite the cache first, so mainline copies
; out a pointer for the WRONG row) costs ~30 cycles minimum on its own, so
; even a cache HIT (54 cycles measured) came out slower than never caching
; at all (44 cycles). The operation being memoized was cheaper than the
; safe way to memoize it. Reverted rather than ship a correctness-clean
; but net-negative "optimization" -- see conversation history for the full
; cycle count. Left as a documented dead end so it isn't tried again
; without this number in hand: the real lever for SetChar-in-a-loop code
; is fewer, bigger calls (a batch primitive amortizing the WHOLE ~100+
; cycle call, not memoizing one 25-cycle piece of it), not caching.
