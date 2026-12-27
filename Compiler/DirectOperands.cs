using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Compiler;

// Uses an operand where it is, instead of taking it through the stack.
//
// A two-operand operation pulls its right operand into zp_param1 and its
// left one after it: `x + y` with x on the stack is
//     lda y / sta zp_param1_low / pla / clc / adc zp_param1_low / pha.
// When an operand is something an instruction can address -- a constant, a
// static field, a local, an array element -- it needs neither the stack nor
// zero page: pla / clc / adc y / pha.
//
// Works on the emitted statements, after ConstBranchFusion and before
// TopOfStackInA (which then drops the remaining pla/pha pairs), so it does
// not matter which optimizer produced an operand. Handled:
//   - the right operand is simple (pushed right before the operation);
//   - both are: no stack at all;
//   - only the left one is, and everything between its push and the
//     operation just computes the right one (the PureMacros below): the push
//     goes away and the operation is turned round: a + b = b + a,
//     a - b = ~b + 1 + a (eor #$ff / sec / adc a, which also leaves exactly
//     the C, N and V of the subtraction a - b), a < b = b > a;
//   - a 16-bit result stored by the next statement goes straight there, and
//     one cut to 8 bits by it (conv_16_8) loses its high byte early;
//   - conv_16_8 / conv_8_16 of a simple operand is a simple operand.
//
// Nothing is moved across a branch target. A signed 8-bit comparison
// takes the overflow of the subtraction into account (V, which only sbc
// sets), or flips both sign bits when one side is a constant. YRegisterTracker has already run: a "_ky" macro relies on
// Y = stackPointer, so whenever a push that loaded it is replaced, the
// replacement loads it too.
//
// C64_DIRECT_OPERANDS=0 turns it off, to rule it in or out for a bug.
static class DirectOperands
{
    // Something an instruction can use as its operand.
    private class Operand
    {
        public string Lo, Hi;                 // instruction operands; Hi null for one byte
        public long? Constant;
        public List<string> Before = new();   // clobbers A: ahead of the pull
        public List<string> Setup = new();    // leaves A alone: between the pull and the use
        public bool Dynamic;                  // addressed by Y = stackPointer
        public bool Late;                     // only valid at the place it was pushed (Y, tmpPointer)
        public bool Wide => Hi != null;
    }

    private class Node
    {
        public List<(int line, int index)> Covers = new();
        public string Name, Args;
        public bool Barrier;
        public Operand Simple;
        public (int pop, int push)? Pure;     // no side effect but these stack bytes
        public List<string> Code;             // replacement text, null: as it was
    }

    // Macros that only compute: bytes pulled, bytes pushed. None writes a
    // field, a local or anything else a simple operand can name.
    private static readonly Dictionary<string, (int, int)> PureMacros = BuildPure();

    private static Dictionary<string, (int, int)> BuildPure()
    {
        var d = new Dictionary<string, (int, int)>();
        void Add(int pop, int push, params string[] names)
        {
            foreach (var n in names)
                d[n] = (pop, push);
        }
        Add(0, 1, "stack_push_int", "stack_push_int8", "stack_push_var", "stack_push_var8", "locals_push_value8", "locals_push_value8_ky",
            "zp_push_value8", "pushfld8", "pushfld8_at", "pushfld8_cached");
        Add(0, 2, "stack_push_int16", "stack_push_var16", "stack_push_pointer", "locals_push_value16", "locals_push_value16_ky",
            "pushfld16", "pushfld16_at", "pushfld16_cached", "arith16_direct");
        Add(1, 1, "ldfld8", "ldlen", "ldelem_at", "and8_const", "or8_const", "xor8_const", "mul_shift_const8", "div_shift_const8",
            "sar_shift_const8", "div_const8", "rem_const8", "rem_mask8", "not8", "negate8",
            "compareEqual_const8", "compareLess_const8", "compareLess_unsigned_const8", "compareGreater_const8", "compareGreater_unsigned_const8");
        Add(1, 2, "ldfld16", "ldelem16_at", "conv_8_16", "conv_i8_16");
        Add(2, 1, "ldelem", "ldelemRef", "conv_16_8", "add8", "sub8", "mul8", "and8", "or8", "xor8",
            "compareEqual8", "compareLess8", "compareLess_unsigned8", "compareGreater8", "compareGreater_unsigned8");
        Add(2, 2, "ldelem16", "arith16_stack", "mul_shift_const16", "div_shift_const16", "sar_shift_const16", "div_const16", "rem_const16",
            "rem_mask16", "not16", "negate16", "and16_const", "or16_const", "xor16_const");
        Add(4, 2, "add16", "sub16", "mul16", "and16", "or16", "xor16");
        Add(4, 1, "compareEqual16", "compareLess16", "compareGreater16", "compareLess_unsigned16", "compareGreater_unsigned16");
        return d;
    }

