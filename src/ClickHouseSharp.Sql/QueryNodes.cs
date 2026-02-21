namespace ClickHouseSharp.Sql;

public sealed record SelectQueryNode(
    IReadOnlyList<SelectExpressionNode> Columns,
    FromClauseNode? From = null,
    IReadOnlyList<JoinClauseNode>? Joins = null,
    ExpressionNode? Prewhere = null,
    ExpressionNode? Where = null,
    IReadOnlyList<ExpressionNode>? GroupBy = null,
    GroupByModifier GroupByModifier = GroupByModifier.None,
    ExpressionNode? Having = null,
    IReadOnlyList<OrderByItemNode>? OrderBy = null,
    LimitClauseNode? Limit = null,
    LimitByClauseNode? LimitBy = null,
    ArrayJoinClauseNode? ArrayJoin = null,
    IReadOnlyList<SettingNode>? Settings = null,
    IReadOnlyList<CteNode>? Ctes = null,
    bool Distinct = false,
    IReadOnlyList<ExpressionNode>? DistinctOn = null
) : SqlNode;

public sealed record CteNode(string Name, SelectQueryNode Query);

public sealed record SelectExpressionNode(
    ExpressionNode Expression,
    string? Alias = null
);

public sealed record FromClauseNode(
    FromSourceNode Source,
    bool Final = false,
    SampleClauseNode? Sample = null
);

public abstract record FromSourceNode;

public sealed record TableRefNode(
    string? Database,
    string Table,
    string? Alias = null
) : FromSourceNode;

public sealed record SubqueryNode(
    SelectQueryNode Query,
    string? Alias = null
) : FromSourceNode;

public sealed record TableFunctionNode(
    string FunctionName,
    IReadOnlyList<ExpressionNode> Args,
    string? Alias = null
) : FromSourceNode
{
    public bool Equals(TableFunctionNode? other) =>
        other is not null &&
        FunctionName == other.FunctionName &&
        Alias == other.Alias &&
        Args.SequenceEqual(other.Args);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(FunctionName);
        hash.Add(Alias);
        foreach (var a in Args) hash.Add(a);
        return hash.ToHashCode();
    }
}

public sealed record JoinClauseNode(
    JoinType Type,
    FromSourceNode Source,
    ExpressionNode? On = null,
    IReadOnlyList<string>? Using = null,
    bool Global = false,
    bool Final = false
);

public enum JoinType
{
    Inner, Left, Right, Full, Cross,
    LeftOuter, RightOuter, FullOuter,
    AnyLeft, AnyRight, AnyInner,
    AllLeft, AllRight, AllInner,
    AsofLeft, AsofRight,
    LeftSemi, RightSemi, LeftAnti, RightAnti
}

public sealed record ArrayJoinClauseNode(
    IReadOnlyList<ExpressionNode> Expressions,
    bool Left = false
) : ExpressionNode
{
    public bool Equals(ArrayJoinClauseNode? other) =>
        other is not null &&
        Left == other.Left &&
        Expressions.SequenceEqual(other.Expressions);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Left);
        foreach (var e in Expressions) hash.Add(e);
        return hash.ToHashCode();
    }
}

public sealed record OrderByItemNode(
    ExpressionNode Expression,
    SortDirection Direction = SortDirection.Asc,
    NullsPosition? Nulls = null,
    WithFillNode? WithFill = null
);

public enum SortDirection { Asc, Desc }

public enum NullsPosition { First, Last }

public sealed record WithFillNode(
    ExpressionNode? From = null,
    ExpressionNode? To = null,
    ExpressionNode? Step = null
);

public sealed record LimitClauseNode(
    ExpressionNode Count,
    ExpressionNode? Offset = null
);

public sealed record LimitByClauseNode(
    ExpressionNode Count,
    IReadOnlyList<ExpressionNode> ByExpressions
)
{
    public bool Equals(LimitByClauseNode? other) =>
        other is not null &&
        Equals(Count, other.Count) &&
        ByExpressions.SequenceEqual(other.ByExpressions);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Count);
        foreach (var e in ByExpressions) hash.Add(e);
        return hash.ToHashCode();
    }
}

public sealed record SampleClauseNode(
    ExpressionNode SampleSize,
    ExpressionNode? Offset = null
);

public enum GroupByModifier
{
    None,
    WithRollup,
    WithCube,
    WithTotals
}

public sealed record SettingNode(string Key, string Value);

// ── Set operations (UNION ALL, INTERSECT, EXCEPT) ──

public enum SetOperationKind
{
    UnionAll, UnionDistinct,
    IntersectAll, IntersectDistinct,
    ExceptAll, ExceptDistinct
}

public sealed record SetOperationClause(SetOperationKind Kind, SelectQueryNode Query);

public sealed record SetOperationQueryNode(
    SelectQueryNode First,
    IReadOnlyList<SetOperationClause> Operations) : SqlNode
{
    public bool Equals(SetOperationQueryNode? other) =>
        other is not null &&
        Equals(First, other.First) &&
        Operations.SequenceEqual(other.Operations);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(First);
        foreach (var op in Operations) hash.Add(op);
        return hash.ToHashCode();
    }
}
