using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Query;

public class FluentQueryBuilder
{
    private FromClauseNode? _from;
    private readonly List<SelectExpressionNode> _columns = [];
    private readonly List<JoinClauseNode> _joins = [];
    private ExpressionNode? _where;
    private ExpressionNode? _prewhere;
    private readonly List<ExpressionNode> _groupBy = [];
    private GroupByModifier _groupByModifier = GroupByModifier.None;
    private ExpressionNode? _having;
    private readonly List<OrderByItemNode> _orderBy = [];
    private LimitClauseNode? _limit;
    private LimitByClauseNode? _limitBy;
    private ArrayJoinClauseNode? _arrayJoin;
    private readonly List<SettingNode> _settings = [];
    private readonly List<CteNode> _ctes = [];
    private bool _distinct;
    private List<ExpressionNode>? _distinctOn;
    private readonly List<SetOperationClause> _setOperations = [];

    // ── Entry points ──

    public static FluentQueryBuilder From(string table)
    {
        var builder = new FluentQueryBuilder();
        builder._from = new FromClauseNode(new TableRefNode(null, table));
        return builder;
    }

    public static FluentQueryBuilder From(string database, string table)
    {
        var builder = new FluentQueryBuilder();
        builder._from = new FromClauseNode(new TableRefNode(database, table));
        return builder;
    }

    public static FluentQueryBuilder FromSubquery(FluentQueryBuilder subquery, string alias)
    {
        var builder = new FluentQueryBuilder();
        builder._from = new FromClauseNode(new SubqueryNode(subquery.Build(), alias));
        return builder;
    }

    public static FluentQueryBuilder FromTableFunction(string functionName, params string[] args)
    {
        var builder = new FluentQueryBuilder();
        var argNodes = args.Select(a => (ExpressionNode)new RawExpressionNode(a)).ToArray();
        builder._from = new FromClauseNode(new TableFunctionNode(functionName, argNodes));
        return builder;
    }

    // ── CTE ──

    public static FluentQueryBuilder With(string name, FluentQueryBuilder cteQuery)
    {
        var builder = new FluentQueryBuilder();
        builder._ctes.Add(new CteNode(name, cteQuery.Build()));
        return builder;
    }

    public FluentQueryBuilder AddCte(string name, FluentQueryBuilder cteQuery)
    {
        _ctes.Add(new CteNode(name, cteQuery.Build()));
        return this;
    }

    public FluentQueryBuilder SetFrom(string table)
    {
        _from = new FromClauseNode(new TableRefNode(null, table));
        return this;
    }

    public FluentQueryBuilder SetFrom(string database, string table)
    {
        _from = new FromClauseNode(new TableRefNode(database, table));
        return this;
    }

    // ── SELECT ──

    public FluentQueryBuilder Select(params string[] columns)
    {
        _columns.AddRange(columns.Select(ParseSelectColumn));
        return this;
    }

    public FluentQueryBuilder SelectDistinct(params string[] columns)
    {
        _distinct = true;
        _columns.AddRange(columns.Select(ParseSelectColumn));
        return this;
    }

    public FluentQueryBuilder SelectWindow(string function, Action<FluentWindowSpec> configure, string? alias = null)
    {
        var spec = new FluentWindowSpec();
        configure(spec);
        var funcNode = new FunctionCallNode(function, []);
        var windowNode = new WindowFunctionNode(funcNode, spec.Build());
        _columns.Add(new SelectExpressionNode(windowNode, alias));
        return this;
    }

    public FluentQueryBuilder SelectWindow(string function, IReadOnlyList<ExpressionNode> args, Action<FluentWindowSpec> configure, string? alias = null)
    {
        var spec = new FluentWindowSpec();
        configure(spec);
        var funcNode = new FunctionCallNode(function, args);
        var windowNode = new WindowFunctionNode(funcNode, spec.Build());
        _columns.Add(new SelectExpressionNode(windowNode, alias));
        return this;
    }

    public FluentQueryBuilder DistinctOn(params string[] columns)
    {
        _distinct = true;
        _distinctOn = columns.Select(c => (ExpressionNode)new RawExpressionNode(c)).ToList();
        return this;
    }

    // ── JOINs ──

    public FluentQueryBuilder Join(string table, string on) =>
        AddJoin(JoinType.Inner, table, on);