    private static readonly Dictionary<string, string> Relations = new()
    {
        ["branch_equal"] = "eq", ["branch_not_equal"] = "ne", ["branch_less"] = "lt", ["branch_less_equal"] = "le",
        ["branch_greater"] = "gt", ["branch_greater_equal"] = "ge",
        ["compareEqual"] = "eq", ["compareLess"] = "lt", ["compareGreater"] = "gt",
    };

    public static void Apply(List<TopOfStackInA.Line> lines)
    {
        if (Environment.GetEnvironmentVariable("C64_DIRECT_OPERANDS") == "0")
            return;
        var nodes = new List<Node>();
        foreach (var s in TopOfStackInA.Statements(lines))
        {
            var (name, args) = TopOfStackInA.WordsOf(lines[s.Line].Code[s.Index]);
            nodes.Add(new Node { Covers = { (s.Line, s.Index) }, Name = name, Args = args, Barrier = s.BarrierBefore });
        }

        bool changed = false;
        for (int n = 0; n < nodes.Count; n++)
        {
            var node = nodes[n];
            node.Simple = SimpleOf(node);
            if (PureMacros.TryGetValue(node.Name, out var effect))
                node.Pure = effect;
            // Fused code pushes with plain instructions.
            if (node.Name == "pha" && node.Args == "" && n > 0 && !node.Barrier && nodes[n - 1].Code == null
                && nodes[n - 1].Name == "lda" && RawOperand(nodes[n - 1].Args) is Operand raw)
            {
                nodes[n - 1].Simple = raw;
                nodes[n - 1].Pure = (0, 1);
                Merge(nodes, n - 1, n, null);
                nodes[n - 1].Name = "";
                n--;
                continue;
            }
            if (Combine(nodes, ref n))
                changed = true;
        }
        if (!changed)
            return;

        foreach (var node in nodes.Where(x => x.Code != null))
        {
            foreach (var (line, index) in node.Covers)
                lines[line].Code[index] = "  ; FUSED " + lines[line].Code[index].TrimStart();
            var last = node.Covers[^1];
            lines[last.line].Code[last.index] += "\n" + string.Join("\n", node.Code.Select(c => "    " + c));
        }
        foreach (var line in lines)
            line.Code = line.Code.SelectMany(c => c.Split('\n')).ToList();
    }

    // Node `to` takes in the ones from `from` on.
    private static void Merge(List<Node> nodes, int from, int to, List<string> code)
    {
        var first = nodes[from];
        for (int k = from + 1; k <= to; k++)
            first.Covers.AddRange(nodes[k].Covers);
        first.Code = code;
        nodes.RemoveRange(from + 1, to - from);
    }

    private static Operand RawOperand(string args)
    {
        if (args.Length == 0 || args.Replace(" ", "").EndsWith(",x", StringComparison.OrdinalIgnoreCase) || args.Contains('\\'))
            return null;
        // (Y or tmpPointer as this very place has them.)
        return new Operand { Lo = args, Late = args.Contains(',') || (args.StartsWith("(") && args.Contains(')')) };
    }

