using System;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Linq;
using Compiler;
using System.Collections.Generic;
using System.Reflection.Metadata;

namespace Compiler.Ops;

internal class OpBase
{
    public OpBase(int parameterSize)
    {
        ParameterSize = parameterSize;
    }

    public OpBase(int parameterSize, string command) : this(parameterSize)
    {
        Command = command;
    }

    public virtual string Command { get; }
    public int ParameterSize { get; }

    public virtual string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var command = Command + SizeSuffix(context, operation);
        if (operation.RawParameter == null)
            return command;
        return $"{command} {operation.RawParameter}";
    }

    // Pulled out of Emit so a subclass (see OpArithmetic1/OpArithmetic2/
    // OpCompare) can insert a float branch ahead of the existing binary
    // 8-vs-16 one, without touching every other OpBase subclass's behavior.
    protected virtual string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (!Is16BitSupported)
            return "";
        return Is16Bit(context, operation) ? "16" : "8";
    }

    public virtual object ConvertParameter(CompilerMethodContext context, ILOperation operation) => null;

    public virtual void SetNextInstructions(CompilerMethodContext context, ILOperation operation, ILOperation nextOperation)
    {
        operation.NextInstructions.Add(nextOperation);
    }

    public virtual void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {

    }

    public virtual bool Is16BitSupported => false;

    public virtual bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return operation.StackContent.Last().GetStorageBytes() == 2;
    }
}

class OpLdstr : OpBase
{
    public OpLdstr() : base(4, "#stack_push_pointer")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        if (!context.CompilerContext.StringValues.ContainsKey((int)operation.RawParameter))
            context.CompilerContext.StringValues.Add((int)operation.RawParameter, context.CompilerContext.Assembly.ManifestModule.ResolveString((int)operation.RawParameter));
        return $"string_{operation.RawParameter}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(typeof(string));
    }
}

class OpLdftn : OpBase
{
    public OpLdftn() : base(4, "#stack_push_pointer")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.RawParameter).GetLabel();
    }
    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(typeof(object));
    }
}

class OpCall : OpBase
{
    public OpCall() : base(4, "jsr")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.RawParameter).GetLabel();
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        var parameterNum = method.GetParameters().Length + (method.IsStatic ? 0 : 1);
        operation.StackContent.RemoveLast(parameterNum);

        if (method is MethodInfo)
        {
            if (((MethodInfo)method).ReturnType != typeof(void))
                operation.StackContent.Add(((MethodInfo)method).ReturnType);
        }
    }

    // Call/Callvirt are opcode-supported unconditionally (CommandMap.cs), so
    // a call this compiler actually has no way to link -- a BCL method with
    // no special handling, an unsupported overload of one that IS specially
    // handled (String.Concat/PadLeft with the wrong argument types,
    // .ToString() on an unsupported type via the plain `call` shape rather
    // than constrained.+callvirt, ...), LINQ, Console.WriteLine, etc. --
    // previously wasn't caught here at all: ConvertParameter above just
    // resolves whatever label GetLabel() computes and hands it to 64tass,
    // which fails only much later with a confusing "not defined symbol"
    // assembler error, far from the actual cause. This runs at final-emit
    // time (after every pattern-match/rewrite pass -- ILNumericToStringPass,
    // ILStringOpsPass, ILAddressFromLabelPass, ILStaticArrayInitializerPass's
    // InitializeArray consumption -- has already had its chance to mark a
    // matched Call/Callvirt line Optimized), so it only ever sees calls that
    // NONE of those passes claimed.
    //
    // Deliberately a narrow allowlist, not a denylist naming every known-bad
    // BCL surface: (1) anything actually defined in the compiled assembly
    // (this game's own code, or a Test/*.cs method) always gets its own
    // generated label via the exact same ILCodePass loop that's running
    // this check, so it's always resolvable; (2) C64Lib.* methods are
    // trusted the same way ILLibraryUsagePass's dead-code-elimination scan
    // already trusts them (hand-written asm/*.asm routines, gated by name);
    // (3) System.Func<T>.Invoke() is the one BCL method with real,
    // hand-written, always-included support (asm/system.asm's
    // Func_1_Invoke, the trampoline OpNewObj's delegate-construction special
    // case relies on) -- matches OpCallVirt's own existing
    // "ReflectedType.Name.StartsWith(Func)" check for the same case, kept
    // consistent with it rather than reinventing a separate rule. Anything
    // else throws here, cleanly, instead of downstream in 64tass.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        // A constructor's call to a base/this(...) constructor that is not
        // compiled (System.Object's, or a trivial one -- ConstructorSupport):
        // nothing to run, just drop `this` and the arguments. The common
        // `ldarg.0; call base()` pair is removed outright by
        // ILTrivialConstructorCallPass.
        var target = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        if (target != null && ConstructorSupport.IsInstanceConstructor(target)
            && !ConstructorSupport.IsCompiled(target, context.CompilerContext.Assembly))
        {
            if (operation.Optimized)
                return "; base constructor";
            return string.Join("\n    ", Enumerable.Repeat("pla", ConstructorSupport.ArgumentBytes(target) + 1));
        }
        // A library routine with no code (NoCodeLibraryRoutines): no call.
        if (!operation.Optimized && target != null && NoCodeLibraryRoutines.Contains(target.GetLabel()))
            return $"; {target.GetLabel()}: no code";
        if (!operation.Optimized && target != null && LibraryVariables.TryGetValue(target.GetLabel(), out var variable))
            return $"#stack_push_var16 {variable.Label}";
        if (!operation.Optimized)
            EnsureCallIsResolvable(context, operation);
        var text = base.Emit(context, operation);
        if (operation.Optimized)
            return text;
        var callee = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        var frame = context.CompilerContext.GetStaticFrame(callee);
        if (frame == null)
            return ArgInARoutines.Contains(callee.GetLabel()) ? "#stack_pull_int_a\n    " + text : text;
        return frame.CalleePulls ? CalleePullsCall(frame, text) : StaticFrameCall(frame, text);
    }

    // Call into a callee-pulls static-frame method: it takes its arguments
    // off the stack itself, all but the last byte pushed, which arrives in
    // A (the callee stores it first, ILMethodEmitPass). The pull is usually
    // dropped by TopOfStackInA: the value is still in A from its producer.
    internal static string CalleePullsCall(StaticFrameInfo frame, string jsr) =>
        frame.ParameterBytes > 0 ? "#stack_pull_int_a\n    " + jsr : jsr;

    // C64Lib routines that only return: C64.Sprites (a zero-size handle) and
    // SpriteCollection[i] (a sprite is its number, already on the stack). A
    // call to one is dropped, and ILLibraryUsagePass does not link it.
    // (C64.Sound is not one: it pushes a one-byte handle.)
    // C64Lib routines that take their last argument byte (the top of the
    // stack) in A, like a callee-pulls static frame (CalleePullsCall): each
    // stores it, with tay/tax/sta, before it saves its return address and
    // pulls the rest, so the caller's pha/pla pair goes (TopOfStackInA).
    // A routine is listed only after its entry was changed that way, and
    // only C# calls reach it: nothing in asm/ calls these.
    internal static readonly HashSet<string> ArgInARoutines = new()
    {
        "Sprite_set_DataBlock", "Sprite_set_X", "Sprite_set_Y", "Sprite_set_Visible", "Sprite_set_Color",
        "SpriteCollection_set_VisibleMask",
        "Screen_SetChar", "Screen_Write", "Screen_ClearCells", "Screen_PaintCells", "Screen_SetPixelByte", "Perspective_Project",
        "FixedPoint_Scale256", "FixedPoint_Scale128",
        "C64_CopyMemory", "C64_FillMemory", "C64_GetMemory", "C64_Delay", "C64_IsKeyPressed",
        "Sound_PlayEffectReg2",
    };

    internal static readonly HashSet<string> NoCodeLibraryRoutines = new()
    {
        "C64_get_Sprites",
        "SpriteCollection_get_Item",
    };

    // Static library properties that are a 16-bit variable of the runtime:
    // read like a static field, not called. Routine is the one that sets it,
    // and has it linked.
    internal static readonly Dictionary<string, (string Label, string Routine)> LibraryVariables = new()
    {
        ["Perspective_get_X"] = ("persp_x", "Perspective_Project"),
        ["Perspective_get_Y"] = ("persp_y", "Perspective_Project"),
    };

    // Call into a static-frame method (ILStaticFramePass): the arguments
    // are on the evaluation stack already; pull them into the callee's
    // fixed parameter slots, in the order its prologue would have pulled
    // them (the j-th byte pulled lands at dynamic rel_pos P-j), then jsr,
    // then push the returned value (sf_ret leaves it in A/X).
    internal static string StaticFrameCall(StaticFrameInfo frame, string jsr)
    {
        var text = StaticFramePulls(frame) + jsr;
        if (frame.ReturnBytes > 0)
            text += $"\n    #sf_result {frame.ReturnBytes}";
        return text;
    }

    internal static string StaticFramePulls(StaticFrameInfo frame)
    {
        var sb = new System.Text.StringBuilder();
        int p = frame.ParameterBytes;
        for (int j = 0; j < p; j++)
        {
            sb.Append($"pla\n    sta sf({frame.RelShift + p - j})\n    ");
            // A reference parameter is a root while the callee runs, as
            // init_locals_pull_parameters makes it (released by sf_exit).
            if (frame.ParameterRefBytes[j])
                sb.Append("tax\n    inc objTableRootCount,x\n    ");
        }
        return sb.ToString();
    }


    private static void EnsureCallIsResolvable(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        if (method == null)
            return;

        if (IsResolvable(method, context.CompilerContext.Assembly))
            return;

        // The message names the call and says what to use instead (see
        // UnsupportedCalls in Diagnostics.cs); the source line is added by
        // ILCodePass when it catches this.
        throw UnsupportedCalls.For(method);
    }

    // The allowlist itself, split out from EnsureCallIsResolvable so it can
    // be unit tested without building a whole CompilerMethodContext.
    internal static bool IsResolvable(MethodBase method, Assembly compiledAssembly)
    {
        var declaringType = method.DeclaringType;
        if (declaringType == null)
            return true;

        if (declaringType.Assembly == compiledAssembly)
            return true;
        if (declaringType.FullName != null && declaringType.FullName.StartsWith("C64Lib."))
            return true;
        // Func<TResult> only: asm/system.asm has Func_1_x_ctor/Func_1_Invoke and
        // nothing for Func<T, TResult> and up (calling one used to fail in
        // 64tass with an undefined label).
        if (declaringType.Name.StartsWith("Func"))
            return !declaringType.IsGenericType || declaringType.GetGenericArguments().Length == 1;
        // C64TestFramework.Assert's AreEqual/AreEqualString/Fail/IsTrue/
        // IsFalse are hand-written directly into the test-harness entry
        // templates (Compiler/Templates/UnitTestEntry.asm), not into a
        // per-namespace asm/*.asm file the way C64Lib.* is -- same
        // GetLabel()-based name matching ("Assert_AreEqual" etc.), just a
        // different physical location for the hand-written asm, so it needs
        // its own allowlist entry rather than falling under the C64Lib.*
        // check above.
        if (declaringType.FullName == "C64TestFramework.Assert")
            return true;
        // System.GC.Collect() is a real BCL method this compiler links
        // directly against a hand-written asm/GC.asm routine (label
        // "GC_Collect", matching GetLabel()'s own Type_Method naming) --
        // same "exploit the naming convention to link a specific BCL
        // method to hand-written asm with zero compiler-side special-
        // casing" technique the Func<T> and Assert cases above use, just a
        // third, independent instance of it (discovered via Test/GCTest.cs
        // failing this check). This narrow, name-based allowlist keeps
        // growing exactly this way, one confirmed real case at a time,
        // rather than trying to detect the pattern generically (e.g. by
        // scanning every asm/**/*.asm file's labels at compile time) --
        // deliberately, since this is a DX/diagnostics improvement, not a
        // core capability, and false positives here would be strictly
        // worse than the confusing-but-rare assembler error this replaces.
        if (declaringType.FullName == "System.GC")
            return true;
        // System.MathF.Sin/Cos/Sqrt -- same technique as System.GC.Collect()
        // above, just for the three MathF methods asm/helper/float.asm
        // actually implements (MathF_Sin/Cos/Sqrt). Explicit per-method
        // (MathFSupport.SupportedMethods), not a MathF.*-wide allowlist the
        // way C64Lib.'s namespace prefix is above: MathF has a much larger
        // surface than this compiler backs (Tan/Atan/Log/Pow/...), and a
        // namespace-wide pass-through would let an unsupported member reach
        // 64tass as the exact confusing "not defined symbol" error this
        // whole check exists to avoid. Shared with ILLibraryUsagePass's own
        // identical check (see MathFSupport's own comment on why one list).
        if (declaringType.FullName == "System.MathF" && MathFSupport.SupportedMethods.Contains(method.Name))
            return true;
        // System.Console.Write/WriteLine(string) -- asm/system.asm's
        // Console_Write/Console_WriteLine (KERNAL CHROUT), linked by the same
        // Type_Method naming convention as System.GC above. Only the single
        // string overload has an implementation there (it pulls one string
        // pointer off the stack); other overloads (int, char, format
        // strings...) would pass the wrong data, so they stay rejected.
        // This used to work before this allowlist existed; it was left out
        // when the check was added, which broke existing Console.WriteLine
        // callers with a spurious "unsupported" error.
        if (declaringType.FullName == "System.Console" && (method.Name == "Write" || method.Name == "WriteLine"))
        {
            var parameters = method.GetParameters();
            if (parameters.Length == 1 && parameters[0].ParameterType == typeof(string))
                return true;
        }

        return false;
    }
}

