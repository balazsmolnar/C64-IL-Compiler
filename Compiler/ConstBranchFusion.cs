using System.Collections.Generic;

namespace Compiler;

// A 16-bit variable pushed only to be compared with a constant by the very
// next statement (`#locals_push_value16 r` / `#stack_push_var16 a`, then
// `#branch_*_const16 v, label`) is compared where it is instead:
// `#branch_mem_const16 cc, mode, r, v, label` (asm/helper/branch.asm) reads
// its two bytes with lda instead of pushing them and pulling them back.
// Saves 2 bytes per compare (4 for == and !=) and the stack round trip.
//
// Works on the emitted text, like TopOfStackInA (which runs after it), so it
// sees a local, a promoted parameter, a static-frame slot and a static field
// alike, whatever optimizer produced the push. Not across a branch target:
// another path may arrive there with the value already on the stack. The Y
// register is left as the push left it (ls_ldy1 for a plain local, nothing
// for the others), so ILMethodEmitPass's YRegisterTracker stays right.
static class ConstBranchFusion
{
    // producer macro -> branch_mem_const16 mode
    private static readonly Dictionary<string, int> Producers = new()
    {
        ["locals_push_value16_ky"] = 0,
        ["locals_push_value16"] = 1,
        ["stack_push_var16"] = 2,
    };

    // branch_*_const16 macro -> compare
    private static readonly Dictionary<string, string> Branches = new()
    {
        ["branch_equal_const16"] = "eq",
        ["branch_not_equal_const16"] = "ne",
        ["branch_less_const16"] = "lt",
        ["branch_less_equal_const16"] = "le",
        ["branch_greater_const16"] = "gt",
        ["branch_greater_equal_const16"] = "ge",
        ["branch_less_unsigned_const16"] = "lt_u",
        ["branch_less_equal_unsigned_const16"] = "le_u",
        ["branch_greater_unsigned_const16"] = "gt_u",
        ["branch_greater_equal_unsigned_const16"] = "ge_u",
    };

    public static void Apply(List<TopOfStackInA.Line> lines)
    {
        var statements = TopOfStackInA.Statements(lines);
        for (int n = 0; n + 1 < statements.Count; n++)
        {
            var ps = statements[n];
            var cs = statements[n + 1];
            if (cs.BarrierBefore)
                continue;
            var producerText = lines[ps.Line].Code[ps.Index];
            var consumerText = lines[cs.Line].Code[cs.Index];
            var (pName, pArgs) = TopOfStackInA.WordsOf(producerText);
            var (cName, cArgs) = TopOfStackInA.WordsOf(consumerText);
            if (!Producers.TryGetValue(pName, out var mode) || !Branches.TryGetValue(cName, out var cc))
                continue;
            if (pArgs.Contains(','))
                continue;

            var comment = producerText.Contains(';') ? " ;" + producerText.Substring(producerText.IndexOf(';') + 1) : "";
            lines[ps.Line].Code[ps.Index] = $"    #branch_mem_const16 \"{cc}\", {mode}, {pArgs}, {cArgs}{comment}";
            lines[cs.Line].Code[cs.Index] = "  ; FUSED " + consumerText.TrimStart();
            n++;
        }
    }
}