    private static Operand SimpleOf(Node node)
    {
        var a = node.Args;
        switch (node.Name)
        {
            case "stack_push_int":
            case "stack_push_int8":
                return new Operand { Lo = $"#<({a})", Constant = Number(a) is long b ? b & 0xFF : null };
            case "stack_push_int16":
                return new Operand { Lo = $"#<({a})", Hi = $"#>({a})", Constant = Number(a) is long w ? w & 0xFFFF : null };
            case "stack_push_pointer":
                // (as the macro has it: 64tass takes a parenthesized address for an indirect one)
                return new Operand { Lo = $"#<{a}", Hi = $"#>{a}" };
            case "stack_push_var":
            case "stack_push_var8":
            case "zp_push_value8":
                return new Operand { Lo = a };
            case "stack_push_var16":
                return new Operand { Lo = a, Hi = $"{a}+1" };
            case "locals_push_value8":
            case "locals_push_value8_ky":
                return Local(a, false, node.Name.EndsWith("_ky"));
            case "locals_push_value16":
            case "locals_push_value16_ky":
                return Local(a, true, node.Name.EndsWith("_ky"));
            case "pushfld8_cached":
                return new Operand { Lo = "(tmpPointer),y", Setup = { $"ldy #{a}" }, Late = true };
            case "pushfld8_at":
                {
                    var parts = a.Split(',');
                    if (parts.Length != 2 || Local(parts[0], false, false) is not Operand handle)
                        return null;
                    var o = new Operand { Lo = "(tmpPointer),y", Late = true };
                    o.Before.AddRange(handle.Setup);
                    o.Before.Add($"ldx {handle.Lo}");
                    o.Before.Add("jsr resolveObjPtr");
                    o.Before.Add($"ldy #{parts[1].Trim()}");
                    return o;
                }
        }
        return null;
    }

    // localsStack.asm's ls_op, with the `ldy stackPointer` of a dynamic slot.
    private static Operand Local(string relPos, bool wide, bool yKnown)
    {
        if (!int.TryParse(relPos.Trim(), out var r))
            return null;
        if (r >= 256)
            return new Operand { Lo = $"sf({r})", Hi = wide ? $"sf({r - 1})" : null };
        var o = new Operand { Lo = $"localsStack-{r},y", Hi = wide ? $"localsStack-{r}+1,y" : null, Dynamic = true };
        if (!yKnown)
            o.Setup.Add("ldy stackPointer");
        return o;
    }

    private static long? Number(string s) =>
        long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    // The simple operand of `bytes` bytes pushed by the nodes ending at
    // `end`: one node, or two one-byte ones (high, then low: how
    // ILMethodWiden8To16Optimizer widens). `start` is its first node.
    private static Operand Take(List<Node> nodes, int end, int bytes, out int start)
    {
        start = end;
        if (end < 0 || nodes[end].Simple is not Operand o)
            return null;
        if (o.Wide)
            return bytes == 2 ? o : null;
        if (bytes == 1)
            return o;
        if (end < 1 || nodes[end].Barrier || nodes[end - 1].Simple is not Operand hi || hi.Wide
            || o.Before.Count + hi.Before.Count > 0 || (o.Late && o.Setup.Count > 0) || (hi.Late && hi.Setup.Count > 0)
            || (o.Late && hi.Dynamic) || (o.Dynamic && hi.Late))
            return null;
        start = end - 1;
        return new Operand
        {
            Lo = o.Lo,
            Hi = hi.Lo,
            Setup = hi.Setup.Concat(o.Setup).Distinct().ToList(),
            Dynamic = o.Dynamic || hi.Dynamic,
            Late = o.Late || hi.Late,
            Constant = o.Constant is long l && hi.Constant is long h ? h * 256 + l : null,
        };
    }

    private static readonly string[] Pull = { "#stack_pull_int_a" };