class OpCallVirt : OpCall
{
    public OpCallVirt()
    {
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var methodInfo = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter);

        // The vtable slot below is looked up by the method's position among
        // the DECLARING type's virtual methods. For an interface that is the
        // position in the interface, which has nothing to do with where the
        // implementing class keeps the method, so the call silently ran
        // whichever method happened to sit in that slot. Refuse instead.
        if (methodInfo.DeclaringType != null && methodInfo.DeclaringType.IsInterface)
            throw new UnsupportedFeatureException(DiagnosticCodes.UnsupportedDeclaration,
                $"Calling the interface method '{methodInfo.DeclaringType.Name}.{methodInfo.Name}' is not supported.",
                "Interfaces are not supported yet. Use an abstract base class with virtual methods instead.");
        // A user-defined delegate's Invoke is not implemented either (only
        // Func<TResult> has one, see IsResolvable); it used to crash the compiler.
        if (methodInfo.Name == "Invoke" && methodInfo.DeclaringType != null
            && typeof(Delegate).IsAssignableFrom(methodInfo.DeclaringType)
            && !methodInfo.DeclaringType.Name.StartsWith("Func"))
            throw new UnsupportedFeatureException(DiagnosticCodes.UnsupportedCall,
                $"Invoking the delegate type '{methodInfo.DeclaringType.Name}' is not supported.",
                "Only Func<TResult> (no parameters) can be invoked. Other delegate types can only be assigned to C64.Interrupt.");

        // IsDevirtualizable (MethodBaseExtensions.cs) re-derives the same two
        // checks above (returning false, not true, for either) plus the real
        // devirtualization question -- ILCallSiteCountPass calls the exact
        // same method to decide whether this call site is also inlinable,
        // so this has to stay the single source of truth for both.
        if (methodInfo.IsDevirtualizable(context.CompilerContext.Assembly))
            return base.Emit(context, operation);

        var index = methodInfo.ReflectedType.GetVirtualMethodIndex(methodInfo);
        var stackPosition = methodInfo.GetParameters().Select(x => x.ParameterType.GetStorageBytes()).Sum() + 1;
        if (index == -1)
            throw new InvalidOperationException($"Virtual method not found: {methodInfo.Name}. Type: {methodInfo.ReflectedType.Name}");
        return $"#callVirt {index}, {stackPosition}";
    }
}

// The "constrained." prefix that precedes a callvirt when a value type's
// own ToString() (or any other inherited-from-Object virtual method) is
// called without boxing -- see CommandMap.cs's registration comment.
// ConvertParameter resolves and stores the concrete type being dispatched
// against (same "overwrite RawParameter with the resolved thing"
// convention OpCall/OpLdstr already use); ILNumericToStringPass reads it
// back off this line to pick a conversion routine for the Callvirt that
// immediately follows. A prefix has no stack effect of its own.
//
// Emit only runs at all if ILNumericToStringPass didn't consume this line
// (e.g. constrained. used for something other than a supported numeric
// ToString()) -- throws instead of silently emitting nothing, since
// letting the following Callvirt fall through to a normal (wrong) virtual
// dispatch would be a much more confusing failure than a clear error here.
class OpConstrained : OpBase
{
    public OpConstrained() : base(4)
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return context.CompilerContext.Assembly.ManifestModule.ResolveType((int)operation.RawParameter);
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        throw new NotSupportedException($"constrained. call on {((Type)operation.RawParameter).Name} is not supported -- only .ToString() on uint/int/ulong/long/float (and byte/sbyte) is.");
    }
}