    public FluentQueryBuilder LeftJoin(string table, string on) =>
        AddJoin(JoinType.Left, table, on);

    public FluentQueryBuilder RightJoin(string table, string on) =>
        AddJoin(JoinType.Right, table, on);

    public FluentQueryBuilder FullJoin(string table, string on) =>
        AddJoin(JoinType.Full, table, on);

    public FluentQueryBuilder CrossJoin(string table) =>
        AddJoin(JoinType.Cross, table, null);

    public FluentQueryBuilder GlobalLeftJoin(string table, string on) =>
        AddJoin(JoinType.Left, table, on, global: true);

    public FluentQueryBuilder AnyLeftJoin(string table, string on) =>
        AddJoin(JoinType.AnyLeft, table, on);

    public FluentQueryBuilder AnyRightJoin(string table, string on) =>
        AddJoin(JoinType.AnyRight, table, on);

    public FluentQueryBuilder AsofLeftJoin(string table, string on) =>
        AddJoin(JoinType.AsofLeft, table, on);

    private FluentQueryBuilder AddJoin(JoinType type, string table, string? on, bool global = false)
    {
        _joins.Add(new JoinClauseNode(
            type,
            new TableRefNode(null, table),
            on is not null ? new RawExpressionNode(on) : null,
            Global: global));
        return this;
    }

    // ── ARRAY JOIN ──

    public FluentQueryBuilder ArrayJoin(params string[] expressions)
    {
        _arrayJoin = new ArrayJoinClauseNode(
            expressions.Select(e => (ExpressionNode)new RawExpressionNode(e)).ToArray());
        return this;
    }

    public FluentQueryBuilder LeftArrayJoin(params string[] expressions)
    {
        _arrayJoin = new ArrayJoinClauseNode(
            expressions.Select(e => (ExpressionNode)new RawExpressionNode(e)).ToArray(),
            Left: true);
        return this;
    }

    // ── Filtering ──

    public FluentQueryBuilder Where(string condition)
    {
        var expr = new RawExpressionNode(condition);
        _where = _where is null ? expr : new BinaryOpNode(_where, "AND", expr);
        return this;
    }

    public FluentQueryBuilder Prewhere(string condition)
    {
        var expr = new RawExpressionNode(condition);
        _prewhere = _prewhere is null ? expr : new BinaryOpNode(_prewhere, "AND", expr);
        return this;
    }

    // ── Grouping ──

    public FluentQueryBuilder GroupBy(params string[] columns)
    {
        _groupBy.AddRange(columns.Select(c => (ExpressionNode)new RawExpressionNode(c)));
        return this;
    }

    public FluentQueryBuilder GroupByWithRollup(params string[] columns)
    {
        GroupBy(columns);
        _groupByModifier = GroupByModifier.WithRollup;
        return this;
    }

    public FluentQueryBuilder GroupByWithCube(params string[] columns)
    {
        GroupBy(columns);
        _groupByModifier = GroupByModifier.WithCube;
        return this;
    }

    public FluentQueryBuilder WithTotals()
    {
        _groupByModifier = GroupByModifier.WithTotals;
        return this;
    }

    public FluentQueryBuilder Having(string condition)
    {
        _having = new RawExpressionNode(condition);
        return this;
    }

    // ── Ordering ──

    public FluentQueryBuilder OrderBy(string column, bool descending = false)
    {
        _orderBy.Add(new OrderByItemNode(new RawExpressionNode(column),
            descending ? SortDirection.Desc : SortDirection.Asc));
        return this;
    }

    public FluentQueryBuilder OrderByDesc(string column)
    {
        _orderBy.Add(new OrderByItemNode(new RawExpressionNode(column), SortDirection.Desc));
        return this;
    }

    public FluentQueryBuilder OrderByWithFill(string column, string? from = null, string? to = null, string? step = null)
    {
        var fill = new WithFillNode(
            from is not null ? new RawExpressionNode(from) : null,
            to is not null ? new RawExpressionNode(to) : null,
            step is not null ? new RawExpressionNode(step) : null);
        _orderBy.Add(new OrderByItemNode(new RawExpressionNode(column), WithFill: fill));
        return this;
    }

    // ── Limits ──

