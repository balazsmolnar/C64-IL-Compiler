using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler;

// Static arrays at a fixed address.
//
// An array is a heap object: a static field holds its 1-byte handle, and
// every access looks the address up in the object table (ldx field / jsr
// resolveObjPtr / lda (tmpPointer),y). But most static arrays are tables or
// buffers the program only ever indexes. For those the address can be known
// at assembly time: this pass finds them, and the element is then simply
// `lda field,y` -- or `lda field+3` for a constant index.
//
// A static field qualifies when its element is 1 or 2 bytes (numbers, bools,
// enums, string pointers; not float, not object references, which the
// garbage collector has to find) and, in all live code,
//   - it is only read to be indexed (ldelem, stelem, a compound assignment's
//     ldelema) or for its Length: never compared with null, copied, passed
//     on, returned or taken the address of;
//   - it is only assigned freshly made arrays, `new T[constant]` or constant
//     initializers, all of the same length.
// Nothing else can then hold a reference to the array, so assigning a new
// one is the same as setting the old one's bytes again:
//   - a table assigned in one place and never written to is used right where
//     its values already are in the program (no copy, no code at all);
//   - any other array gets its bytes in StaticArrays (objectTables.asm), RAM
//     after the program that costs nothing in the .prg and is cleared once at
//     startup (#clear_static_arrays). The assignment becomes a short loop
//     that clears it or copies its initial values, and nothing at all for a
//     zeroed array assigned once, in a static constructor.
//
// The uses are found by following the evaluation stack through each method's
// control flow, so an index with a conditional or a call in it is no
// problem. The result is a plan per method, by IL offset, which Decode
// (ILMethodCodePass) applies: every later pass, inlining included, only ever
// sees the rewritten operations.
//
// C64_FIXED_ARRAYS=0 (or --no-fixed-arrays) turns it off; so do debug builds.
class ILFixedStaticArrayPass : ICompilerPass
{
    // What Decode does to one method (by IL offset).
    public class Plan
    {
        // ldsfld of a fixed array: pushes nothing.
        public Dictionary<int, string> Loads { get; } = new();
        // The element access that would have used the handle -> the array's label.
        public Dictionary<int, string> Accesses { get; } = new();
        // The dup of a compound assignment's (array, index) pair.
        public HashSet<int> Dups { get; } = new();
        // The ldsfld of `X.Length` (the next line is the ldlen) -> the length.
        public Dictionary<int, int> Lengths { get; } = new();
        // First line of `X = new T[...]` -> its stsfld and what replaces it all.
        public Dictionary<int, (int End, string Code)> Creations { get; } = new();
    }

    private class Creation
    {
        public MethodBase Method;
        public int Start, End;          // IL offsets: the length push, the stsfld
        public int Length;
        public string[] Bytes;          // null: all zero
        public bool RunsOnce;
    }

    private class Candidate
    {
        public FieldInfo Field;
        public string Label;
        public int ElementBytes;
        public string Rejected;
        public bool Written;
        public List<Creation> Creations = new();
        public List<(MethodBase method, int offset)> Loads = new();
        public List<(MethodBase method, int offset)> Accesses = new();
        public List<(MethodBase method, int offset)> Dups = new();
        public List<(MethodBase method, int offset)> Lengths = new();
    }