class OpNewObj : OpBase
{
    public OpNewObj() : base(4, "#newObj")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.RawParameter);
        var t = method.ReflectedType;

        // Delegates OTHER than Func<T> (which already has its own working
        // heap-allocated ctor/Invoke pair, Func_1_x_ctor/Func_1_Invoke in
        // asm/system.asm -- see the Name.StartsWith("Func") check this
        // matches, e.g. OpCallVirt above) are special-cased entirely in
        // Emit below: no #newObj heap allocation at all. This return value
        // is unused for them, and skipping the computation below avoids
        // reflecting a real BCL delegate's CLR-internal fields (_target/
        // _methodPtr/_methodPtrAux/...), which was never meaningful input
        // for this compiler anyway.
        if (typeof(Delegate).IsAssignableFrom(t) && !t.Name.StartsWith("Func"))
            return null;

        // new List<T>(), new StringBuilder(), new Random()...: a class-library
        // type has no implementation here (its "vtable" label would not exist).
        if (!OpCall.IsResolvable(method, context.CompilerContext.Assembly))
            throw UnsupportedCalls.For(method);

        var size = t.GetInstanceSize();
        var referenceFields = t.ReferenceFieldCount();
        if (referenceFields < 0)
            throw new UnsupportedFeatureException(DiagnosticCodes.UnsupportedDeclaration,
                $"The class '{t.Name}' declares a reference field (an object or array) while its base class '{t.BaseType.Name}' has value fields, which is not supported: the garbage collector needs all reference fields at the start of the object.",
                $"Declare the reference fields in the base class '{t.BaseType.Name}', or give '{t.Name}' no base class.");

        var vtable = t.IsGenericType ? "0" : $"{t.FullName.ToValidName()}_VTable";

        // The constructor to call: only one that does real work
        // (ConstructorSupport); "0" for a trivial or constant-only one,
        // whose effect is the allocation itself (plus its initial bytes,
        // see Emit and ILObjectInitializerOptimizer).
        var ctor = "0";
        if (t.Assembly == typeof(Func<object>).Assembly)
            ctor = $"{t.Name}_x_ctor".ToValidName();
        else if (ConstructorSupport.Kind(method) == ConstructorKind.Call)
            ctor = method.GetLabel();
        return $"{size}, {referenceFields}, {vtable}, {ctor}";
    }

    // Static-method delegate construction (`ldnull; ldftn M; newobj
    // SomeDelegate::.ctor(object, native int)`) needs no heap object at all:
    // this compiler's only consumer (C64.Interrupt's single subscriber, see
    // C64Lib/C64.cs and asm/C64.asm's C64_add_Interrupt/OnInterrupt) just
    // wants the raw method pointer Ldftn already pushed. #newObj would have
    // sized the allocation from reflecting the delegate's real CLR-internal
    // fields -- meaningless here, and the "_x_ctor" label a plain #newObj
    // would reference is never defined for any delegate type other than the
    // hand-written Func_1_x_ctor (Func<T> itself is excluded below and
    // keeps going through the ordinary #newObj/Func_1_x_ctor/Func_1_Invoke
    // path already proven by Test/FuncTest.cs). Instance-bound delegates (a
    // non-null target) aren't supported -- #stack_construct_static_delegate
    // discards whatever's under the method pointer unconditionally.
    //
    // A program constructor (ConstructorSupport):
    //   Trivial       #newObj; arguments it ignores are dropped first.
    //   ConstantInit  #newObjInit with the constructor's constants as the
    //                 initial bytes (unless ILObjectInitializerOptimizer
    //                 already folded this line into its own #newObjInit).
    //   Call          #newObjCtor puts the handle under the arguments, then
    //                 the constructor is called like any instance method
    //                 (a static frame's pulls, or the plain jsr).
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        var t = method.ReflectedType;
        if (typeof(Delegate).IsAssignableFrom(t) && !t.Name.StartsWith("Func"))
            return "#stack_construct_static_delegate";
        if (t.Assembly == typeof(Func<object>).Assembly || operation.Optimized)
            return base.Emit(context, operation);

        var parts = operation.RawParameter.ToString().Split(',').Select(x => x.Trim()).ToArray();
        int argBytes = ConstructorSupport.ArgumentBytes(method);
        switch (ConstructorSupport.Kind(method))
        {
            case ConstructorKind.ConstantInit:
            {
                var mem = ConstructorSupport.InitialBytes(context.CompilerContext, method, int.Parse(parts[0]));
                var label = context.CompilerContext.GetInitValueLabel(string.Join(',', mem));
                return $"#newObjInit {parts[0]}, {parts[1]}, {parts[2]}, {label}, 0";
            }
            case ConstructorKind.Call:
            {
                if (argBytes > 0)
                    context.CompilerContext.UsedLibraryLabels.Add("NewObjInsertThis");
                var jsr = $"jsr {method.GetLabel()}";
                var frame = context.CompilerContext.GetStaticFrame(method);
                var call = frame == null ? jsr : frame.CalleePulls ? OpCall.CalleePullsCall(frame, jsr) : OpCall.StaticFrameCall(frame, jsr);
                return $"#newObjCtor {parts[0]}, {parts[1]}, {parts[2]}, {argBytes}\n    {call}";
            }
            default:
            {
                var text = base.Emit(context, operation);
                for (int i = 0; i < argBytes; i++)
                    text = "pla\n    " + text;
                return text;
            }
        }
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        var parameterNum = method.GetParameters().Length;
        operation.StackContent.RemoveLast(parameterNum);

        operation.StackContent.Add(typeof(object));
    }
}

class OpNewArr : OpBase
{
    public OpNewArr() : base(4)
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(1);
        var type = context.CompilerContext.Assembly.ManifestModule.ResolveType((int)operation.OriginalParameter);
        var dummy = Array.CreateInstance(type, 0);
        operation.StackContent.Add(dummy.GetType());
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var arrayType = operation.StackContent.Last().GetElementType();

        // A constant length is checked here, once; any other length at run
        // time, by the _checked macros -- only where the size can overflow
        // (2- and 5-byte elements). See ArrayLimits.
        // (One way in only: at a join the length may come from either side.)
        var lengthPush = !operation.Optimized && operation.Label == null && operation.PreviousInstructions.Count == 1
            ? operation.PreviousInstructions[0] : null;
        bool constantLength = lengthPush != null && !lengthPush.Optimized &&
            lengthPush.Operation is OpLdConst && lengthPush.RawParameter is int;
        if (constantLength)
            ArrayLimits.Check(arrayType, (int)lengthPush.RawParameter);
        string check = constantLength ? "" : "_checked";

        string command;
        if (arrayType == typeof(string))
            command = "#newArr16" + check;
        else if (!arrayType.IsValueType)
            command = "#newArrRef";
        else if (arrayType == typeof(float))
            command = "#newArrflt" + check;
        else if (arrayType.GetStorageBytes() == 2)
            command = "#newArr16" + check;
        else
            command = "#newArr";
        return $"{command}";
    }
}

class OpStfld : OpBase
{
    public OpStfld() : base(4, "#stfld")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)operation.RawParameter);
        var pos = context.CompilerContext.GetFieldPosition(field); return $"{pos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var last = operation.StackContent.Last();
        var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)operation.OriginalParameter);
        last.CheckCompatible(field.FieldType);
        operation.StackContent.RemoveLast(2);
    }
    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return operation.PreviousInstructions[0].StackContent.Last().GetStorageBytes() == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (operation.PreviousInstructions[0].StackContent.Last() == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }
}

class OpStElem : OpBase
{
    public OpStElem() : base(0)
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.RawParameter = operation.StackContent.Last(2).GetElementType();
        operation.StackContent.RemoveLast(3);
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var arrayType = (Type)operation.RawParameter;

        string command;
        if (arrayType == typeof(string))
            command = "#stelem16";
        else if (!arrayType.IsValueType)
            command = "#stelemRef";
        else if (arrayType == typeof(float))
            command = "#stelemflt";
        else if (arrayType.GetStorageBytes() == 2)
            command = "#stelem16";
        else
            command = "#stelem";
        return $"{command}";
    }

}

class OpLdElem : OpBase
{
    public OpLdElem() : base(0)
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var elemType = operation.StackContent.Last(1).GetElementType();
        operation.RawParameter = elemType;

        operation.StackContent.RemoveLast(2);
        operation.StackContent.Add(elemType);
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var arrayType = (Type)operation.RawParameter;

        string command;
        if (arrayType == typeof(string))
            command = "#ldelem16";
        else if (!arrayType.IsValueType)
            command = "#ldelemRef";
        else if (arrayType == typeof(float))
            command = "#ldelemflt";
        else if (arrayType.GetStorageBytes() == 2)
            command = "#ldelem16";
        else
            command = "#ldelem";
        return $"{command}";
    }

}

class OpLdLen : OpBase
{
    public OpLdLen() : base(0, "#ldlen")
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var elemType = operation.StackContent.Last().GetElementType();
        operation.RawParameter = elemType;

        operation.StackContent.RemoveLast(1);
        operation.StackContent.Add(typeof(int));
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var arrayType = (Type)operation.RawParameter;

        string command;
        if (arrayType == typeof(float))
            command = "#ldlenflt";
        else if (arrayType.GetStorageBytes() == 2)
            command = "#ldlen16";
        else
            command = "#ldlen";
        return $"{command}";
    }

}

class OpLdfld : OpBase
{
    public OpLdfld() : base(4, "#ldfld")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)operation.RawParameter);
        var pos = context.CompilerContext.GetFieldPosition(field);
        return $"{pos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(1);
        var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)operation.OriginalParameter);
        operation.StackContent.Add(field.FieldType);
    }

    public override bool Is16BitSupported => true;

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (operation.StackContent.Last() == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }
}

class OpIncfld : OpBase, IObjectRootOperation
{
    private readonly string thisVar;
    private readonly string pos;

    public string RelPos => thisVar;

    // Unlike Setfld/Pushfld, the "incfld" asm macro (asm/helper/optimized.asm)
    // has no 16-bit variant -- only a single byte-sized "incfld". Is16BitSupported
    // is deliberately false (not true, despite the underlying field access being
    // width-dependent in general): ILFieldIncrementOptimizer only ever builds one
    // of these for a confirmed-8-bit field (see its When check), so there's
    // no 16-bit case to size for here, and emitting "incfld8"/"incfld16" would
    // just be calling an undefined macro.
    public OpIncfld(string thisVar, string pos) : base(0, "#incfld")
    {
        this.thisVar = thisVar;
        this.pos = pos;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{pos}";
    }

