using System;

namespace Compiler.Ops;

// The operations ILFixedStaticArrayPass's plan puts in place of the ordinary
// ones: the array is at a label, so its handle is never pushed. Each keeps
// its base class (and the evaluation stack's types), so every pass that
// looks at the IL still sees an array, an index and an element access; only
// the emitted code differs.

// ldsfld of a fixed array: nothing to push.
class OpFixedArray : OpLdsld
{
    public string Label { get; }

    public OpFixedArray(string label)
    {
        Label = label;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation) => $"; fixed array {Label}";
}

// ldelem (or a compound assignment's ldind): only the index is on the stack.
class OpFixedLdElem : OpLdElem
{
    private readonly string _label;

    public OpFixedLdElem(string label)
    {
        _label = label;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        $"#ldelem{(((Type)operation.RawParameter).GetStorageBytes() == 2 ? "16" : "")}_at {_label}";
}

class OpFixedStElem : OpStElem
{
    private readonly string _label;

    public OpFixedStElem(string label)
    {
        _label = label;
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        $"#stelem{(((Type)operation.RawParameter).GetStorageBytes() == 2 ? "16" : "")}_at {_label}";
}

// The dup of a compound assignment: the element's address is its index alone.
class OpFixedDupPair : OpDupPair
{
    public override string Emit(CompilerMethodContext context, ILOperation operation) => "#stack_duplicate8";
}