    private static bool Combine(List<Node> nodes, ref int n)
    {
        var node = nodes[n];
        if (node.Barrier && node.Name != "arith16_direct")
            return false;

        if (node.Name is "conv_16_8" or "conv_8_16")
        {
            bool narrow = node.Name == "conv_16_8";
            var o = Take(nodes, n - 1, narrow ? 2 : 1, out var from);
            if (o == null || o.Before.Count > 0)
                return false;
            var result = new Operand
            {
                Lo = o.Lo, Hi = narrow ? null : "#0", Setup = o.Setup, Dynamic = o.Dynamic, Late = o.Late,
                Constant = narrow ? o.Constant & 0xFF : o.Constant,
            };
            var code = new List<string>(o.Setup);
            if (!narrow)
                code.AddRange(new[] { "lda #0", "pha" });
            code.AddRange(new[] { $"lda {o.Lo}", "pha" });
            Merge(nodes, from, n, code);
            nodes[from].Name = "";
            nodes[from].Simple = result;
            nodes[from].Pure = (0, narrow ? 1 : 2);
            n = from;
            return true;
        }

        if (node.Name is "stfld8" or "stfld16")
            return StoreField(nodes, n, node.Name == "stfld8" ? 1 : 2);
        if (node.Name.EndsWith("8_tail") && node.Name[..^6] is "add" or "sub" or "and" or "or" or "xor")
            return FusedOperation(nodes, ref n, node.Name[..^6]);

        // Which operation, on operands of how many bytes?
        string op = null, relation = null, label = null;
        bool signed = true;
        int bytes = 0;
        Operand a = null, b = null;
        int start = n;
        if (node.Name is "arith16_direct" or "arith16_stack")
        {
            var p = node.Args.Split(',').Select(x => x.Trim()).ToArray();
            op = p[0] == "0" ? "add" : "sub";
            bytes = 2;
            b = Arith16Operand(p[^2], p[^1]);
            if (b == null)
                return false;
            if (node.Name == "arith16_direct")
            {
                a = Arith16Operand(p[1], p[2]);
                if (a == null)
                    return false;
            }
        }
        else
        {
            var name = node.Name;
            if (name.EndsWith("16"))
                (bytes, name) = (2, name[..^2]);
            else if (name.EndsWith("8"))
                (bytes, name) = (1, name[..^1]);
            else
                return false;
            if (name is "add" or "sub" or "mul" or "and" or "or" or "xor")
                op = name;
            else
            {
                if (name.EndsWith("_unsigned"))
                    (signed, name) = (false, name[..^"_unsigned".Length]);
                if (!Relations.TryGetValue(name, out relation))
                    return false;
                if (name.StartsWith("branch"))
                    label = node.Args;
            }
            b = Take(nodes, n - 1, bytes, out start);
        }

        // The left operand too?
        bool reversed = false;
        if (b != null && a == null && !b.Late && (start == n || !nodes[start].Barrier) && Take(nodes, start - 1, bytes, out var s2) is Operand left && !left.Late)
        {
            a = left;
            start = s2;
        }
        else if (b == null)
        {
            // Back over the statements that compute the right operand.
            int need = bytes, k = n;
            while (need > 0)
            {
                k--;
                if (k < 0 || nodes[k].Barrier || nodes[k].Pure is not (int pop, int push) || push > need)
                    return false;
                need += pop - push;
            }
            // (k's own barrier was checked: nothing arrives after the push.)
            b = Take(nodes, k - 1, bytes, out start);
            if (b == null || b.Late || b.Dynamic)
                return false;
            // Only the push itself goes; the code between stays where it is.
            reversed = true;
            var code = Build(op, relation, signed, label, bytes, null, b, true, nodes, ref n, out var pushes);
            for (int j = start; j < k; j++)
                nodes[j].Code = new List<string>();
            nodes[n].Code = code;
            nodes[n].Name = "";
            nodes[n].Simple = null;
            nodes[n].Pure = null;
            // One node for the whole expression, so that an outer operation
            // can look past it.
            if (pushes > 0)
                nodes[n].Pure = (bytes, pushes);
            for (int j = start; j < k; j++)
            {
                nodes[j].Name = "";
                nodes[j].Simple = null;
                nodes[j].Pure = (0, 0);
            }
            return true;
        }

        {
            var code = Build(op, relation, signed, label, bytes, a, b, reversed, nodes, ref n, out var pushes);
            Merge(nodes, start, n, code);
            nodes[start].Name = "";
            nodes[start].Simple = null;
            nodes[start].Pure = pushes > 0 ? (a == null ? bytes : 0, pushes) : null;
            n = start;
            return true;
        }
    }

    private static Operand Arith16Operand(string kind, string v)
    {
        if (kind == "0")
            return new Operand { Lo = $"#<({v})", Hi = $"#>({v})", Constant = Number(v) is long c ? c & 0xFFFF : null };
        return Local(v, true, false);
    }

    private static string Mirror(string relation) => relation switch
    {
        "lt" => "gt", "gt" => "lt", "le" => "ge", "ge" => "le", _ => relation,
    };