    // #incfld reads the object from rel_pos 1; a static-frame method
    // (ILStaticFramePass) names its slot explicitly.
    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        LocalsAccess.IsStatic(thisVar) ? $"#incfld_at {thisVar}, {pos}" : base.Emit(context, operation);
}

// Locals/parameters addressed outside the ls_op macros (asm/helper/
// localsStack.asm): a rel_pos of 256 or more is a static-frame slot
// (ILStaticFramePass), the fixed byte sf(rel_pos).
static class LocalsAccess
{
    public static bool IsStatic(object relPos) =>
        relPos != null && int.TryParse(relPos.ToString(), out var r) && r >= 256;

    // `<op> <slot>` with Y = stackPointer loaded first for a dynamic slot.
    public static string Load(object relPos, string op = "lda") =>
        IsStatic(relPos) ? $"{op} sf({relPos})" : $"ldy stackPointer\n{op} localsStack-{relPos},y";
}

class OpSetfld : OpBase, IObjectRootOperation
{
    private readonly string pos;
    private readonly bool _is16Bit;
    private readonly string objRelPos;
    private readonly string valueRelPos;

    public string RelPos => objRelPos;

    public OpSetfld(string objRelPos, string valueRelPos, string pos, bool Is16Bit) : base(0, "#setfld")
    {
        this.objRelPos = objRelPos;
        this.valueRelPos = valueRelPos;
        this.pos = pos;
        _is16Bit = Is16Bit;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{objRelPos}, {valueRelPos}, {pos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(2);
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation) => _is16Bit;
}

// OpSetfld's own counterpart for ILSetFieldOptimizer's const-value rule
// (Compiler/ILSetFieldOptimizer.cs) -- "obj.field = <literal>;": the
// value has no localsStack slot to read (it was never pushed as a
// separate operand at all), so this takes the raw value itself instead
// of a second rel_pos, emitting setfld8_const/setfld16_const (asm/
// helper/optimized.asm) instead of setfld8/setfld16.
class OpSetfldConst : OpBase, IObjectRootOperation
{
    private readonly string pos;
    private readonly bool _is16Bit;
    private readonly string objRelPos;
    private readonly string value;

    public string RelPos => objRelPos;

    public OpSetfldConst(string objRelPos, string value, string pos, bool Is16Bit) : base(0, "#setfld")
    {
        this.objRelPos = objRelPos;
        this.value = value;
        this.pos = pos;
        _is16Bit = Is16Bit;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{objRelPos}, {value}, {pos}";
    }

    // Matches OpSetfld's own SetStackContent exactly (both the object and
    // the value were conceptually pushed before this fused op), though
    // same as that class, this is never actually invoked for a
    // peephole-rule-built operation -- ILMethodBuildEvaluationStackPass
    // (which calls SetStackContent) runs before any optimizer and never
    // revisits a newly-inserted line.
    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(2);
    }

    public override bool Is16BitSupported => true;

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        return (_is16Bit ? "16" : "8") + "_const";
    }

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation) => _is16Bit;
}

class OpNewObjInit : OpBase
{
    string[] _mem;
    int _size;
    int _referenceFields;

    string _vtable;

    public OpNewObjInit(string[] mem, int size, int referenceFields, string vtable) : base(0, "#newObjInit")
    {
        _mem = mem;
        _size = size;
        _referenceFields = referenceFields;
        _vtable = vtable;
    }

    // Read by ILObjectArrayInitializerOptimizer, which folds a run of these
    // (each stored straight into an array) into one table.
    public IReadOnlyList<string> Mem => _mem;
    public int Size => _size;
    public int ReferenceFields => _referenceFields;
    public string VTable => _vtable;

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        // The Init_Values label is only taken in Emit, for a line that is
        // really emitted: an element folded into a #newObjArrayInit table
        // must not leave its own (now unreferenced) .byte row behind.
        return null;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var memLabel = operation.Optimized
            ? $"[{_mem.Length} bytes]"
            : context.CompilerContext.GetInitValueLabel(string.Join(',', _mem));

        // var ctor = $"{context.TypeContext.Type.Name}_x_ctor";
        var ctor = 0;
        return $"{Command} {_size}, {_referenceFields}, {_vtable}, {memLabel}, {ctor}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)operation.OriginalParameter) as MethodBase;
        var parameterNum = method.GetParameters().Length;
        operation.StackContent.RemoveLast(parameterNum);

        operation.StackContent.Add(typeof(object));
    }

    public override bool Is16BitSupported => false;
}

// Built by ILObjectArrayInitializerOptimizer: one call that allocates a run
// of objects from a constant table and stores them into consecutive slots
// of the array on top of the evaluation stack (which stays there). The
// descriptor is an ordinary Init_Values row: object size, reference-field
// count, element count, first index, vtable (low, high), then every object's
// initial bytes back to back -- see asm/helper/object.asm's
// NewObjArrayInitL. Label and library flag are both taken in Emit, so a
// line that ends up not emitted links nothing.
class OpNewObjArrayInit : OpBase
{
    public const string LibraryLabel = "NewObjArrayInit";

    private readonly string[] _descriptor;

    public OpNewObjArrayInit(string[] descriptor) : base(0, "#newObjArrayInit")
    {
        _descriptor = descriptor;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        if (operation.Optimized)
            return $"{Command} [{_descriptor.Length} bytes]";
        context.CompilerContext.UsedLibraryLabels.Add(LibraryLabel);
        return $"{Command} {context.CompilerContext.GetInitValueLabel(string.Join(',', _descriptor))}";
    }
}

// Synthesized by ILStaticArrayInitializerPass, replacing Newarr;Dup;
// Ldtoken;Call(RuntimeHelpers.InitializeArray) -- allocates an array
// (like #newArr) and copies its constant contents from a baked .byte data
// label in one step (like #newObjInit, but simpler: arrays of primitives
// have no vtable/reference fields). Leaves the Stsfld that follows it
// untouched, same as ILObjectInitializerOptimizer leaves the final store
// after #newObjInit -- it just consumes the handle this operation pushes.
class OpNewArrInit : OpBase
{
    private readonly int _size;
    private readonly string _initValuesLabel;

    public OpNewArrInit(int size, string initValuesLabel) : base(0, "#newArrInit")
    {
        _size = size;
        _initValuesLabel = initValuesLabel;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{_size}, {_initValuesLabel}";
    }
}

// Shared by every "resolve an object's heap pointer, then read one field
// off it" operation (OpPushFld here; OpPushFldAt in Operands/
// OperandInline.cs) -- lets ILMethodCachedFieldAccessPass recognize two
// such operations reading the SAME object back to back and collapse the
// second one's own resolveObjPtr call, regardless of which of the two
// concrete classes either side is (this, a trivially-substituted local,
// ...). See that pass's own comment for the full reasoning.
// Any operation that resolves a specific, statically-known object (by
// its compile-time-constant relpos) via resolveObjPtr -- read (
// IPushFldOperation) or write (OpSetfld/OpIncfld). ILMethodCachedFieldAccessPass
// uses this uniformly to track "which relpos is currently resolved into
// tmpPointer" across a method's whole CFG, regardless of whether the
// access that established it was a read or a write.
interface IObjectRootOperation
{
    string RelPos { get; }
}

interface IPushFldOperation : IObjectRootOperation
{
    string Pos { get; }
    bool IsFloat { get; }
    bool Is16BitField { get; }
}

class OpPushFld : OpBase, IPushFldOperation
{
    private readonly string thisVar;
    private readonly string pos;
    private readonly bool is16Bit;
    private readonly bool isFloat;

    public string RelPos => thisVar;
    public string Pos => pos;
    bool IPushFldOperation.IsFloat => isFloat;
    bool IPushFldOperation.Is16BitField => is16Bit;

    // isFloat is passed in rather than read from StackContent: the
    // ILPropertyGettterOptimizer's shorter rule deliberately leaves
    // StackContent null on the fused operation.
    public OpPushFld(string thisVar, string pos, bool is16Bit, bool isFloat = false) : base(0, "#pushfld")
    {
        this.thisVar = thisVar;
        this.pos = pos;
        this.is16Bit = is16Bit;
        this.isFloat = isFloat;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        // #pushfldflt (asm/helper/optimized.asm): a float field is 5 bytes,
        // which neither #pushfld8 nor #pushfld16 pushes.
        if (isFloat)
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{pos}";
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation) => is16Bit;

    // #pushfld* reads the object from rel_pos 1; a static-frame method
    // (ILStaticFramePass) names its slot explicitly via the _at variant.
    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        LocalsAccess.IsStatic(thisVar)
            ? $"#pushfld{SizeSuffix(context, operation)}_at {thisVar}, {pos}"
            : base.Emit(context, operation);
}

// Built by ILMethodCachedFieldAccessPass, replacing a second (or third,
// ...) IPushFldOperation that reads a field off an object ALREADY
// resolved by an immediately preceding one -- skips resolveObjPtr
// entirely and reads straight out of the already-populated tmpPointer.
// Implements IPushFldOperation itself (reporting the SAME relPos it was
// built from, even though it never resolves anything on its own) so a
// THIRD consecutive read of the same object chains onto this one exactly
// like it would onto a real resolve.
class OpPushFldCached : OpBase, IPushFldOperation
{
    private readonly string _relPos;
    private readonly string _pos;
    private readonly bool _is16Bit;
    private readonly bool _isFloat;

