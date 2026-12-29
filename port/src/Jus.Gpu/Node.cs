namespace Jus.Gpu;

public enum Op : byte
{
    Const, Param, X, Y,
    /// <summary>A word of the data buffer / the layer buffer.</summary>
    Data, Pixel,
    Add, Sub, Mul, Rem, And, Or, Xor, Shl, Sar, Shr,
    Eq, Ne, Lt, Le, Both, Either, Not, Select,
}

/// <summary>A 32-bit whole number (or truth value) computed for one pixel. The drawing programs are written once with these
/// (<see cref="Kernels"/>) and turned into HLSL (<see cref="Hlsl"/>) and SPIR-V (<see cref="Spirv"/>). There are no branches:
/// everything is computed, so buffer reads carry the condition under which their place is valid and read word 0 otherwise.</summary>
public sealed class Node
{
    private static readonly Dictionary<(Op, Node?, Node?, Node?, int), Node> Known = [];

    public Op Op { get; }
    public Node? A { get; }
    public Node? B { get; }
    public Node? C { get; }
    /// <summary>The constant, or the parameter's number.</summary>
    public int Value { get; }
    /// <summary>Counts up, so a node's operands always have lower numbers.</summary>
    public int Id { get; }

    private Node(Op op, Node? a, Node? b, Node? c, int value, int id) => (Op, A, B, C, Value, Id) = (op, a, b, c, value, id);

    public bool IsTruth => Op is >= Op.Eq and <= Op.Not;

    public static Node Make(Op op, Node? a = null, Node? b = null, Node? c = null, int value = 0)
    {
        lock (Known)
        {
            if (Known.TryGetValue((op, a, b, c, value), out var n)) return n;
            return Known[(op, a, b, c, value)] = new(op, a, b, c, value, Known.Count);
        }
    }

    public static implicit operator Node(int v) => Make(Op.Const, value: v);
    public static implicit operator Node(uint v) => Make(Op.Const, value: unchecked((int)v));
    public static Node Param(int i) => Make(Op.Param, value: i);
    /// <summary>The pixel, counted from the top-left corner of the operation's rectangle.</summary>
    public static readonly Node X = Make(Op.X), Y = Make(Op.Y);

    public static Node operator +(Node a, Node b) => Make(Op.Add, a, b);
    public static Node operator -(Node a, Node b) => Make(Op.Sub, a, b);
    public static Node operator *(Node a, Node b) => Make(Op.Mul, a, b);
    /// <summary>The remainder has the sign of <paramref name="a"/>.</summary>
    public static Node operator %(Node a, Node b) => Make(Op.Rem, a, b);
    public static Node operator &(Node a, Node b) => Make(a.IsTruth ? Op.Both : Op.And, a, b);
    public static Node operator |(Node a, Node b) => Make(a.IsTruth ? Op.Either : Op.Or, a, b);
    public static Node operator !(Node a) => Make(Op.Not, a);
    public static Node operator <<(Node a, Node b) => Make(Op.Shl, a, b);
    /// <summary>Arithmetic shift.</summary>
    public static Node operator >>(Node a, Node b) => Make(Op.Sar, a, b);
    public static Node operator >>>(Node a, Node b) => Make(Op.Shr, a, b);
    public static Node operator <(Node a, Node b) => Make(Op.Lt, a, b);
    public static Node operator >(Node a, Node b) => Make(Op.Lt, b, a);
    public static Node operator <=(Node a, Node b) => Make(Op.Le, a, b);
    public static Node operator >=(Node a, Node b) => Make(Op.Le, b, a);
    public static Node Is(Node a, Node b) => Make(Op.Eq, a, b);
    public static Node Not(Node a, Node b) => Make(Op.Ne, a, b);
    public static Node If(Node when, Node then, Node otherwise) => Make(Op.Select, when, then, otherwise);
    public static Node Min(Node a, Node b) => If(a < b, a, b);
    public static Node Max(Node a, Node b) => If(a < b, b, a);

    /// <summary>All nodes the given ones need, operands first.</summary>
    public static List<Node> Order(params Node[] roots)
    {
        var seen = new HashSet<Node>();
        var todo = new Stack<Node>(roots);
        while (todo.TryPop(out var n))
            if (seen.Add(n))
                foreach (var o in (Node?[])[n.A, n.B, n.C])
                    if (o is not null) todo.Push(o);
        return [.. seen.OrderBy(n => n.Id)];
    }
}

/// <summary>One drawing program: for each pixel (X, Y) of a rectangle, whether it is written and with what. Parameters 0–4 are the
/// same for all: first word of the layer drawn to, left, top, width, height.</summary>
public sealed class Kernel(string name, Node when, Node value)
{
    public const int Parameters = 32, Group = 8;
    public string Name => name;
    /// <summary>The pixel is written.</summary>
    public Node When => when;
    public Node Value => value;
    /// <summary>The word of the layer buffer that is written.</summary>
    public Node Place { get; } = Kernels.Here;
}