    // The code of `x op m`: x is on the stack when null; `reversed`: x is
    // the operation's right operand and m its left one. May take in the
    // statement after the operation (n moves on to it). `pushes`: bytes left
    // on the stack, 0 when the result went elsewhere.
    private static List<string> Build(string op, string relation, bool signed, string label, int bytes,
        Operand x, Operand m, bool reversed, List<Node> nodes, ref int n, out int pushes)
    {
        var code = new List<string>();
        void Emit(params string[] text) => code.AddRange(text);
        // The start: everything ready, x's low byte in A.
        void Begin(params string[] alsoSetup)
        {
            Emit(m.Before.ToArray());
            if (x == null)
                Emit(Pull);
            Emit((x?.Setup ?? new List<string>()).Concat(m.Setup).Concat(alsoSetup).Distinct().ToArray());
            if (x != null)
                Emit($"lda {x.Lo}");
        }
        string High() => x == null ? "pla" : $"lda {x.Hi}";

        if (relation != null)
        {
            if (reversed)
                relation = Mirror(relation);
            pushes = label == null ? 1 : 0;
            // A constant on the right is the cheaper way round.
            if (bytes == 1 && signed && relation is not ("eq" or "ne") && x?.Constant != null && m.Constant == null)
            {
                (x, m) = (m, x);
                relation = Mirror(relation);
            }
            // x <= c is x < c + 1, x > c is x >= c + 1.
            long top = bytes == 1 ? (signed ? 0x7F : 0xFF) : signed ? 0x7FFF : 0xFFFF;
            if (relation is ("le" or "gt") && m.Constant is long c && c != top)
            {
                c = (c + 1) & (bytes == 1 ? 0xFF : 0xFFFF);
                m = new Operand { Lo = $"#<({c})", Hi = bytes == 2 ? $"#>({c})" : null, Constant = c };
                relation = relation == "le" ? "lt" : "ge";
            }
            else if (relation is ("le" or "gt") && x != null && (bytes == 2 || !signed))
            {
                (x, m) = (m, x);
                relation = Mirror(relation);
            }

            if (bytes == 1)
            {
                Begin();
                if (signed && relation is not ("eq" or "ne"))
                {
                    if (relation is "lt" or "ge" && m.Constant is long k)
                    {
                        if (label != null)
                            Emit($"#branch_a_{(relation == "lt" ? "less" : "greater_equal")}_const {k}, {label}");
                        else
                            Emit($"#bool_a_less_const {k}");
                    }
                    else
                    {
                        // x - m, or x - m - 1, which is negative for x <= m.
                        Emit(relation is "lt" or "ge" ? "sec" : "clc", $"sbc {m.Lo}");
                        if (label != null)
                            Emit($"#branch_after_sbc_{(relation is "lt" or "le" ? "less" : "greater_equal")} {label}");
                        else
                            Emit("#bool_after_sbc_less");
                    }
                    if (label == null)
                    {
                        if (relation is "ge" or "gt")
                            Emit("eor #1");
                        Emit("pha");
                    }
                }
                else if (label != null)
                {
                    Emit($"cmp {m.Lo}");
                    Emit(relation switch
                    {
                        "eq" => new[] { $"beq {label}" },
                        "ne" => new[] { $"bne {label}" },
                        "lt" => new[] { $"bcc {label}" },
                        "ge" => new[] { $"bcs {label}" },
                        "le" => new[] { $"bcc {label}", $"beq {label}" },
                        _ => new[] { $"#branch_after_cmp_greater_unsigned {label}" },
                    });
                }
                else if (relation is "lt" or "ge")
                {
                    // C = x >= m
                    Emit($"cmp {m.Lo}", "lda #0", "rol a");
                    if (relation == "lt")
                        Emit("eor #1");
                    Emit("pha");
                }
                else
                {
                    Emit("ldx #0", $"cmp {m.Lo}");
                    Emit(relation == "eq" ? "#bool_after_cmp_equal" : "#bool_after_cmp_greater_unsigned", "pha");
                }
                return code;
            }

            if (relation is "eq" or "ne")
            {
                Begin();
                Emit($"eor {m.Lo}", "sta zp_tmp3", High(), $"eor {m.Hi}", "ora zp_tmp3");
                if (label != null)
                    Emit($"{(relation == "eq" ? "beq" : "bne")} {label}");
                else
                    Emit("#bool_if_zero", "pha");
                return code;
            }

            // The flags of x - m, or for le/gt with x on the stack of m - x.
            Begin();
            if (relation is "lt" or "ge")
                Emit($"cmp {m.Lo}", High(), $"sbc {m.Hi}");
            else
            {
                Emit("eor #$ff", "sec", $"adc {m.Lo}", High(), "eor #$ff", $"adc {m.Hi}");
                relation = Mirror(relation);
            }
            if (label != null)
                Emit(signed ? $"#branch_after_sbc_{(relation == "lt" ? "less" : "greater_equal")} {label}" : $"{(relation == "lt" ? "bcc" : "bcs")} {label}");
            else
            {
                if (signed)
                    Emit("#bool_after_sbc_less");
                else
                    Emit("lda #0", "rol a");
                if (signed == (relation == "ge"))
                    Emit("eor #1");
                Emit("pha");
            }
            return code;
        }

        if (op == "mul")
        {
            pushes = bytes;
            Begin();
            if (bytes == 1)
                Emit("sta zp_param1_low", $"lda {m.Lo}", "sta zp_param2_low", "#mul8_tail");
            else
                Emit("sta zp_param1_low", High(), "sta zp_param1_high", $"lda {m.Lo}", "sta zp_param2_low", $"lda {m.Hi}", "sta zp_param2_high", "#mul16_tail");
            return code;
        }

        var (start, use) = op switch
        {
            "add" => ("clc", "adc"),
            "sub" => ("sec", reversed ? "adc" : "sbc"),
            "and" => (null, "and"),
            "or" => (null, "ora"),
            _ => (null, "eor"),
        };
        bool invert = op == "sub" && reversed;
        void Low()
        {
            if (invert)
                Emit("eor #$ff");
            if (start != null)
                Emit(start);
            Emit($"{use} {m.Lo}");
        }

        if (bytes == 1)
        {
            if (x != null && !reversed && op is "add" or "sub" && Step(nodes, ref n, x.Lo, op, m.Constant) is string step)
            {
                pushes = 0;
                Emit(step.Split('\n'));
                return code;
            }
            pushes = 1;
            Begin();
            Low();
            Emit("pha");
            return code;
        }

        var next = n + 1 < nodes.Count && !nodes[n + 1].Barrier ? nodes[n + 1] : null;
        if (next?.Name == "conv_16_8")
        {
            pushes = 1;
            Begin();
            Low();
            if (x == null)
                Emit("tax", "pla", "txa");
            Emit("pha");
            TakeNext(nodes, ref n);
            return code;
        }

        var dest = next?.Name switch
        {
            "stack_pull_int16" => new Operand { Lo = next.Args, Hi = $"{next.Args}+1" },
            "locals_pull_value16" => Local(next.Args, true, false),
            "locals_pull_value16_ky" => Local(next.Args, true, true),
            _ => null,
        };
        if (dest != null && !(dest.Dynamic && m.Late))
        {
            pushes = 0;
            TakeNext(nodes, ref n);
            // x += c, c below 256: the high byte only changes on a carry.
            if (x != null && !reversed && op is ("add" or "sub") && !dest.Dynamic && x.Lo == dest.Lo && x.Hi == dest.Hi && m.Constant is >= 0 and < 256)
            {
                Emit($"#{op}16_small {dest.Lo}, {dest.Hi}, {m.Constant}");
                return code;
            }
            Begin(dest.Setup.ToArray());
            Low();
            Emit($"sta {dest.Lo}", High());
            if (invert)
                Emit("eor #$ff");
            Emit($"{use} {m.Hi}", $"sta {dest.Hi}");
            return code;
        }

        pushes = 2;
        Begin();
        Low();
        Emit("tax", High());
        if (invert)
            Emit("eor #$ff");
        Emit($"{use} {m.Hi}", "pha", "txa", "pha");
        return code;
    }