    public FluentQueryBuilder Limit(int count, int offset = 0)
    {
        _limit = offset > 0
            ? new LimitClauseNode(new LiteralNode(count, LiteralType.Integer), new LiteralNode(offset, LiteralType.Integer))
            : new LimitClauseNode(new LiteralNode(count, LiteralType.Integer));
        return this;
    }

    public FluentQueryBuilder LimitBy(int count, params string[] byColumns)
    {
        _limitBy = new LimitByClauseNode(
            new LiteralNode(count, LiteralType.Integer),
            byColumns.Select(c => (ExpressionNode)new RawExpressionNode(c)).ToArray());
        return this;
    }

    // ── ClickHouse-specific ──

    public FluentQueryBuilder Final()
    {
        if (_from is null)
            throw new InvalidOperationException("Cannot apply FINAL without a FROM clause.");
        _from = _from with { Final = true };
        return this;
    }

    public FluentQueryBuilder Sample(string sampleSize)
    {
        if (_from is null)
            throw new InvalidOperationException("Cannot apply SAMPLE without a FROM clause.");
        _from = _from with { Sample = new SampleClauseNode(new RawExpressionNode(sampleSize)) };
        return this;
    }

    public FluentQueryBuilder Sample(string sampleSize, string offset)
    {
        if (_from is null)
            throw new InvalidOperationException("Cannot apply SAMPLE without a FROM clause.");
        _from = _from with
        {
            Sample = new SampleClauseNode(
                new RawExpressionNode(sampleSize),
                new RawExpressionNode(offset))
        };
        return this;
    }

    public FluentQueryBuilder Setting(string key, string value)
    {
        _settings.Add(new SettingNode(key, value));
        return this;
    }

    // ── Set operations ──

    public FluentQueryBuilder UnionAll(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.UnionAll, other.Build()));
        return this;
    }

    public FluentQueryBuilder UnionDistinct(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.UnionDistinct, other.Build()));
        return this;
    }

    public FluentQueryBuilder IntersectAll(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.IntersectAll, other.Build()));
        return this;
    }

    public FluentQueryBuilder IntersectDistinct(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.IntersectDistinct, other.Build()));
        return this;
    }

    public FluentQueryBuilder ExceptAll(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.ExceptAll, other.Build()));
        return this;
    }

    public FluentQueryBuilder ExceptDistinct(FluentQueryBuilder other)
    {
        _setOperations.Add(new SetOperationClause(SetOperationKind.ExceptDistinct, other.Build()));
        return this;
    }

    // ── INSERT...SELECT ──

    public InsertSelectNode InsertInto(string table, params string[] columns)
    {
        return new InsertSelectNode(null, table, columns.Length > 0 ? columns : null, BuildNode());
    }

    public InsertSelectNode InsertIntoDb(string database, string table, params string[] columns)
    {
        return new InsertSelectNode(database, table, columns.Length > 0 ? columns : null, BuildNode());
    }

    // ── Build ──

    internal SqlNode BuildNode()
    {
        var select = Build();
        if (_setOperations.Count > 0)
            return new SetOperationQueryNode(select, _setOperations.ToList());
        return select;
    }

    internal SelectQueryNode Build()
    {
        return new SelectQueryNode(
            _columns.Count > 0 ? _columns : [new SelectExpressionNode(new StarNode())],
            _from,
            _joins.Count > 0 ? _joins : null,
            _prewhere,
            _where,
            _groupBy.Count > 0 ? _groupBy : null,
            _groupByModifier,
            _having,
            _orderBy.Count > 0 ? _orderBy : null,
            _limit,
            _limitBy,
            _arrayJoin,
            _settings.Count > 0 ? _settings : null,
            _ctes.Count > 0 ? _ctes : null,
            _distinct,
            _distinctOn);
    }

    public string ToSql()
    {
        var renderer = new ClickHouseSqlRenderer();
        return renderer.Render(BuildNode());
    }

    // ── Helpers ──

    private static SelectExpressionNode ParseSelectColumn(string column)
    {
        // Support "expr AS alias" syntax
        var asIndex = column.IndexOf(" AS ", StringComparison.OrdinalIgnoreCase);
        if (asIndex > 0)
        {
            var expr = column[..asIndex].Trim();
            var alias = column[(asIndex + 4)..].Trim();
            return new SelectExpressionNode(new RawExpressionNode(expr), alias);
        }
        return new SelectExpressionNode(new RawExpressionNode(column));
    }
}