    public string RelPos => _relPos;
    public string Pos => _pos;
    bool IPushFldOperation.IsFloat => _isFloat;
    bool IPushFldOperation.Is16BitField => _is16Bit;

    public OpPushFldCached(string relPos, string pos, bool is16Bit, bool isFloat) : base(0, "#pushfld")
    {
        _relPos = relPos;
        _pos = pos;
        _is16Bit = is16Bit;
        _isFloat = isFloat;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) =>
        $"{_pos}";

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (_isFloat)
            return "flt_cached";
        return _is16Bit ? "16_cached" : "8_cached";
    }

    // No SetStackContent override, deliberately: this pass runs AFTER
    // ILMethodBuildEvaluationStackPass, replacing Operation in place on
    // the SAME ILOperation whose StackContent that earlier pass already
    // set correctly (from whichever real IPushFldOperation used to sit
    // here, before being replaced). Nothing re-invokes SetStackContent on
    // an existing line after that point, so there's nothing to recompute
    // -- and no field Type to (mis)derive from the IsFloat/Is16BitField
    // booleans alone, which this class deliberately keeps instead of a
    // Type specifically to avoid needing one.
}

class OpDup : OpBase
{
    public OpDup() : base(0, "#stack_duplicate")
    {

    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var last = operation.StackContent.Last();
        operation.StackContent.Add(last);
    }

    public override bool Is16BitSupported => true;
}

class OpPop : OpBase
{
    public OpPop() : base(0, "#stack_pop")
    {

    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(1);
    }

    // A discarded value takes all of its bytes off the stack: a ulong or
    // string result (2 bytes) or a float (5), not just the top byte -- e.g.
    // a call returning ulong used as a statement.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        int bytes = operation.PreviousInstructions.Count > 0
            ? operation.PreviousInstructions[0].StackContent.Last().GetStorageBytes()
            : 1;
        return bytes switch
        {
            1 => "#stack_pop",
            2 => "#stack_pop16",
            _ => $"#stack_pop_n {bytes}",
        };
    }
}

class OpPushBase : OpBase
{
    public OpPushBase(int parameterSize) : base(parameterSize, "#stack_push_int")
    {

    }

    public OpPushBase(int parameterSize, string command) : base(parameterSize, command) { }
}

class OpLdConst : OpPushBase
{
    public OpLdConst(int parameterSize) : base(parameterSize)
    {

    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        if (WidenedByNext(operation))
            operation.StackContent.Add(typeof(long));
        else
        {
            // int/uint (and bool, char, byte...) are one byte here: a
            // literal outside -128..255 used as one would silently lose its
            // high bits (or fail later in the assembler).
            if (operation.RawParameter is int v && (v < -128 || v > 255))
                throw new UnsupportedFeatureException(DiagnosticCodes.ConstantOutOfRange,
                    $"The constant {v} does not fit in 8 bits: int and uint are 8-bit values on the C64 (0..255, or -128..127), so it would become {v & 255}.",
                    $"Use ulong/long (16-bit, 0..65535) where this value is used, e.g. a ulong variable or {v}UL.");
            operation.StackContent.Add(typeof(int));
        }
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation) => WidenedByNext(operation);

    // A constant directly followed by Conv_i8/Conv_u8 is pushed 16 bits wide
    // and the Conv then has nothing to do -- but only when this constant is
    // the Conv's sole producer. A labelled Conv is a branch target (e.g.
    // `x = c ? 136u : 149u` passed as a ulong: one Conv after the join), and
    // its other predecessor still pushes 8 bits, so the Conv stays a real
    // widening and this constant must stay 8 bits too -- otherwise this path
    // pushed three bytes for a two-byte value and leaked one on the hardware
    // stack every time it ran.
    private static bool WidenedByNext(ILOperation operation)
    {
        var next = operation.NextInstructions[0];
        return (next.OpCode == ILOpCode.Conv_i8 || next.OpCode == ILOpCode.Conv_u8) && string.IsNullOrEmpty(next.Label);
    }

}

class OpLdc_i4_const : OpLdConst
{
    private readonly int _value;
    public OpLdc_i4_const(int value) : base(0)
    {
        _value = value;
    }

    // Previously pre-truncated \value.ToByte() in the constructor above --
    // fine for the 8-bit-width case (Ldc_i4_m1's -1 becomes 255, and
    // #stack_push_int8's own "# < \value" byte-extraction still resolves
    // that correctly), but WRONG whenever Conv_i8/Conv_u8 follows (Is16Bit
    // above already detects that, appending "16" to #stack_push_int's
    // command): #stack_push_int16 then computed the high/low byte of the
    // literal integer 255, i.e. 0x00FF, instead of -1's actual 16-bit
    // two's-complement pattern 0xFFFF -- `long x = -1;` silently became
    // 65535u reinterpreted, not -1. Returning the raw (untruncated) value
    // instead, matching OpLdc_i4/OpLdc_i4_s below (neither of which
    // pre-truncates), lets 64tass's own "<"/">" byte-extraction operators
    // do the actual truncation/sign-extension at the width #stack_push_int8
    // or #stack_push_int16 actually needs -- found via
    // Test/SignedLongBranchTests.cs's `long a = -1;` cases failing despite
    // the new branch_less16/branch_greater16 macros being individually
    // correct (confirmed by feeding them the right bytes directly).
    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return _value;
    }

}

class OpLdc_i4 : OpLdConst
{
    public OpLdc_i4() : base(4)
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return ((int)(operation.RawParameter));
    }
}

class OpLdc_i4_s : OpLdConst
{
    public OpLdc_i4_s() : base(1)
    {
    }

    // ldc.i4.s's IL operand is a SIGNED byte (ECMA-335) -- but
    // ILMethodCodePass.cs's decoder reads every 1-byte parameter as a
    // plain unsigned `input[index++]` (0..255), with no opcode-specific
    // sign handling, so operation.RawParameter arrives here as e.g. 251
    // for a source-level -5, not -5 itself. Harmless for this op's
    // original 8-bit-only usage (#stack_push_int8's own "< \value" byte
    // extraction resolves 251 and -5 to the identical 0xFB either way),
    // but WRONG once Conv_i8/Conv_u8 follows and Is16Bit (below) appends
    // "16": #stack_push_int16 251 computes the 16-bit pair for the
    // literal integer 251 (0x00FB), not -5's actual two's-complement
    // pattern (0xFFFB) -- same bug class as OpLdc_i4_const's fix above,
    // just arriving via the IL decoder's byte-reading instead of this
    // class's own conversion. Sign-extending here (rather than teaching
    // the shared decoder about per-opcode signedness) keeps the fix local
    // to the one opcode that actually needs it.
    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return (int)(sbyte)(int)operation.RawParameter;
    }
}

// Ldc_r4 (a float literal). Deliberately not an OpLdConst subclass -- that
// base's SetStackContent always adds int/long, never float, and its
// Is16BitSupported/Is16Bit machinery (8-vs-16 suffix) doesn't apply here at
// all: the command name itself ("#stack_push_mflpt_const", a fixed macro
// with no width variants) already fully encodes what this pushes.
//
// The IL payload for Ldc_r4 is 4 raw bytes, read generically by
// ILMethodCodePass as a little-endian int (unchecked overflow reconstructs
// the exact 32-bit pattern regardless of sign) -- reinterpreting those bits
// as a float and converting to the C64's 5-byte MFLPT format (Mflpt.ToBytes)
// happens once, here, at compile time, not in any hand-written 6502.
class OpLdc_r4 : OpPushBase
{
    public OpLdc_r4() : base(4, "#stack_push_mflpt_const")
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(typeof(float));
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        int bits = (int)operation.RawParameter;
        float value = BitConverter.Int32BitsToSingle(bits);
        var mflpt = Mflpt.ToBytes(value);
        return string.Join(",", mflpt);
    }
}

class OpLdloc : OpPushBase
{
    public int VarIndex;
    public OpLdloc(int varIndex) : base(0, "#locals_push_value")
    {
        VarIndex = varIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {

        int relPos = context.GetLocalVariableReferencePosition(VarIndex);
        return $"{relPos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex));
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex).GetStorageBytes() == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE (see zp_local0's own comment in asm/helper/zeropage.asm):
    // a promoted local is always a single byte by eligibility, so this
    // never needs a 16-bit/float variant the way #locals_push_value* does.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedLocalSlot(operation.SourceMethod, VarIndex);
        if (slot != null)
            return $"#zp_push_value8 {slot}";
        return base.Emit(context, operation);
    }
}

class OpLdloc_s : OpPushBase
{
    public OpLdloc_s() : base(1, "#locals_push_value")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {

        int relPos = context.GetLocalVariableReferencePosition((int)operation.RawParameter);
        return $"{relPos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(context.GetLocalVariableType(operation.SourceMethod ?? context.Method, (int)operation.OriginalParameter));
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetLocalVariableType(operation.SourceMethod ?? context.Method, (int)operation.OriginalParameter).GetStorageBytes() == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetLocalVariableType(operation.SourceMethod ?? context.Method, (int)operation.OriginalParameter) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE, see OpLdloc's own copy of this comment.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedLocalSlot(operation.SourceMethod, (int)operation.OriginalParameter);
        if (slot != null)
            return $"#zp_push_value8 {slot}";
        return base.Emit(context, operation);
    }
}

class OpLdarg : OpPushBase
{
    // Public, like OpLdloc.VarIndex -- ILMethodIntOperandFusionOptimizer's
    // IsFusableInt8Leaf needs to check this index against
    // PromotedParameterSlot before treating this as a fusable leaf, the
    // same way it already does for OpLdloc.VarIndex.
    public int ArgIndex;
    public OpLdarg(int argIndex) : base(0, "#locals_push_value")
    {
        ArgIndex = argIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        int relPos = context.GetParameterReferencePosition(ArgIndex);
        return $"{relPos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex));
    }


    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetParameterSize(operation.SourceMethod ?? context.Method, ArgIndex) == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE, see OpLdloc's own copy of this comment (ILMethodPromoteParametersPass).
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedParameterSlot(operation.SourceMethod, ArgIndex);
        if (slot != null)
            return $"#zp_push_value8 {slot}";
        return base.Emit(context, operation);
    }
}

