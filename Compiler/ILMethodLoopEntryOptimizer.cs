using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler;

// Drops the jump into a loop's test when the first test is known to pass.
// Roslyn lays out every for/while loop the same way:
//
//         ldc C0 ; stloc i        i = C0
//         br TEST                 jmp TEST        (3 bytes)
//   LOOP: ...body...
//   TEST: ldloc i ; ldc C1
//         blt LOOP                i < C1 -> LOOP
//
// The jump is there for a loop that may run zero times. When i was just set
// to a constant and the test compares it with a constant, the first test's
// outcome is known at compile time: if it branches to LOOP, which is the
// instruction right after the jump, the jump only takes a detour to arrive
// where falling through already goes, so it is dropped (marked Optimized:
// emitted as an `; OPT` comment, and every later pass skips it). The test
// stays: the loop's own back edge, and `continue`, still reach it.
//
// Safe because nothing can run between the store and the test on the entry
// path (the store and the jump must not be branch targets, so no other path
// arrives there with a different i, and the test's ldloc/ldc are not
// targets either), and because both constants are in 0..127, where signed
// and unsigned, 8- and 16-bit comparisons all agree (the runtime compares
// an `int` as 8 bits). Only raw IL lines no other pass has fused yet are
// considered, so it runs first in the optimizer set. The control-flow graph
// (ILMethodNextInstructionPass) is rewired to match: the store now falls
// through to LOOP, the dropped jump is no longer the test's predecessor;
// ILMethodCachedFieldAccessPass's dataflow reads it.
class ILMethodLoopEntryOptimizer : ICompilerMethodPass
{
    const int MaxConstant = 127;

    public void Execute(CompilerMethodContext context)
    {
        if (!context.TypeContext.CompilerContext.Optimize)
            return;

        var lines = context.Lines;
        for (int i = 2; i < lines.Count - 1; i++)
        {
            var jump = lines[i];
            if (jump.Optimized || jump.OpCode is not (ILOpCode.Br or ILOpCode.Br_s) || !string.IsNullOrEmpty(jump.Label))
                continue;
            var store = lines[i - 1];
            var constant = lines[i - 2];
            if (store.Optimized || constant.Optimized || store.Operation is not OpStloc stloc || !string.IsNullOrEmpty(store.Label))
                continue;
            if (!TryConstant(constant, out int start))
                continue;
            // The loop body's first line: only its label matters (a line an
            // earlier pass already replaced keeps it, as an `; OPT` comment).
            var body = lines[i + 1];
            if (string.IsNullOrEmpty(body.Label))
                continue;
            if (jump.SourceMethod != null || store.SourceMethod != null || constant.SourceMethod != null)
                continue;

            int test = lines.FindIndex(l => l.Label == jump.RawParameter?.ToString());
            if (test < 0 || test + 2 >= lines.Count)
                continue;
            var load = lines[test];
            var bound = lines[test + 1];
            var branch = lines[test + 2];
            if (load.Optimized || bound.Optimized || branch.Optimized)
                continue;
            if (load.SourceMethod != null || bound.SourceMethod != null || branch.SourceMethod != null)
                continue;
            if (load.Operation is not OpLdloc ldloc || ldloc.VarIndex != stloc.VarIndex)
                continue;
            if (!string.IsNullOrEmpty(bound.Label) || !string.IsNullOrEmpty(branch.Label))
                continue;
            if (!TryConstant(bound, out int limit))
                continue;
            if (branch.RawParameter?.ToString() != body.Label)
                continue;
            if (!Taken(branch.OpCode, start, limit))
                continue;

            jump.Optimized = true;
            Rewire(store, jump, body);
        }
    }

    // ldc.i4 (any form) with a value in 0..MaxConstant.
    static bool TryConstant(ILOperation line, out int value)
    {
        value = 0;
        if (line.Operation is not OpLdConst || line.RawParameter is not int v)
            return false;
        if (line.OpCode is not (ILOpCode.Ldc_i4 or ILOpCode.Ldc_i4_s or ILOpCode.Ldc_i4_0 or ILOpCode.Ldc_i4_1
            or ILOpCode.Ldc_i4_2 or ILOpCode.Ldc_i4_3 or ILOpCode.Ldc_i4_4 or ILOpCode.Ldc_i4_5
            or ILOpCode.Ldc_i4_6 or ILOpCode.Ldc_i4_7 or ILOpCode.Ldc_i4_8))
            return false;
        if (v < 0 || v > MaxConstant)
            return false;
        value = v;
        return true;
    }

    // Whether `a <op> b` holds, for the compare-and-branch opcodes.
    static bool Taken(ILOpCode op, int a, int b) => op switch
    {
        ILOpCode.Blt or ILOpCode.Blt_s or ILOpCode.Blt_un or ILOpCode.Blt_un_s => a < b,
        ILOpCode.Ble or ILOpCode.Ble_s or ILOpCode.Ble_un or ILOpCode.Ble_un_s => a <= b,
        ILOpCode.Bgt or ILOpCode.Bgt_s or ILOpCode.Bgt_un or ILOpCode.Bgt_un_s => a > b,
        ILOpCode.Bge or ILOpCode.Bge_s or ILOpCode.Bge_un or ILOpCode.Bge_un_s => a >= b,
        ILOpCode.Bne_un or ILOpCode.Bne_un_s => a != b,
        ILOpCode.Beq or ILOpCode.Beq_s => a == b,
        _ => false,
    };

    static void Rewire(ILOperation store, ILOperation jump, ILOperation body)
    {
        store.NextInstructions.Remove(jump);
        if (!store.NextInstructions.Contains(body))
            store.NextInstructions.Add(body);
        if (!body.PreviousInstructions.Contains(store))
            body.PreviousInstructions.Add(store);
        foreach (var next in jump.NextInstructions)
            next.PreviousInstructions.Remove(jump);
        jump.NextInstructions.Clear();
        jump.PreviousInstructions.Clear();
    }
}
