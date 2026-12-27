using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Compiler;

// tmpPointer holds the address of the object that was looked up last
// (`ldx handle / jsr resolveObjPtr`, 5-6 bytes and about 35 cycles). Where
// the same variable's object is wanted again with nothing in between that
// could have changed either, the look-up is dropped.
//
// Works on the emitted text, within a straight run of code (up to the next
// branch target or call). ILMethodCachedFieldAccessPass does the same for
// field reads over the whole flow graph, but only sees operations; what is
// left here is field stores, static reference fields, element accesses and
// the reads across operations that pass does not know.
//
// tmpPointer is written by resolveObjPtr only (and by the BASIC ROM's float
// routines), and an object moves only in GC.Collect, a call. Transparent
// lists the macros that do neither: add one only if no `jsr` in it, however
// deep, leads to resolveObjPtr, the ROM or compiled code
// (Compiler.UnitTests/ResolvedObjectsTests.cs checks the table against the
// macros). Whatever is not listed makes the pass forget.
//
// C64_RESOLVED_OBJECTS=0 turns it off, to rule it in or out for a bug.
static class ResolvedObjects
{
    internal static readonly HashSet<string> Transparent = new(@"
        add8 add8_tail add16 add16_tail add16_small sub8 sub8_tail sub16 sub16_tail sub16_small arith16_direct arith16_stack arith16_store
        and8 and8_tail and8_const and8_const_tail or8 or8_tail or8_const or8_const_tail xor8 xor8_tail xor8_const xor8_const_tail
        and16_const mul8 mul8_tail mul16 mul16_tail negate8 negate16
        mul_shift_const8 mul_shift_const16 div_shift_const8 div_shift_const16 sar_shift_const8 sar_shift_const16
        conv_8_16 conv_16_8 conv_i8_16
        compareEqual8 compareEqual_const8 compareLess8 compareLess_const8 compareLess_unsigned8 compareLess_unsigned_const8
        compareGreater8 compareGreater_const8 compareGreater_unsigned8 compareGreater_unsigned_const8
        bool_after_cmp_equal bool_after_cmp_greater_unsigned bool_after_sbc_less bool_a_less_const bool_if_zero
        branch_true8 branch_true16 branch_false8 branch_false16 branch_mem_const16
        branch_a_less_const branch_a_greater_equal_const branch_after_cmp_greater_unsigned branch_after_sbc_less branch_after_sbc_greater_equal
        branch_equal8 branch_equal16 branch_equal_const branch_not_equal8 branch_not_equal16 branch_not_equal_const
        branch_less8 branch_less16 branch_less_const branch_less_const16 branch_less_unsigned8 branch_less_unsigned16 branch_less_unsigned_const branch_less_unsigned_const16
        branch_less_equal8 branch_less_equal16 branch_less_equal_const branch_less_equal_const16
        branch_less_equal_unsigned8 branch_less_equal_unsigned16 branch_less_equal_unsigned_const branch_less_equal_unsigned_const16
        branch_greater8 branch_greater16 branch_greater_const branch_greater_const16 branch_greater_unsigned8 branch_greater_unsigned16 branch_greater_unsigned_const
        branch_greater_equal8 branch_greater_equal16 branch_greater_equal_const branch_greater_equal_const16
        branch_greater_equal_unsigned8 branch_greater_equal_unsigned16 branch_greater_equal_unsigned_const
        copy_int8_const copy_int16_const copy_var init_var init_var_ky init_var_zp inc_var inc_var_zp dec_var dec_var_zp
        locals_copy_value8 locals_copy_value8_ky locals_copy_value16
        locals_push_value8 locals_push_value8_ky locals_push_value16 locals_push_value16_ky
        locals_pull_value8 locals_pull_value8_ky locals_pull_value16 locals_pull_value16_ky
        zp_push_value8 zp_pull_value8 ldelem_at ldelem16_at stelem_at stelem16_at
        pushfld8_cached pushfld16_cached
        stack_push_int8 stack_push_int16 stack_push_int_x stack_push_pointer stack_push_tos stack_push_var stack_push_var8 stack_push_var16
        stack_pull_int8 stack_pull_int16 stack_pull_int_a stack_pull_int_ref stack_duplicate8 stack_pop16"
        .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

    private static readonly HashSet<string> Instructions = new(
        "lda ldx ldy sta stx sty pha pla tax tay txa tya clc sec adc sbc and ora eor cmp cpx cpy inc dec inx iny dex dey asl lsr rol ror beq bne bcc bcs bmi bpl bvc bvs".Split(' '));

    private static readonly HashSet<string> Writers = new("sta stx sty inc dec asl lsr rol ror".Split(' '));

    public static void Apply(List<TopOfStackInA.Line> lines)
    {
        if (Environment.GetEnvironmentVariable("C64_RESOLVED_OBJECTS") == "0")
            return;
        var statements = TopOfStackInA.Statements(lines);
        var words = statements.Select(s => TopOfStackInA.WordsOf(lines[s.Line].Code[s.Index])).ToList();

        string current = null; // the variable whose object tmpPointer points to
        bool changed = false;

        void Replace(int n, params string[] code)
        {
            var text = lines[statements[n].Line].Code;
            int i = statements[n].Index;
            text[i] = string.Join("\n", new[] { "  ; RESOLVED " + text[i].TrimStart() }.Concat(code.Select(c => "    " + c)));
            changed = true;
        }

        for (int n = 0; n < statements.Count; n++)
        {
            if (statements[n].BarrierBefore)
                current = null;
            var (name, args) = words[n];
            var a = args.Split(',').Select(x => x.Trim()).ToArray();

            // The object's variable is the first argument.
            if (name is "pushfld8_at" or "pushfld16_at" or "pushfldflt_at" or "pushfld8_direct" or "pushfld16_direct" or "setfld8" or "setfld16"
                or "setfld8_const" or "setfld16_const" or "incfld_at")
            {
                var variable = Slot(a[0]);
                if (variable != null && variable == current)
                {
                    switch (name)
                    {
                        case "pushfld8_at": Replace(n, $"#pushfld8_cached {a[1]}"); break;
                        case "pushfld16_at": Replace(n, $"#pushfld16_cached {a[1]}"); break;
                        case "pushfldflt_at": Replace(n, $"#pushfldflt_cached {a[1]}"); break;
                        case "pushfld8_direct": Replace(n, $"ldy #{a[1]}", "lda (tmpPointer),y", $"sta {a[2]}"); break;
                        case "pushfld16_direct":
                            Replace(n, $"ldy #{a[1]}", "lda (tmpPointer),y", $"sta {a[2]}", "iny", "lda (tmpPointer),y", $"sta {a[2]}+1");
                            break;
                        case "setfld8" when Slot(a[1]) is string value:
                            Replace(n, $"lda {value}", $"ldy #{a[2]}", "sta (tmpPointer),y");
                            break;
                        case "setfld16" when Slot(a[1]) is string low:
                            Replace(n, $"lda {low}", $"ldy #{a[2]}", "sta (tmpPointer),y", $"lda sf({int.Parse(a[1]) - 1})", "iny", "sta (tmpPointer),y");
                            break;
                        case "setfld8_const": Replace(n, $"lda #<{a[1]}", $"ldy #{a[2]}", "sta (tmpPointer),y"); break;
                        case "setfld16_const":
                            Replace(n, $"lda #<{a[1]}", $"ldy #{a[2]}", "sta (tmpPointer),y", $"lda #>{a[1]}", "iny", "sta (tmpPointer),y");
                            break;
                        case "incfld_at": Replace(n, $"ldy #{a[1]}", "lda (tmpPointer),y", "clc", "adc #1", "sta (tmpPointer),y"); break;
                    }
                }
                current = variable;
                continue;
            }

            if (name == "jsr")
            {
                if (args != "resolveObjPtr" || n == 0 || statements[n].BarrierBefore || words[n - 1].name != "ldx" || !IsVariable(words[n - 1].args))
                {
                    current = null;
                    continue;
                }
                var variable = words[n - 1].args;
                if (variable == current && !ReadsX(statements, words, n + 1))
                {
                    Replace(n - 1);
                    Replace(n);
                    // The value only stepped aside for the look-up.
                    if (n >= 2 && n + 2 < statements.Count && !statements[n - 1].BarrierBefore
                        && !statements[n + 1].BarrierBefore && !statements[n + 2].BarrierBefore
                        && words[n - 2] == ("sta", "zp_field_value_low") && words[n + 1].name == "ldy" && words[n + 1].args.StartsWith("#")
                        && words[n + 2] == ("lda", "zp_field_value_low")
                        && !(n + 3 < statements.Count && words[n + 3] == ("lda", "zp_field_value_low")))
                    {
                        Replace(n - 2);
                        Replace(n + 2);
                    }
                }
                current = variable;
                continue;
            }

            if (Instructions.Contains(name))
            {
                if (Writers.Contains(name) && Names(args, current))
                    current = null;
            }
            else if (!Transparent.Contains(name))
                current = null;
            else if (!name.Contains("push") && Names(args, current))
                current = null; // (it may write it)
        }

        if (changed)
            foreach (var line in lines)
                line.Code = line.Code.SelectMany(c => c.Split('\n')).ToList();
    }

    // A static frame's byte as `ldx` has it, null for any other position.
    private static string Slot(string relPos) => int.TryParse(relPos, out var r) && r >= 256 ? $"sf({r})" : null;

    // A plain address: not indexed, indirect, immediate or a macro argument.
    private static bool IsVariable(string args) => Regex.IsMatch(args, @"^(sf\(\d+\)|[A-Za-z_][A-Za-z0-9_]*)$");

    // Whether an operand or a macro's arguments name the variable, by its
    // address or its position (a 16-bit value at r also covers r - 1).
    private static bool Names(string args, string variable)
    {
        if (variable == null)
            return false;
        if (!variable.StartsWith("sf("))
            return Regex.IsMatch(args, $@"\b{Regex.Escape(variable)}\b");
        int r = int.Parse(variable[3..^1]);
        return Regex.IsMatch(args, $@"\b({r}|{r + 1})\b");
    }

    private static bool ReadsX(List<TopOfStackInA.Statement> statements, List<(string name, string args)> words, int n)
    {
        for (; n < statements.Count && !statements[n].BarrierBefore; n++)
        {
            var (name, args) = words[n];
            if (name is "ldx" or "tax" || !Instructions.Contains(name) && name != "jsr")
                return false;
            if (name is "txa" or "stx" or "cpx" or "inx" or "dex" or "jsr" || Regex.IsMatch(args, @",\s*x\b", RegexOptions.IgnoreCase))
                return true;
        }
        return false;
    }
}
