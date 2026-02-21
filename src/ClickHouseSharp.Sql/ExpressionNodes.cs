namespace ClickHouseSharp.Sql;

public abstract record ExpressionNode;

public sealed record ColumnRefNode(string Column, string? Table = null) : ExpressionNode;

public sealed record StarNode(string? Table = null) : ExpressionNode;

public sealed record LiteralNode(object? Value, LiteralType Type) : ExpressionNode;

public enum LiteralType { Integer, Float, String, Boolean, Null }

public sealed record FunctionCallNode(
    string FunctionName,
    IReadOnlyList<ExpressionNode> Arguments,
    bool Distinct = false
) : ExpressionNode
{
    public bool Equals(FunctionCallNode? other) =>
        other is not null &&
        FunctionName == other.FunctionName &&
        Distinct == other.Distinct &&
        Arguments.SequenceEqual(other.Arguments);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(FunctionName);
        hash.Add(Distinct);
        foreach (var arg in Arguments) hash.Add(arg);
        return hash.ToHashCode();
    }
}

public sealed record BinaryOpNode(
    ExpressionNode Left,
    string Operator,
    ExpressionNode Right
) : ExpressionNode;

public sealed record UnaryOpNode(string Operator, ExpressionNode Operand) : ExpressionNode;

public sealed record BetweenNode(
    ExpressionNode Expression,
    ExpressionNode Low,
    ExpressionNode High
) : ExpressionNode;

public sealed record InNode(
    ExpressionNode Expression,
    InSource Source,
    bool Not = false,
    bool Global = false
) : ExpressionNode;

public abstract record InSource;

public sealed record InListSource(IReadOnlyList<ExpressionNode> Values) : InSource
{
    public bool Equals(InListSource? other) =>
        other is not null && Values.SequenceEqual(other.Values);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var v in Values) hash.Add(v);
        return hash.ToHashCode();
    }
}

public sealed record InSubquerySource(SelectQueryNode Query) : InSource;

public sealed record CaseNode(
    IReadOnlyList<WhenClauseNode> WhenClauses,
    ExpressionNode? Else = null
) : ExpressionNode
{
    public bool Equals(CaseNode? other) =>
        other is not null &&
        Equals(Else, other.Else) &&
        WhenClauses.SequenceEqual(other.WhenClauses);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var w in WhenClauses) hash.Add(w);
        hash.Add(Else);
        return hash.ToHashCode();
    }
}

public sealed record WhenClauseNode(ExpressionNode Condition, ExpressionNode Result);

public sealed record CastNode(ExpressionNode Expression, string TargetType) : ExpressionNode;

public sealed record RawExpressionNode(string Sql) : ExpressionNode;

// ── Window functions ──

public sealed record WindowFunctionNode(
    FunctionCallNode Function,
    WindowSpecNode WindowSpec) : ExpressionNode;

public sealed record WindowSpecNode(
    IReadOnlyList<ExpressionNode>? PartitionBy = null,
    IReadOnlyList<OrderByItemNode>? OrderBy = null,
    WindowFrameNode? Frame = null)
{
    public bool Equals(WindowSpecNode? other) =>
        other is not null &&
        Equals(Frame, other.Frame) &&
        SequenceEquals(PartitionBy, other.PartitionBy) &&
        SequenceEquals(OrderBy, other.OrderBy);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Frame);
        if (PartitionBy is not null)
            foreach (var p in PartitionBy) hash.Add(p);
        if (OrderBy is not null)
            foreach (var o in OrderBy) hash.Add(o);
        return hash.ToHashCode();
    }

    private static bool SequenceEquals<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b) =>
        (a is null && b is null) || (a is not null && b is not null && a.SequenceEqual(b));
}

public enum WindowFrameType { Rows, Range, Groups }

public enum WindowFrameBoundKind
{
    UnboundedPreceding, Preceding, CurrentRow, Following, UnboundedFollowing
}

public sealed record WindowFrameNode(
    WindowFrameType Type,
    WindowFrameBound Start,
    WindowFrameBound? End = null);

public sealed record WindowFrameBound(
    WindowFrameBoundKind Kind,
    ExpressionNode? Offset = null);

public sealed record ParameterNode(string Name, string ClickHouseType) : ExpressionNode;

public sealed record TupleNode(IReadOnlyList<ExpressionNode> Elements) : ExpressionNode
{
    public bool Equals(TupleNode? other) =>
        other is not null && Elements.SequenceEqual(other.Elements);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var e in Elements) hash.Add(e);
        return hash.ToHashCode();
    }
}

public sealed record ArrayNode(IReadOnlyList<ExpressionNode> Elements) : ExpressionNode
{
    public bool Equals(ArrayNode? other) =>
        other is not null && Elements.SequenceEqual(other.Elements);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var e in Elements) hash.Add(e);
        return hash.ToHashCode();
    }
}

public sealed record LambdaNode(IReadOnlyList<string> Parameters, ExpressionNode Body) : ExpressionNode
{
    public bool Equals(LambdaNode? other) =>
        other is not null &&
        Equals(Body, other.Body) &&
        Parameters.SequenceEqual(other.Parameters);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var p in Parameters) hash.Add(p);
        hash.Add(Body);
        return hash.ToHashCode();
    }
}