// Ldarg_s -- same as OpLdarg above, but for a method's 5th+ parameter
// (Ldarg_0..Ldarg_3 bake the index into the opcode itself; beyond that,
// Roslyn emits Ldarg_s with the index as a real 1-byte IL operand
// instead). Reads the index from operation.OriginalParameter, not
// RawParameter -- by the time SetStackContent/Is16Bit/SizeSuffix run,
// RawParameter has already been overwritten with ConvertParameter's own
// return value (see ILMethodCodePass.cs), same reason OpNewObj's Emit/
// SetStackContent use OriginalParameter for the same kind of lookup.
class OpLdarg_s : OpPushBase
{
    public OpLdarg_s() : base(1, "#locals_push_value")
    {
    }

    private static int ArgIndex(ILOperation operation) => (int)operation.OriginalParameter;

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        int relPos = context.GetParameterReferencePosition(ArgIndex(operation));
        return $"{relPos}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex(operation)));
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetParameterSize(operation.SourceMethod ?? context.Method, ArgIndex(operation)) == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex(operation)) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE, see OpLdloc's own copy of this comment (ILMethodPromoteParametersPass).
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedParameterSlot(operation.SourceMethod, ArgIndex(operation));
        if (slot != null)
            return $"#zp_push_value8 {slot}";
        return base.Emit(context, operation);
    }
}

class OpLdsld : OpPushBase
{
    public OpLdsld() : base(4, "#stack_push_var")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.RawParameter);
        return $"{field.DeclaringType.FullName.ToValidName()}_field_{field.Name.ToValidName()}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.OriginalParameter);
        operation.StackContent.Add(field.FieldType);
    }

    // #stack_push_var (unsuffixed) is stack_push_var8 -- correct only for
    // int/uint/bool/reference-typed fields (all 1 byte in this compiler's
    // storage model). A wider field (ulong/long: 2 bytes, float: 5) was
    // silently pushing only its first byte regardless -- invisible for a
    // self-contained "read the field, do something, write it back"
    // sequence (nothing else disagrees about the width), but corrupts the
    // evaluation stack's actual byte count the moment that value is
    // consumed by something that expects the real width (found via a
    // `ulong` field passed to Sprite.X from inside a compiled interrupt
    // handler: the callee pulled one byte more than this pushed, eating
    // into OnInterrupt's own saved state and permanently wedging future
    // interrupt delivery -- see asm/C64.asm).
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.OriginalParameter);
        var address = $"{field.DeclaringType.FullName.ToValidName()}_field_{field.Name.ToValidName()}";
        if (field.FieldType == typeof(float))
            return $"#stack_push_var_mflpt {address}";
        if (field.FieldType.GetStorageBytes() == 2)
            return $"#stack_push_var16 {address}";
        return base.Emit(context, operation);
    }
}

class OpLdnull : OpPushBase
{
    public OpLdnull() : base(0)
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) => 0;

    // IL's `ldnull` is untyped -- .NET erases the target type, unlike every
    // other reference push here (a class instance is always a 1-byte
    // object-table handle, GetStorageBytes()==1). string is the ONE
    // reference type stored as a real 2-byte pointer instead
    // (TypeExtensions.GetStorageBytes), so "string s = null;"/"s == null"/
    // etc. need Ldnull to push 2 bytes, not the 1-byte handle every other
    // "SomeClass x = null;" in this codebase already relies on -- pushing
    // the wrong width silently desyncs the evaluation stack (confirmed:
    // this was an unreachable latent bug before string support existed,
    // since nothing previously compared/stored a null string).
    //
    // The real (2 vs 1 byte) width is figured out here, in SetStackContent,
    // by looking at exactly where the pushed value is consumed: the local/
    // field/parameter/return slot it's stored into, the type of the OTHER
    // operand of an immediately-following `==`/`!=` against null (which is
    // what "s == null" actually compiles to -- a plain `ceq`, NOT a call to
    // string's overloaded op_Equality, confirmed empirically: the C# null-
    // check idiom bypasses the user operator since reference-null-ness is
    // decidable without it), or -- when null is genuinely passed to a call
    // as its LAST argument (`string.Equals(s, null)`) -- that argument's
    // declared type. Is16Bit (below, at emit time) recomputes the same
    // answer rather than caching it on this ILOperation -- there's nowhere
    // safe to cache it: RawParameter already holds the "0" immediate Emit
    // appends after the push command, and OpLdnull itself is one instance
    // reused for every `ldnull` in the whole program (CommandMap), so it
    // can't hold per-call-site state either. Recomputing is cheap and, since
    // it never reads this operation's OWN (by-then-already-grown)
    // StackContent, always gives the same answer both times. An
    // instruction shape this doesn't recognize (most notably: null NOT as
    // the trailing call argument, e.g. `null == s` instead of `s == null`)
    // is rejected at compile time rather than risking the exact class of
    // silent corruption this fixes.
    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(DestinationStorageBytes(context, operation) == 2 ? typeof(string) : typeof(object));
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return DestinationStorageBytes(context, operation) == 2;
    }

    private static int DestinationStorageBytes(CompilerMethodContext context, ILOperation nullOp)
    {
        // A chained assignment ("a1 = a2 = a3 = null;") compiles to
        // `ldnull; dup; stloc a3; dup; stloc a2; stloc a1;` -- Dup doesn't
        // consume or change the pushed value, so it's skipped over (bounded,
        // like every other forward walk here) to find the real consumer;
        // whichever store this reaches first is exactly as good as any
        // other in the chain, since C# requires them all to be the same
        // type. Confirmed via the real IL (Test/GCTest.cs's
        // Hierarchies_Local_Variable_Root has exactly this shape).
        var next = nullOp.NextInstructions.Count == 1 ? nullOp.NextInstructions[0] : null;
        for (int hops = 0; next?.Operation is OpDup && hops < 8; hops++)
            next = next.NextInstructions.Count == 1 ? next.NextInstructions[0] : null;
        switch (next?.Operation)
        {
            case OpLdftn:
                // `SomeDelegate d = StaticMethod;` -- `ldnull; ldftn StaticMethod;
                // newobj SomeDelegate::.ctor(object, native int)`. This Ldnull is
                // the delegate constructor's "target object" argument (there is
                // none, for a static method), always 1 byte: OpNewObj's own Emit
                // special-cases this exact construction shape
                // (#stack_construct_static_delegate) and already assumes/requires
                // exactly that width, regardless of what follows Ldftn.
                return 1;
            case OpStloc stloc:
                return context.GetLocalVariableType(next.SourceMethod ?? context.Method, stloc.VarIndex).GetStorageBytes();
            case OpStloc_s:
                return context.GetLocalVariableType(next.SourceMethod ?? context.Method, (int)next.OriginalParameter).GetStorageBytes();
            case OpStarg_s:
                return context.GetParameterType(next.SourceMethod ?? context.Method, (int)next.OriginalParameter).GetStorageBytes();
            case OpStfld:
                {
                    var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)next.OriginalParameter);
                    return field.FieldType.GetStorageBytes();
                }
            case OpStsfld:
                {
                    var field = context.CompilerContext.Assembly.ManifestModule.ResolveField((int)next.OriginalParameter);
                    return field.FieldType.GetStorageBytes();
                }
            case OpRet:
                {
                    var method = context.Method as MethodInfo;
                    return method != null && method.ReturnType != typeof(void) ? method.ReturnType.GetStorageBytes() : 1;
                }
            case OpStElem:
                {
                    // `a[i] = null;` -- `ldloc a; ldc.i4 i; ldnull; stelem.ref;`.
                    // OpStElem itself only learns the element type from ITS OWN
                    // SetStackContent (StackContent.Last(2) at THAT point),
                    // which hasn't run yet here (this runs first, in program
                    // order) -- so the array's type is read the same safe way
                    // as the Ceq case above: nullOp's immediate predecessor
                    // (pushing the index) has its own already-finalized
                    // StackContent, [..., arrayType, indexType], with the
                    // array one below the top.
                    if (nullOp.PreviousInstructions.Count != 1)
                        break;
                    var stack = nullOp.PreviousInstructions[0].StackContent;
                    if (stack == null || stack.Count < 2)
                        break;
                    var elementType = stack.Last(1).GetElementType();
                    return elementType?.GetStorageBytes() ?? 1;
                }
            case OpCompare:
                {
                    // `s == null` compiles to a plain `ceq`; `s != null`
                    // (used as a value, e.g. in a ternary -- a direct `if`
                    // instead compiles to brtrue/brfalse on s with no ldnull
                    // at all, see below) compiles to `cgt.un` (an unsigned
                    // "not zero" test), not to `ceq` -- confirmed by
                    // dumping the actual IL rather than assuming; every
                    // OpCompare opcode (Ceq/Cgt/Cgt_un/Clt/Clt_un) has the
                    // same "both operands must be the same width" structure,
                    // so all are handled here alike. The other operand's
                    // type is nullOp's immediate PREDECESSOR's already-
                    // finalized StackContent (a separate, never-mutated-
                    // again list on THAT instruction) -- not
                    // operation.StackContent here, which SetStackContent is
                    // about to grow with THIS Ldnull's own entry.
                    if (nullOp.PreviousInstructions.Count != 1)
                        break;
                    var other = nullOp.PreviousInstructions[0].StackContent?.LastOrDefault();
                    if (other == null)
                        break;
                    return other.GetStorageBytes();
                }
            case OpCall or OpCallVirt:
                {
                    // nullOp directly precedes the call, so (this compiler's
                    // "last pushed = first popped" argument convention) it is
                    // the LAST declared parameter -- never the receiver,
                    // which is always pushed first for an instance call.
                    var method = context.CompilerContext.Assembly.ManifestModule.ResolveMethod((int)next.OriginalParameter) as MethodBase;
                    var parameters = method?.GetParameters();
                    if (parameters == null || parameters.Length == 0)
                        break;
                    return parameters[parameters.Length - 1].ParameterType.GetStorageBytes();
                }
        }

        throw new UnsupportedFeatureException(DiagnosticCodes.UnsupportedInstruction,
            "This use of 'null' is not supported: the compiler cannot tell whether it needs a 1-byte object " +
            "reference or a 2-byte string pointer here.",
            "Put it in a variable first (string empty = null; ... ) and use the variable, or write the " +
            "non-null value on the left (s == null instead of null == s).");
    }
}