    // A value on the evaluation stack: the array itself, one of its elements'
    // addresses (ldelema), or (null) anything else.
    private readonly record struct Val(Candidate Array, bool IsAddress);

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null))
        .GroupBy(o => o.Value)
        .ToDictionary(g => g.Key, g => g.First());

    private readonly Dictionary<FieldInfo, Candidate> _candidates = new();
    private CompilerContext _context;
    private Module _module;

    public static bool Disabled(CompilerContext context) =>
        context.EmitDebugInfo || !context.Optimize || !context.FixedStaticArrays
        || Environment.GetEnvironmentVariable("C64_FIXED_ARRAYS") == "0";

    public void Execute(CompilerContext context)
    {
        if (Disabled(context))
            return;
        _context = context;
        _module = context.Assembly.ManifestModule;

        // Decoding registers string literals in the context it is given: a
        // throwaway one, without plans.
        var decodeContext = new CompilerContext
        {
            Assembly = context.Assembly,
            GlobalOutputFile = new System.IO.StreamWriter(System.IO.Stream.Null),
            OutputDirectory = context.OutputDirectory,
            IsUnitTest = context.IsUnitTest,
            Methods = new List<CompilerMethodContext>(),
        };
        var literals = new List<string>();
        foreach (var method in ILStringLifetimePass.ProgramMethods(context).Select(ILStaticFramePass.Normalize).Distinct())
        {
            if (!context.IsLive(method))
                continue;
            List<ILOperation> lines;
            try
            {
                var scratch = new CompilerMethodContext
                {
                    CompilerContext = decodeContext,
                    Method = method,
                    Lines = new List<ILOperation>(),
                };
                ILMethodCodePass.Decode(scratch);
                lines = scratch.Lines;
            }
            catch
            {
                // ILCodePass reports it, or it is never compiled (a trivial
                // constructor); what it does with the arrays is unknown.
                return;
            }
            if (!Analyze(method, lines))
                RejectAll(lines, $"used in {method.GetLabel()}, which could not be followed");
            literals.AddRange(lines.Where(l => l.OpCode == ILOpCode.Ldstr).Select(l => _module.ResolveString((int)l.OriginalParameter)));
        }

        // Hand-written assembly (or C64Address.FromLabel) that names the field
        // expects the handle there.
        literals.Add(ILReachabilityPass.RawAssemblyText(context));
        foreach (var c in _candidates.Values.Where(c => c.Rejected == null))
            if (literals.Any(l => l.Contains(c.Label)))
                c.Rejected = "named in assembly text";

        Place();
    }

    private void Place()
    {
        var output = _context.GlobalOutputFile;
        int size = 0, inPlace = 0;
        var fixedArrays = new List<Candidate>();
        foreach (var c in _candidates.Values.OrderBy(c => c.Label, StringComparer.Ordinal))
        {
            if (c.Rejected == null && c.Creations.Count == 0)
                c.Rejected = "never assigned";
            if (c.Rejected == null && c.Creations.Any(x => x.Length != c.Creations[0].Length))
                c.Rejected = "assigned arrays of different lengths";
            if (c.Rejected != null)
                continue;
            fixedArrays.Add(c);
        }

        output.WriteLine($"; Static arrays (Compiler/ILFixedStaticArrayPass.cs): {fixedArrays.Count} at a fixed address, {_candidates.Count - fixedArrays.Count} on the heap");
        foreach (var c in fixedArrays)
        {
            _context.FixedArrayFields.Add(c.Field);
            int total = c.Creations[0].Length * c.ElementBytes;
            var only = c.Creations.Count == 1 ? c.Creations[0] : null;
            if (only?.Bytes != null && !c.Written)
            {
                output.WriteLine($"{c.Label} = {_context.GetInitValueLabel(string.Join(',', only.Bytes))}");
                PlanFor(only.Method).Creations[only.Start] = (only.End, "; fixed array: its values are used in place");
                inPlace++;
            }
            else
            {
                output.WriteLine($"{c.Label} = StaticArrays + {size}");
                size += total;
                foreach (var x in c.Creations)
                    PlanFor(x.Method).Creations[x.Start] = (x.End,
                        x.Bytes != null ? $"#fixed_array_copy {c.Label}, {_context.GetInitValueLabel(string.Join(',', x.Bytes))}, {total}"
                        : x.RunsOnce && only != null ? "; fixed array: cleared at startup"
                        : $"#fixed_array_clear {c.Label}, {total}");
            }
            foreach (var (m, at) in c.Loads)
                PlanFor(m).Loads[at] = c.Label;
            foreach (var (m, at) in c.Accesses)
                PlanFor(m).Accesses[at] = c.Label;
            foreach (var (m, at) in c.Dups)
                PlanFor(m).Dups.Add(at);
            foreach (var (m, at) in c.Lengths)
                PlanFor(m).Lengths[at] = c.Creations[0].Length;
        }
        if (size > 0)
            output.WriteLine($"StaticArraysSize = {size}");
        var kept = _candidates.Values.Where(c => c.Rejected != null).OrderBy(c => c.Label, StringComparer.Ordinal).ToList();
        foreach (var c in kept)
            output.WriteLine($";   on the heap: {c.Label}: {c.Rejected}");
        if (_candidates.Count > 0)
            Console.WriteLine($"Static arrays: {fixedArrays.Count} of {_candidates.Count} at a fixed address ({inPlace} constant tables in place, {size} bytes of RAM)"
                + (kept.Count > 0 ? "; on the heap: " + string.Join(", ", kept.Select(c => $"{c.Label} ({c.Rejected})")) : ""));
    }

    private Plan PlanFor(MethodBase method)
    {
        if (!_context.FixedArrayPlans.TryGetValue(method, out var plan))
            _context.FixedArrayPlans[method] = plan = new Plan();
        return plan;
    }

    // The candidate behind a ldsfld/stsfld/ldsflda, or null for a field this
    // pass has nothing to do with.
    private Candidate CandidateOf(ILOperation line)
    {
        if (line.OpCode is not (ILOpCode.Ldsfld or ILOpCode.Stsfld or ILOpCode.Ldsflda))
            return null;
        FieldInfo field;
        try { field = _module.ResolveField((int)line.OriginalParameter); }
        catch { return null; }
        if (field.DeclaringType?.Assembly != _context.Assembly || !field.FieldType.IsSZArray || field.DeclaringType.IsGenericType)
            return null;
        if (_candidates.TryGetValue(field, out var known))
            return known;
        var element = field.FieldType.GetElementType();
        if (element != typeof(string) && (!element.IsValueType || element == typeof(float) || element.GetStorageBytes() is not (1 or 2)))
            return null;
        return _candidates[field] = new Candidate
        {
            Field = field,
            Label = $"{field.DeclaringType.FullName.ToValidName()}_field_{field.Name.ToValidName()}",
            ElementBytes = element == typeof(string) ? 2 : element.GetStorageBytes(),
        };
    }

    private static void Reject(Candidate c, string why)
    {
        if (c != null)
            c.Rejected ??= why;
    }

    private void RejectAll(List<ILOperation> lines, string why)
    {
        foreach (var line in lines)
            Reject(CandidateOf(line), why);
    }

    // Records every use of a candidate in the method; false when its IL
    // cannot be followed.
    private bool Analyze(MethodBase method, List<ILOperation> lines)
    {
        if (!lines.Any(l => CandidateOf(l) != null))
            return true;
        // Operations a Decode rewrite put in (SpreadSupport) are not IL.
        for (int i = 0; i < lines.Count; i++)
            if ((lines[i].OpCode == ILOpCode.Nop && lines[i].Operation.Command != "; nop") || (i > 0 && lines[i].Position <= lines[i - 1].Position))
                return false;
        var body = method.GetMethodBody();
        if (body.ExceptionHandlingClauses.Count > 0)
            return false;

        var where = method.GetLabel();
        var byOffset = new Dictionary<int, int>();
        for (int i = 0; i < lines.Count; i++)
            byOffset[lines[i].Position] = i;
        var targets = new HashSet<int>();
        bool loops = false;

        var entry = new Val[lines.Count][];
        var work = new Stack<int>();
        bool consistent = true;
        void Flow(int index, List<Val> stack)
        {
            if (index >= lines.Count)
                return;
            if (entry[index] == null)
            {
                entry[index] = stack.ToArray();
                work.Push(index);
                return;
            }
            // Compilers leave the same things on the stack on every way to an
            // instruction; anything else is not followed further.
            var e = entry[index];
            if (e.Length != stack.Count)
                consistent = false;
            else
                for (int k = 0; k < e.Length; k++)
                    if (e[k] != stack[k])
                    {
                        Reject(e[k].Array, $"chosen between with others in {where}");
                        Reject(stack[k].Array, $"chosen between with others in {where}");
                    }
        }

        Flow(0, new List<Val>());
        while (work.Count > 0 && consistent)
        {
            int i = work.Pop();
            var line = lines[i];
            var stack = new List<Val>(entry[i]);
            if (!OpCodesByValue.TryGetValue((short)line.OpCode, out var op))
                return false;

            Val Pop()
            {
                if (stack.Count == 0)
                {
                    consistent = false;
                    return default;
                }
                var v = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                return v;
            }
            void PopOther() => Reject(Pop().Array, $"used other than by element or Length in {where}");
            void Access(Val v, bool address, bool write)
            {
                if (v.Array == null)
                    return;
                if (v.IsAddress != address)
                    Reject(v.Array, $"used other than by element or Length in {where}");
                v.Array.Accesses.Add((method, line.Position));
                v.Array.Written |= write;
            }

            var candidate = CandidateOf(line);
            switch (line.OpCode)
            {
                case ILOpCode.Ldsfld when candidate != null:
                    if (i + 1 < lines.Count && lines[i + 1].OpCode == ILOpCode.Ldlen)
                    {
                        candidate.Lengths.Add((method, line.Position));
                        stack.Add(default);
                        // (the ldlen itself then pops and pushes a plain value)
                    }
                    else
                    {
                        candidate.Loads.Add((method, line.Position));
                        stack.Add(new Val(candidate, false));
                    }
                    break;
                case ILOpCode.Ldsflda when candidate != null:
                    Reject(candidate, $"its address is taken in {where}");
                    stack.Add(default);
                    break;
                case ILOpCode.Stsfld when candidate != null:
                    PopOther();
                    // The creation is matched below, once all targets are known.
                    break;
                case ILOpCode.Dup:
                    {
                        var v = Pop();
                        if (v.Array != null)
                        {
                            if (v.IsAddress)
                                v.Array.Dups.Add((method, line.Position));
                            else
                                Reject(v.Array, $"copied in {where}");
                        }
                        stack.Add(v);
                        stack.Add(v);
                        break;
                    }
                case ILOpCode.Ldelem_i1: case ILOpCode.Ldelem_u1: case ILOpCode.Ldelem_i2: case ILOpCode.Ldelem_u2:
                case ILOpCode.Ldelem_i4: case ILOpCode.Ldelem_u4: case ILOpCode.Ldelem_i8: case ILOpCode.Ldelem_ref:
                case ILOpCode.Ldelem:
                    PopOther();
                    Access(Pop(), false, false);
                    stack.Add(default);
                    break;
                case ILOpCode.Stelem_i1: case ILOpCode.Stelem_i2: case ILOpCode.Stelem_i4: case ILOpCode.Stelem_i8:
                case ILOpCode.Stelem_ref: case ILOpCode.Stelem:
                    PopOther();
                    PopOther();
                    Access(Pop(), false, true);
                    break;
                case ILOpCode.Ldelema:
                    PopOther();
                    {
                        var v = Pop();
                        if (v.Array != null && v.IsAddress)
                            Reject(v.Array, $"used other than by element or Length in {where}");
                        stack.Add(new Val(v.Array, v.Array != null));
                    }
                    break;
                case ILOpCode.Ldind_i1: case ILOpCode.Ldind_u1: case ILOpCode.Ldind_i2: case ILOpCode.Ldind_u2:
                case ILOpCode.Ldind_i4: case ILOpCode.Ldind_u4: case ILOpCode.Ldind_i8: case ILOpCode.Ldind_ref:
                    Access(Pop(), true, false);
                    stack.Add(default);
                    break;
                case ILOpCode.Stind_i1: case ILOpCode.Stind_i2: case ILOpCode.Stind_i4: case ILOpCode.Stind_i8:
                case ILOpCode.Stind_ref:
                    PopOther();
                    Access(Pop(), true, true);
                    break;
                case ILOpCode.Call:
                case ILOpCode.Callvirt:
                case ILOpCode.Newobj:
                    {
                        MethodBase callee;
                        try { callee = _module.ResolveMethod((int)line.OriginalParameter); }
                        catch { return false; }
                        int count = callee.GetParameters().Length + (!callee.IsStatic && line.OpCode != ILOpCode.Newobj ? 1 : 0);
                        for (int k = 0; k < count; k++)
                            PopOther();
                        if (line.OpCode == ILOpCode.Newobj || (callee is MethodInfo info && info.ReturnType != typeof(void)))
                            stack.Add(default);
                        break;
                    }
                case ILOpCode.Ret:
                    while (stack.Count > 0)
                        PopOther();
                    break;
                default:
                    if (op.StackBehaviourPop == StackBehaviour.Varpop || op.StackBehaviourPush == StackBehaviour.Varpush)
                        return false;
                    if (op.StackBehaviourPop != StackBehaviour.Pop0)
                        for (int k = op.StackBehaviourPop.ToString().Split('_').Length; k > 0; k--)
                            PopOther();
                    if (op.StackBehaviourPush != StackBehaviour.Push0)
                        stack.Add(default);
                    break;
            }

            void Jump(int delta)
            {
                int offset = line.Position + line.Size + delta;
                if (!byOffset.TryGetValue(offset, out var t))
                {
                    consistent = false;
                    return;
                }
                targets.Add(t);
                loops |= t <= i;
                Flow(t, stack);
            }
            switch (op.FlowControl)
            {
                case FlowControl.Return:
                case FlowControl.Throw:
                    break;
                case FlowControl.Branch:
                case FlowControl.Cond_Branch:
                    if (line.OpCode == ILOpCode.Switch)
                    {
                        if (line.RawParameter is not List<int> deltas)
                            return false;
                        deltas.ForEach(Jump);
                    }
                    else
                    {
                        int token = (int)line.OriginalParameter;
                        Jump(op.OperandType == OperandType.ShortInlineBrTarget ? (sbyte)(byte)token : token);
                    }
                    if (op.FlowControl == FlowControl.Cond_Branch)
                        Flow(i + 1, stack);
                    break;
                default:
                    Flow(i + 1, stack);
                    break;
            }
        }
        if (!consistent)
            return false;

        for (int i = 0; i < lines.Count; i++)
        {
            var c = CandidateOf(lines[i]);
            if (c == null)
                continue;
            if (entry[i] == null)
                Reject(c, $"used in unreachable code in {where}");
            else if (lines[i].OpCode == ILOpCode.Ldsfld && i + 1 < lines.Count && lines[i + 1].OpCode == ILOpCode.Ldlen && targets.Contains(i + 1))
                Reject(c, $"chosen between with others in {where}");
            else if (lines[i].OpCode == ILOpCode.Stsfld)
            {
                var creation = MatchCreation(lines, i, c, targets);
                if (creation == null)
                    Reject(c, $"assigned something other than a new array of constant length (and constant values) in {where}");
                else
                {
                    creation.Method = method;
                    creation.RunsOnce = method.IsStatic && method.Name == ".cctor" && !loops;
                    c.Creations.Add(creation);
                }
            }
        }
        return true;
    }

    // ldc N; newarr; [dup; ldtoken; call InitializeArray]; (dup; ldc i; constant; stelem)*; stsfld
    private Creation MatchCreation(List<ILOperation> lines, int store, Candidate c, HashSet<int> targets)
    {
        int n = store - 1;
        while (n > 0 && lines[n].OpCode != ILOpCode.Newarr)
            n--;
        if (n < 1 || !TryConstant(lines[n - 1], out var length) || length <= 0 || length * c.ElementBytes > 255)
            return null;
        for (int k = n; k <= store; k++)
            if (targets.Contains(k))
                return null;

        string[] bytes = null;
        int p = n + 1;
        if (p + 2 < store && lines[p].OpCode == ILOpCode.Dup && lines[p + 1].OpCode == ILOpCode.Ldtoken && lines[p + 2].OpCode == ILOpCode.Call)
        {
            var call = _module.ResolveMethod((int)lines[p + 2].OriginalParameter);
            if (call.DeclaringType != typeof(System.Runtime.CompilerServices.RuntimeHelpers) || call.Name != "InitializeArray")
                return null;
            bytes = ILStaticArrayInitializerPass.BlobBytes(c.Field.FieldType.GetElementType(), (int)length, _module.ResolveField((int)lines[p + 1].OriginalParameter));
            p += 3;
        }
        while (p < store)
        {
            if (p + 3 >= store || lines[p].OpCode != ILOpCode.Dup || !TryConstant(lines[p + 1], out var index) || index < 0 || index >= length)
                return null;
            var value = lines[p + 2];
            bytes ??= Enumerable.Repeat("0", (int)length * c.ElementBytes).ToArray();
            int at = (int)index * c.ElementBytes;
            int s = p + 3;
            if (value.OpCode == ILOpCode.Ldstr)
            {
                // What decoding it would have done: its text is needed.
                var label = new OpLdstr().ConvertParameter(new CompilerMethodContext { CompilerContext = _context },
                    new ILOperation { RawParameter = value.OriginalParameter });
                bytes[at] = $"<{label}";
                bytes[at + 1] = $">{label}";
            }
            else if (TryConstant(value, out var v))
            {
                if (lines[s].OpCode is ILOpCode.Conv_i8 or ILOpCode.Conv_u8)
                    s++;
                else if (c.ElementBytes == 2 && value.OpCode != ILOpCode.Ldc_i8)
                    return null;
                if (c.ElementBytes == 1 && (v < -128 || v > 255))
                    return null;
                for (int b = 0; b < c.ElementBytes; b++)
                    bytes[at + b] = ((v >> (8 * b)) & 0xFF).ToString(CultureInfo.InvariantCulture);
            }
            else
                return null;
            if (s >= store || lines[s].Operation is not OpStElem)
                return null;
            p = s + 1;
        }
        if (bytes != null && bytes.All(b => b == "0"))
            bytes = null;
        return new Creation { Start = lines[n - 1].Position, End = lines[store].Position, Length = (int)length, Bytes = bytes };
    }

    private static bool TryConstant(ILOperation line, out long value)
    {
        value = 0;
        return line.Operation is OpLdConst && line.RawParameter != null
            && long.TryParse(line.RawParameter.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    // Decode's half: `lines` as decoded, before any parameter is converted.
    public static void Rewrite(CompilerMethodContext context, List<ILOperation> lines)
    {
        if (context.CompilerContext.FixedArrayPlans.Count == 0
            || !context.CompilerContext.FixedArrayPlans.TryGetValue(ILStaticFramePass.Normalize(context.Method), out var plan))
            return;

        var result = new List<ILOperation>(lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            result.Add(line);
            if (plan.Creations.TryGetValue(line.Position, out var creation))
            {
                // One line in place of the whole creation.
                int end = i;
                while (lines[end].Position != creation.End)
                    end++;
                line.Size = lines[end].Position + lines[end].Size - line.Position;
                line.OpCode = ILOpCode.Nop;
                line.OriginalParameter = null;
                line.RawParameter = null;
                line.Operation = new OpBase(0, creation.Code);
                i = end;
            }
            else if (plan.Lengths.TryGetValue(line.Position, out var length))
            {
                line.Size += lines[i + 1].Size;
                line.OpCode = ILOpCode.Ldc_i4;
                line.OriginalParameter = length;
                line.RawParameter = length;
                line.Operation = new OpLdc_i4();
                i++;
            }
            else if (plan.Loads.TryGetValue(line.Position, out var label))
                line.Operation = new OpFixedArray(label);
            else if (plan.Accesses.TryGetValue(line.Position, out label))
                line.Operation = line.Operation is OpStElem ? new OpFixedStElem(label) : new OpFixedLdElem(label);
            else if (plan.Dups.Contains(line.Position))
                line.Operation = new OpFixedDupPair();
        }
        lines.Clear();
        lines.AddRange(result);
    }
}