    // `x = x + 1` for a byte at a fixed address: inc x (and inc / dec twice
    // for 2, as fast and shorter). Null when that is not what is stored next.
    private static string Step(List<Node> nodes, ref int n, string variable, string op, long? constant)
    {
        if (constant is not long c || variable.Contains(',') || variable.Contains('(') && !variable.StartsWith("sf(") || variable.StartsWith("#"))
            return null;
        int by = (int)((op == "add" ? c : 256 - c) & 0xFF);
        if (by is not (1 or 2 or 254 or 255))
            return null;
        var next = n + 1 < nodes.Count && !nodes[n + 1].Barrier ? nodes[n + 1] : null;
        var destination = next?.Name switch
        {
            "locals_pull_value8" when !next.Args.Contains(',') || next.Args.Split(',')[1].Trim() == "0" => Local(next.Args.Split(',')[0], false, false),
            "zp_pull_value8" or "stack_pull_int8" or "stack_pull_int" => new Operand { Lo = next.Args },
            _ => null,
        };
        if (destination == null || destination.Dynamic || destination.Lo != variable)
            return null;
        TakeNext(nodes, ref n);
        var one = $"{(by < 128 ? "inc" : "dec")} {variable}";
        return by is 1 or 255 ? one : one + "\n" + one;
    }