class OpPullBase : OpBase
{
    public OpPullBase(int parameterSize) : base(parameterSize, "#stack_pull_int")
    {

    }
}

class OpStloc : OpBase
{
    public int VarIndex { get; }
    public OpStloc(int varIndex) : base(0, "#locals_pull_value")
    {
        VarIndex = varIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var body = context.Method.GetMethodBody();
        var variables = body.LocalVariables;
        var index = context.GetLocalVariableReferencePosition(VarIndex);
        var isRef = variables[VarIndex].LocalType.IsReferenceCounted() ? "1" : "0";
        return $"{index}, {isRef}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var last = operation.StackContent.Last();
        last.CheckCompatible(context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex));
        operation.StackContent.RemoveLast(1);
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex).GetStorageBytes() == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetLocalVariableType(operation.SourceMethod ?? context.Method, VarIndex) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE (see zp_local0's own comment in asm/helper/zeropage.asm): no
    // ref-counting parameter needed here (eligibility already excludes
    // every reference-counted type).
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedLocalSlot(operation.SourceMethod, VarIndex);
        if (slot != null)
            return $"#zp_pull_value8 {slot}";
        return base.Emit(context, operation);
    }
}

class OpStsfld : OpBase
{
    public OpStsfld() : base(4, "#stack_pull_int_ref")
    {
    }
    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.RawParameter);
        var address = $"{field.ReflectedType.FullName.ToValidName()}_field_{field.Name.ToValidName()}";
        string isRef = field.FieldType.IsReferenceCounted() ? "1" : "0";
        return $"{address}, {isRef}";
    }

    // #stack_pull_int_ref is 1-byte-wide (plus the reference-counting
    // dance, which only ever applies to 1-byte object handles in this
    // compiler's object model) -- see OpLdsld's identical issue for the
    // full story. A wider field (ulong/long, float) never needs the ref
    // half at all (IsReferenceCounted() is false for both), so it's not
    // just a width suffix here: it's a genuinely different macro, with no
    // ref parameter.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.OriginalParameter);
        var address = $"{field.ReflectedType.FullName.ToValidName()}_field_{field.Name.ToValidName()}";
        if (field.FieldType == typeof(float))
            return $"#stack_pull_mflpt {address}";
        if (field.FieldType.GetStorageBytes() == 2)
            return $"#stack_pull_int16 {address}";
        return base.Emit(context, operation);
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var field = context.Method.ReflectedType.Module.ResolveField((int)operation.OriginalParameter);
        var last = operation.StackContent.Last();
        last.CheckCompatible(field.FieldType);
        operation.StackContent.RemoveLast(1);
    }

}

// starg.s: `a = a + 1;` where a is a parameter. Parameters live in the same
// locals stack as locals (see OpLdarg's #locals_push_value), so this is
// OpStloc's #locals_pull_value aimed at the parameter's slot -- including
// the reference-count update when the parameter is an object reference.
class OpStarg_s : OpBase
{
    public OpStarg_s() : base(1, "#locals_pull_value")
    {
    }

    private static int ArgIndex(ILOperation operation) => (int)operation.OriginalParameter;

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var index = ArgIndex(operation);
        var relPos = context.GetParameterReferencePosition(index);
        var isRef = context.GetParameterType(index).IsReferenceCounted() ? "1" : "0";
        return $"{relPos}, {isRef}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Last().CheckCompatible(context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex(operation)));
        operation.StackContent.RemoveLast(1);
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetParameterSize(operation.SourceMethod ?? context.Method, ArgIndex(operation)) == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetParameterType(operation.SourceMethod ?? context.Method, ArgIndex(operation)) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE (see zp_local0's own comment in asm/helper/zeropage.asm):
    // no ref-counting parameter needed here, same reason OpStloc's own
    // copy of this comment gives -- eligibility already excludes every
    // reference-counted type.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedParameterSlot(operation.SourceMethod, ArgIndex(operation));
        if (slot != null)
            return $"#zp_pull_value8 {slot}";
        return base.Emit(context, operation);
    }
}

class OpStloc_s : OpBase
{
    public OpStloc_s() : base(1, "#locals_pull_value")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var body = context.Method.GetMethodBody();
        var variables = body.LocalVariables;
        var index = context.GetLocalVariableReferencePosition((int)operation.RawParameter);
        var isRef = variables[(int)operation.RawParameter].LocalType.IsReferenceCounted() ? "1" : "0";
        return $"{index}, {isRef}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(1);
    }

    public override bool Is16BitSupported => true;

    public override bool Is16Bit(CompilerMethodContext context, ILOperation operation)
    {
        return context.GetLocalVariableType(operation.SourceMethod ?? context.Method, (int)operation.OriginalParameter).GetStorageBytes() == 2;
    }

    protected override string SizeSuffix(CompilerMethodContext context, ILOperation operation)
    {
        if (context.GetLocalVariableType(operation.SourceMethod ?? context.Method, (int)operation.OriginalParameter) == typeof(float))
            return "flt";
        return base.SizeSuffix(context, operation);
    }

    // PROTOTYPE, see OpStloc's own copy of this comment.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var slot = context.PromotedLocalSlot(operation.SourceMethod, (int)operation.OriginalParameter);
        if (slot != null)
            return $"#zp_pull_value8 {slot}";
        return base.Emit(context, operation);
    }
}


class OpSwitch : OpBase
{
    public OpSwitch() : base(-1)
    {

    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        return $"#switch {context.Method.GetLabel()}_Jump_{operation.Position}, {((List<int>)operation.RawParameter).Count}";
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.RemoveLast(1);
    }

    public override void SetNextInstructions(CompilerMethodContext context, ILOperation operation, ILOperation nextOperation)
    {
        List<int> parameters = (List<int>)operation.RawParameter;
        foreach (var parameter in parameters)
        {
            var target = parameter + operation.Position + parameters.Count * 4 + 5;
            var label = $"{context.Method.GetLabel()}_{target}";
            var jmpInstruction = context.Lines.FirstOrDefault(l => l.Label == label);

            operation.NextInstructions.Add(jmpInstruction);
        }

        base.SetNextInstructions(context, operation, nextOperation);
    }
}

class OpRet : OpBase
{
    public OpRet() : base(0, "#method_exit")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        List<string> refList = new List<string>();
        bool isInstance = !context.Method.IsStatic;

        for (int i = 0; i < context.Method.GetParameters().Length; i++)
        {
            if (context.Method.GetParameters()[i].ParameterType.IsReferenceCounted())
                refList.Add(context.GetParameterReferencePosition(i + (isInstance ? 1 : 0)).ToString());
        }

        refList.AddRange(context.GetLocalRefPositions());

