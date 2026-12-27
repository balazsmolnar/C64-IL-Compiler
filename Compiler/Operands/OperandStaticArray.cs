using System;

namespace Compiler.Ops;

// Built by ILMethodStaticArrayAccessOptimizer: element access through a
// static array field with a simple index -- the index straight into Y,
// the handle straight into X, no hardware-stack round trip for either.
abstract class OpStaticArrayAccess : OpBase
{
    private readonly ILOperation _array;
    private readonly ILOperation _index;
    private readonly string _promotedSlot;
    protected readonly int ElementBytes;

    // promotedSlot: the zero-page byte of an index local/parameter
    // ILMethodPromoteLocalsPass/ILMethodPromoteParametersPass moved there.
    protected OpStaticArrayAccess(ILOperation array, ILOperation index, int elementBytes, string promotedSlot) : base(0)
    {
        _array = array;
        _index = index;
        _promotedSlot = promotedSlot;
        ElementBytes = elementBytes;
    }

    // The array's own address (ILFixedStaticArrayPass), or null: a handle.
    protected string FixedLabel => (_array.Operation as OpFixedArray)?.Label;

    // Fixed array, constant index: the element's address.
    protected string FixedElement => _index.Operation is OpLdConst ? $"{FixedLabel}+{(int)_index.RawParameter * ElementBytes}" : null;

    // Fixed array: the index can go into Y without touching A.
    protected string IndexToY => ElementBytes != 1 ? null : _index.Operation switch
    {
        OpLdsld => $"ldy {_index.RawParameter}",
        _ when _promotedSlot != null => $"ldy {_promotedSlot}",
        _ when LocalsAccess.IsStatic(_index.RawParameter) => LocalsAccess.Load(_index.RawParameter, "ldy"),
        _ => null,
    };

    // Y = index * element size, and for a heap array X = the array's handle; tmpPointer = its data.
    protected string Address()
    {
        string y;
        bool wide = ElementBytes == 2;
        switch (_index.Operation)
        {
            case not OpLdConst and not OpLdsld when _promotedSlot != null:
                y = wide ? $"lda {_promotedSlot}\nasl\ntay" : $"ldy {_promotedSlot}";
                break;
            case OpLdConst:
                y = $"ldy #<{(wide ? (int)_index.RawParameter * 2 : (int)_index.RawParameter)}";
                break;
            case OpLdsld:
                y = wide ? $"lda {_index.RawParameter}\nasl\ntay" : $"ldy {_index.RawParameter}";
                break;
            default: // unpromoted local or parameter: RawParameter is its rel_pos
                y = $"{LocalsAccess.Load(_index.RawParameter)}\n{(wide ? "asl\n" : "")}tay";
                break;
        }
        return FixedLabel != null ? IndexToY ?? y : $"{y}\nldx {_array.RawParameter}\njsr resolveObjPtr";
    }
}

class OpStaticArrayLoad : OpStaticArrayAccess
{
    public OpStaticArrayLoad(ILOperation array, ILOperation index, int elementBytes, string promotedSlot) : base(array, index, elementBytes, promotedSlot)
    {
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        FixedLabel is string label
            ? FixedElement is string element ? $"#stack_push_var{(ElementBytes == 2 ? "16" : "8")} {element}"
            : Address() + (ElementBytes == 2 ? $"\nlda {label}+1,y\npha\nlda {label},y\npha" : $"\nlda {label},y\npha")
        : Address() + (ElementBytes == 2
            ? "\niny\nlda (tmpPointer),y\npha\ndey\nlda (tmpPointer),y\npha"
            : "\nlda (tmpPointer),y\npha");
}

class OpStaticArrayStore : OpStaticArrayAccess
{
    public OpStaticArrayStore(ILOperation array, ILOperation index, int elementBytes, string promotedSlot) : base(array, index, elementBytes, promotedSlot)
    {
    }

    public override string Emit(CompilerMethodContext context, ILOperation operation) =>
        FixedLabel is string label
            ? FixedElement is string element ? $"{(ElementBytes == 2 ? "#stack_pull_int16" : "#stack_pull_int8")} {element}"
            // (pulled first when it can be: the value may then stay in A)
            : IndexToY is string y ? $"pla\n{y}\nsta {label},y"
            : Address() + (ElementBytes == 2 ? $"\npla\nsta {label},y\npla\nsta {label}+1,y" : $"\npla\nsta {label},y")
        : Address() + (ElementBytes == 2
            ? "\npla\nsta (tmpPointer),y\niny\npla\nsta (tmpPointer),y"
            : "\npla\nsta (tmpPointer),y");
}