    // An operation OpFusedIntBinOp put together: the right operand copied to
    // zp_param1_low, the left one loaded into A (its address may need X, Y
    // and an object look-up), then the operation. The right operand is used
    // where it is.
    private static bool FusedOperation(List<Node> nodes, ref int n, string op)
    {
        int k = n - 1;
        for (; k >= 0 && !nodes[k + 1].Barrier; k--)
        {
            var name = nodes[k].Name;
            if (nodes[k].Code != null || name is "copy_int8_const" or "locals_copy_value8" or "locals_copy_value8_ky")
                break;
            if (name is not ("lda" or "ldx" or "ldy") && !(name == "jsr" && nodes[k].Args == "resolveObjPtr"))
                return false;
        }
        if (k < 0 || k >= n - 1 || nodes[k + 1].Barrier || nodes[k].Code != null)
            return false;
        var parts = nodes[k].Args.Split(',').Select(p => p.Trim()).ToArray();
        if (parts.Length != 2 || parts[1] != "zp_param1_low")
            return false;
        var right = nodes[k].Name == "copy_int8_const"
            ? new Operand { Lo = $"#<({parts[0]})", Constant = Number(parts[0]) is long c ? c & 0xFF : null }
            : Local(parts[0], false, false);
        if (right == null)
            return false;

        // The copy left Y = stackPointer, which the load behind it (and the
        // operand itself, when nothing else is loaded into Y) counts on.
        nodes[k].Code = right.Dynamic && nodes[k].Name != "locals_copy_value8_ky" ? new List<string>(right.Setup) : new List<string>();
        if (!nodes.Skip(k + 1).Take(n - k - 1).Any(x => x.Name == "ldy"))
            right.Setup.Clear();
        nodes[k].Name = "";
        var node = nodes[n];
        for (int j = k; j < n; j++)
            nodes[j].Pure = (0, 0);
        if (op is "add" or "sub" && n - k == 2 && nodes[n - 1].Name == "lda" && Step(nodes, ref n, nodes[n - 1].Args, op, right.Constant) is string step)
        {
            nodes[n - 1].Code = new List<string>();
            nodes[n - 1].Name = "";
            node.Code = step.Split('\n').ToList();
            node.Name = "";
            node.Pure = null;
            return true;
        }
        var (start, use) = op switch { "add" => ("clc", "adc"), "sub" => ("sec", "sbc"), "and" => (null, "and"), "or" => (null, "ora"), _ => (null, "eor") };
        node.Code = new List<string>(right.Setup);
        if (start != null)
            node.Code.Add(start);
        node.Code.Add($"{use} {right.Lo}");
        node.Code.Add("pha");
        node.Name = "";
        node.Pure = (0, 1);
        return true;
    }

    // object.field = value, the object in a variable: its handle is not
    // pushed ahead of the value but loaded for the store.
    private static bool StoreField(List<Node> nodes, int n, int bytes)
    {
        int need = bytes, k = n;
        while (need > 0)
        {
            k--;
            if (k < 0 || nodes[k].Barrier || nodes[k].Pure is not (int pop, int push) || push > need)
                return false;
            need += pop - push;
        }
        var handle = Take(nodes, k - 1, 1, out var start);
        if (handle == null || handle.Late || handle.Dynamic || handle.Constant != null || handle.Before.Count > 0 || handle.Lo.StartsWith("#"))
            return false;
        var node = nodes[n];
        var pos = node.Args;
        node.Code = new List<string>(Pull) { "sta zp_field_value_low" };
        if (bytes == 2)
            node.Code.AddRange(new[] { "pla", "sta zp_field_value_high" });
        node.Code.AddRange(new[] { $"ldx {handle.Lo}", "jsr resolveObjPtr", $"ldy #{pos}", "lda zp_field_value_low", "sta (tmpPointer),y" });
        if (bytes == 2)
            node.Code.AddRange(new[] { "lda zp_field_value_high", "iny", "sta (tmpPointer),y" });
        node.Name = "";
        for (int j = start; j < k; j++)
        {
            nodes[j].Code = new List<string>();
            nodes[j].Name = "";
            nodes[j].Simple = null;
            nodes[j].Pure = null;
        }
        return true;
    }

    // Node n takes in the statement after it.
    private static void TakeNext(List<Node> nodes, ref int n)
    {
        nodes[n].Covers.AddRange(nodes[n + 1].Covers);
        nodes.RemoveAt(n + 1);
    }
}