        if (context.IsFrameless)
            return $"{context.GetLocalsSize()}, [{string.Join(',', refList)}]";
        return $"{context.GetLocalStackSize()}, [{string.Join(',', refList)}]";
    }

    internal static string StaticExitLabel(CompilerMethodContext context) => $"{context.Method.GetLabel()}_sf_exit";

    // The shared exit of a callee-pulls static frame (sf_exit_saved): its
    // own label on a line of its own, then the release/return sequence.
    internal static string StaticExitBlock(CompilerMethodContext context)
    {
        var refList = new List<string>();
        bool isInstance = !context.Method.IsStatic;
        var parameters = context.Method.GetParameters();
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i].ParameterType.IsReferenceCounted())
                refList.Add(context.GetParameterReferencePosition(i + (isInstance ? 1 : 0)).ToString());
        refList.AddRange(context.GetLocalRefPositions());
        return $"\n{StaticExitLabel(context)}\n    #sf_exit_saved {context.StaticFrame.ReturnAddressRel}, [{string.Join(',', refList)}]";
    }

    // A frameless method (CompilerMethodContext.IsFrameless) leaves through
    // #method_leave, whose parameter is just its locals size.
    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        // A static-frame method (ILStaticFramePass) has nothing to release
        // or rewind: the return value goes back in registers.
        // RawParameter is "<size>, [<ref_list>]"; the ref list (rel_pos of
        // every reference-typed parameter/local) is already in static form.
        if (context.StaticFrame is { CalleePulls: true })
        {
            // One shared exit per method: the last line emits it, every
            // other ret jumps there.
            return ReferenceEquals(operation, context.Lines[^1])
                ? StaticExitBlock(context)
                : $"jmp {StaticExitLabel(context)}";
        }
        if (context.StaticFrame != null)
        {
            var raw = operation.RawParameter.ToString();
            return $"#sf_exit {context.StaticFrame.ReturnBytes}, {raw.Substring(raw.IndexOf('['))}";
        }
        var text = base.Emit(context, operation);
        return context.IsFrameless ? text.Replace("#method_exit", "#method_leave") : text;
    }

    public override void SetNextInstructions(CompilerMethodContext context, ILOperation operation, ILOperation nextOperation)
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var method = context.Method as MethodInfo;
        if (method != null && method.ReturnType == typeof(void) && operation.StackContent.Count != 0)
            throw new InvalidOperationException($"Stack should be empty. {context.Method.Name}");

        if (method != null && method.ReturnType != typeof(void))
        {
            if (operation.StackContent.Count != 1)
                throw new InvalidOperationException($"Stack should contain 1 element. {context.Method.Name}");

            operation.StackContent[0].CheckCompatible(method.ReturnType);
        }

    }
}

class OpIncVar : OpBase
{
    private int _varIndex;
    public OpIncVar(int varIndex) : base(0, "#inc_var")
    {
        _varIndex = varIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var refPos = context.GetLocalVariableReferencePosition(_varIndex);
        return $"{refPos}";
    }
}

class OpDecVar : OpBase
{
    private int _varIndex;
    public OpDecVar(int varIndex) : base(0, "#dec_var")
    {
        _varIndex = varIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var refPos = context.GetLocalVariableReferencePosition(_varIndex);
        return $"{refPos}";
    }
}

// PROTOTYPE (see zp_local0's comment in zeropage.asm): zp-addressed twins
// of OpIncVar/OpDecVar/OpInitVar, synthesized instead of those by
// ILMethodIncOptimizer/ILMethodDecOptimizer/ILMethodSetVariableOptimizer
// when the local involved is a promoted one -- takes the zero-page symbol
// directly rather than a varIndex, since there's no relPos to compute.
class OpIncVarZp : OpBase
{
    private readonly string _slot;
    public OpIncVarZp(string slot) : base(0, "#inc_var_zp")
    {
        _slot = slot;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) => _slot;
}

class OpDecVarZp : OpBase
{
    private readonly string _slot;
    public OpDecVarZp(string slot) : base(0, "#dec_var_zp")
    {
        _slot = slot;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) => _slot;
}

class OpInitVarZp : OpBase
{
    private readonly string _slot;
    private readonly int _value;
    public OpInitVarZp(string slot, int value) : base(0, "#init_var_zp")
    {
        _slot = slot;
        _value = value;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) => $"{_slot}, {_value}";
}

// "x = ++x;" / "x = --x;" (prefix) or "x = x++;" / "x = x--;" (postfix) used
// as an expression -- Roslyn dups the value being stored back, so it's also
// stored to a second, separate local holding the expression's result, as
// opposed to OpIncVar/OpDecVar's plain statement form ("x++;", result
// discarded). Prefix dups the NEW (post-inc/dec) value; postfix dups the
// OLD value *before* incrementing/decrementing -- different IL shapes (see
// the two peephole rules in ILMethodIncOptimizer/ILMethodDecOptimizer that
// build this), hence isPostfix controlling the emit order here: postfix
// must capture the old value into the result local *before* inc_var/dec_var
// overwrites it, since that macro mutates in place with nothing pushed.
// Emits three macro calls instead of trying to force this into the usual
// single-Command-plus-parameter shape, since it doesn't fit that model.
class OpIncOrDecVarExpr : OpBase
{
    private readonly string _incOrDecMacro;
    private readonly int _varIndex;
    private readonly int _resultVarIndex;
    private readonly bool _isPostfix;

    public OpIncOrDecVarExpr(string incOrDecMacro, int varIndex, int resultVarIndex, bool isPostfix) : base(0)
    {
        _incOrDecMacro = incOrDecMacro;
        _varIndex = varIndex;
        _resultVarIndex = resultVarIndex;
        _isPostfix = isPostfix;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var refPos = context.GetLocalVariableReferencePosition(_varIndex);
        var resultRefPos = context.GetLocalVariableReferencePosition(_resultVarIndex);
        return _isPostfix
            ? $"#locals_push_value8 {refPos}\n    #locals_pull_value8 {resultRefPos}, 0\n    {_incOrDecMacro} {refPos}"
            : $"{_incOrDecMacro} {refPos}\n    #locals_push_value8 {refPos}\n    #locals_pull_value8 {resultRefPos}, 0";
    }
}

// "arr[x++] = v;" / "Foo(x++)" -- x's postfix result isn't stored to a
// second local at all, it's consumed directly by whatever follows (an array
// index, a method argument, ...), so the dup'd old value is left on the
// (custom) stack rather than pulled into a result local -- see
// OpIncOrDecVarExpr for the "y = x++;" case that does have a result local.
// Just 2 macro calls (push the still-current value, then mutate in place)
// instead of the original 5 (push, dup, push-1, add, pull).
class OpPostIncOrDecVarLeaveOnStack : OpBase
{
    private readonly string _incOrDecMacro;
    private readonly int _varIndex;

    public OpPostIncOrDecVarLeaveOnStack(string incOrDecMacro, int varIndex) : base(0)
    {
        _incOrDecMacro = incOrDecMacro;
        _varIndex = varIndex;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation)
    {
        var refPos = context.GetLocalVariableReferencePosition(_varIndex);
        return $"#locals_push_value8 {refPos}\n    {_incOrDecMacro} {refPos}";
    }
}

class OpInitVar : OpBase
{
    private int _varIndex;
    private int _value;
    public OpInitVar(int varIndex, int value) : base(0, "#init_var")
    {
        _varIndex = varIndex;
        _value = value;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var refPos = context.GetLocalVariableReferencePosition(_varIndex);
        return $"{refPos}, {_value}";
    }
}

class OpCopyVar : OpBase
{
    private readonly object _srcRelPos;
    private readonly int _dstVarIndex;
    public OpCopyVar(object srcRelPos, int dstVarIndex) : base(0, "#copy_var")
    {
        _srcRelPos = srcRelPos;
        _dstVarIndex = dstVarIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        var dstRelPos = context.GetLocalVariableReferencePosition(_dstVarIndex);
        return $"{_srcRelPos}, {dstRelPos}";
    }
}


class OpDeref : OpBase
{
    private int _varIndex;
    public OpDeref(int varIndex) : base(0, "#deref")
    {
        _varIndex = varIndex;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{context.Method.GetLabel()}_var{_varIndex}";
    }
}

class OpDerefParam : OpBase
{
    private string _parameterName;
    public OpDerefParam(string parameterName) : base(0, "#deref")
    {
        _parameterName = parameterName;
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return $"{context.Method.GetLabel()}_{_parameterName}";
    }
}

class OpLoadPointerFromLabel : OpBase
{
    public OpLoadPointerFromLabel() : base(4, "#stack_push_pointer")
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(typeof(ulong));
    }
}

// Ldtoken takes a real 4-byte metadata token operand -- ParameterSize
// must be 4 so ILMethodCodePass's raw-byte decoder actually consumes it;
// getting this wrong (e.g. reusing a ParameterSize-0 operand like
// OpLdc_i4_const) desyncs every subsequent opcode read for the rest of
// the method, since the decode loop is a flat byte-offset walk with no
// per-instruction resync. Only real, verified use is via
// ILStaticArrayInitializerPass's rewrite of the Newarr;Dup;Ldtoken;Call
// InitializeArray;Stsfld pattern, which always marks this Optimized
// before ILMethodEmitPass runs -- see CommandMap's registration comment.
class OpLdtoken : OpBase
{
    public OpLdtoken() : base(4, "#stack_push_int")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation)
    {
        return 0;
    }

    // Real Ldtoken pushes a RuntimeFieldHandle -- ILMethodBuildEvaluationStackPass
    // (a setup pass, runs before ILStaticArrayInitializerPass's rewrite)
    // simulates the stack over the ORIGINAL, unrewritten IL, so this still
    // needs to push *something* or the immediately-following Call
    // (InitializeArray, 2 real args) pops the stack empty and the Stsfld
    // after it throws indexing a now-empty simulated stack.
    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        operation.StackContent.Add(typeof(System.RuntimeFieldHandle));
    }
}