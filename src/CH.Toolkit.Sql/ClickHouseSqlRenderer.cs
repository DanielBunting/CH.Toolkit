using System.Text;

namespace CH.Toolkit.Sql;

public class ClickHouseSqlRenderer : SqlVisitor<string>
{
    private readonly ClickHouseRendererOptions _options;

    public ClickHouseSqlRenderer() : this(null) { }

    public ClickHouseSqlRenderer(ClickHouseRendererOptions? options)
    {
        _options = options ?? new ClickHouseRendererOptions();
    }

    public string Render(SqlNode node) => Visit(node);

    public string Render(IEnumerable<SqlNode> nodes) =>
        string.Join(";\n\n", nodes.Select(Visit));

    protected override string VisitCreateTable(CreateTableNode node)
    {
        var sb = new StringBuilder();
        sb.Append("CREATE TABLE ");
        if (_options.Idempotent || node.IfNotExists)
            sb.Append("IF NOT EXISTS ");
        sb.Append(QuotedName(node.Database, node.Table));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        sb.AppendLine();
        sb.AppendLine("(");

        var entries = new List<string>();

        foreach (var col in node.Columns)
            entries.Add($"    {RenderColumnDef(col)}");

        if (node.Indexes is { Count: > 0 })
        {
            foreach (var idx in node.Indexes)
                entries.Add($"    INDEX {idx.Name} {idx.Expression} TYPE {idx.Type} GRANULARITY {idx.Granularity}");
        }

        if (node.Projections is { Count: > 0 })
        {
            foreach (var proj in node.Projections)
                entries.Add($"    PROJECTION {proj.Name} ({proj.SelectQuery})");
        }

        sb.AppendLine(string.Join(",\n", entries));
        sb.AppendLine(")");

        sb.Append(RenderEngineClause(node.Engine));

        if (node.Comment is not null)
            sb.AppendLine($"COMMENT '{EscapeString(node.Comment)}'");

        return sb.ToString().TrimEnd();
    }

    protected override string VisitAlterTable(AlterTableNode node)
    {
        var sb = new StringBuilder();
        sb.Append($"ALTER TABLE {QuotedName(node.Database, node.Table)}");
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        sb.AppendLine();

        var actions = node.Actions.Select(RenderAlterAction).ToList();
        sb.Append(string.Join(",\n", actions.Select(a => $"    {a}")));

        return sb.ToString();
    }

    protected override string VisitDropTable(DropTableNode node)
    {
        var sb = new StringBuilder();
        sb.Append("DROP TABLE ");
        if (_options.Idempotent || node.IfExists)
            sb.Append("IF EXISTS ");
        sb.Append(QuotedName(node.Database, node.Table));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        return sb.ToString();
    }

    protected override string VisitRawSql(RawSqlNode node) => node.Sql;

    protected override string VisitColumnDef(ColumnDefNode node) => RenderColumnDef(node);

    private string RenderColumnDef(ColumnDefNode col)
    {
        var sb = new StringBuilder();
        sb.Append($"{QuoteIdentifier(col.Name)} {col.Type.ToSql()}");

        if (col.Default is not null)
        {
            var keyword = col.Default.Kind switch
            {
                ColumnDefaultKind.Default => "DEFAULT",
                ColumnDefaultKind.Materialized => "MATERIALIZED",
                ColumnDefaultKind.Alias => "ALIAS",
                ColumnDefaultKind.Ephemeral => "EPHEMERAL",
                _ => throw new NotSupportedException($"Unknown default kind: {col.Default.Kind}")
            };
            sb.Append($" {keyword} {col.Default.Expression}");
        }

        if (col.Comment is not null)
            sb.Append($" COMMENT '{EscapeString(col.Comment)}'");

        if (col.Codec is not null)
            sb.Append($" CODEC({col.Codec})");

        if (col.TtlExpression is not null)
            sb.Append($" TTL {col.TtlExpression}");

        return sb.ToString();
    }

    private string RenderAlterAction(AlterAction action)
    {
        // For ADD/DROP actions, idempotent mode injects "IF [NOT] EXISTS" after the verb.
        // State-convergent actions (MODIFY COLUMN/ORDER BY/TTL/SETTING/RESET SETTING/COMMENT)
        // re-run safely without an IF clause and don't get one. RENAME COLUMN has no IF form
        // in ClickHouse SQL — the stepwise runner relies on the per-step record to skip it.
        var ifNotExists = _options.Idempotent ? "IF NOT EXISTS " : "";
        var ifExists = _options.Idempotent ? "IF EXISTS " : "";

        return action switch
        {
            AddColumnAction a => RenderAddColumn(a, ifNotExists),
            DropColumnAction a => $"DROP COLUMN {ifExists}{QuoteIdentifier(a.ColumnName)}",
            ModifyColumnAction a => $"MODIFY COLUMN {RenderColumnDef(a.Column)}",
            RenameColumnAction a => $"RENAME COLUMN {QuoteIdentifier(a.OldName)} TO {QuoteIdentifier(a.NewName)}",
            ModifyOrderByAction a => $"MODIFY ORDER BY ({string.Join(", ", a.OrderBy)})",
            ModifyTtlAction a => $"MODIFY TTL {string.Join(", ", a.Ttl.Select(RenderTtl))}",
            AddIndexAction a => $"ADD INDEX {ifNotExists}{a.Index.Name} {a.Index.Expression} TYPE {a.Index.Type} GRANULARITY {a.Index.Granularity}",
            DropIndexAction a => $"DROP INDEX {ifExists}{a.IndexName}",
            AddProjectionAction a => $"ADD PROJECTION {ifNotExists}{a.Projection.Name} ({a.Projection.SelectQuery})",
            DropProjectionAction a => $"DROP PROJECTION {ifExists}{a.ProjectionName}",
            ModifySettingAction a => $"MODIFY SETTING {a.Key} = {a.Value}",
            ResetSettingAction a => $"RESET SETTING {a.Key}",
            CommentColumnAction a => $"COMMENT COLUMN {QuoteIdentifier(a.ColumnName)} '{EscapeString(a.Comment)}'",
            CommentTableAction a => $"MODIFY COMMENT '{EscapeString(a.Comment)}'",
            _ => throw new NotSupportedException($"Unknown alter action: {action.GetType().Name}")
        };
    }

    private string RenderAddColumn(AddColumnAction a, string ifNotExists)
    {
        var sb = new StringBuilder();
        sb.Append($"ADD COLUMN {ifNotExists}{RenderColumnDef(a.Column)}");
        if (a.After is not null)
            sb.Append($" AFTER {QuoteIdentifier(a.After)}");
        return sb.ToString();
    }

    private string RenderEngineClause(EngineClause engine)
    {
        var sb = new StringBuilder();
        sb.Append($"ENGINE = {engine.EngineName}(");
        if (engine.EngineArgs is { Count: > 0 })
            sb.Append(string.Join(", ", engine.EngineArgs));
        sb.AppendLine(")");

        if (engine.OrderBy is { Count: > 0 })
            sb.AppendLine($"ORDER BY ({string.Join(", ", engine.OrderBy)})");

        if (engine.PartitionBy is { Count: > 0 })
            sb.AppendLine($"PARTITION BY ({string.Join(", ", engine.PartitionBy)})");

        if (engine.PrimaryKey is not null)
            sb.AppendLine($"PRIMARY KEY {engine.PrimaryKey}");

        if (engine.SampleBy is not null)
            sb.AppendLine($"SAMPLE BY {engine.SampleBy}");

        if (engine.Ttl is { Count: > 0 })
            sb.AppendLine($"TTL {string.Join(", ", engine.Ttl.Select(RenderTtl))}");

        if (engine.Settings is { Count: > 0 })
            sb.AppendLine($"SETTINGS {string.Join(", ", engine.Settings)}");

        return sb.ToString();
    }

    private static string RenderTtl(TtlClause ttl) =>
        ttl.Action is not null ? $"{ttl.Expression} {ttl.Action}" : ttl.Expression;

    private static string QuotedName(string database, string table) =>
        $"{QuoteIdentifier(database)}.{QuoteIdentifier(table)}";

    private static string QuoteIdentifier(string name) =>
        IdentifierQuoter.Quote(name);

    private static string EscapeString(string s) =>
        s.Replace("\\", "\\\\").Replace("'", "\\'");

    protected override string VisitCreateMaterializedView(CreateMaterializedViewNode node)
    {
        var sb = new StringBuilder();
        sb.Append("CREATE MATERIALIZED VIEW ");
        if (_options.Idempotent || node.IfNotExists) sb.Append("IF NOT EXISTS ");
        sb.Append(QuotedName(node.Database, node.ViewName));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");

        if (node.TargetTable is not null)
            sb.Append($" TO {node.TargetTable}");

        if (node.Columns is { Count: > 0 })
        {
            sb.AppendLine();
            sb.AppendLine("(");
            sb.AppendLine(string.Join(",\n", node.Columns.Select(c => $"    {RenderColumnDef(c)}")));
            sb.AppendLine(")");
        }

        if (node.Engine is not null)
        {
            sb.AppendLine();
            sb.Append(RenderEngineClause(node.Engine));
        }

        if (node.Populate) sb.Append("POPULATE ");

        if (node.Comment is not null)
            sb.AppendLine($"COMMENT '{EscapeString(node.Comment)}'");

        sb.AppendLine();
        sb.Append($"AS {node.SelectQuery}");

        return sb.ToString().TrimEnd();
    }

    protected override string VisitDropMaterializedView(DropMaterializedViewNode node)
    {
        var sb = new StringBuilder();
        sb.Append("DROP VIEW ");
        if (_options.Idempotent || node.IfExists) sb.Append("IF EXISTS ");
        sb.Append(QuotedName(node.Database, node.ViewName));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        return sb.ToString();
    }

    protected override string VisitAlterMaterializedViewQuery(AlterMaterializedViewQueryNode node)
    {
        var sb = new StringBuilder();
        sb.Append($"ALTER TABLE {QuotedName(node.Database, node.ViewName)}");
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        sb.Append($" MODIFY QUERY {node.NewSelectQuery}");
        return sb.ToString();
    }

    protected override string VisitCreateDictionary(CreateDictionaryNode node)
    {
        var sb = new StringBuilder();
        sb.Append("CREATE ");
        if (node.OrReplace)
            sb.Append("OR REPLACE ");
        sb.Append("DICTIONARY ");
        if (_options.Idempotent || node.IfNotExists)
            sb.Append("IF NOT EXISTS ");
        sb.Append(QuotedName(node.Database, node.DictionaryName));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        sb.AppendLine();
        sb.AppendLine("(");

        var entries = new List<string>();

        // Primary key columns
        foreach (var key in node.PrimaryKeys)
            entries.Add($"    {QuoteIdentifier(key)} String");

        // Attributes
        foreach (var attr in node.Attributes)
        {
            var attrSb = new StringBuilder();
            attrSb.Append($"    {QuoteIdentifier(attr.Name)} {attr.TypeSql}");
            if (attr.DefaultExpression is not null)
                attrSb.Append($" DEFAULT {attr.DefaultExpression}");
            if (attr.IsInjective)
                attrSb.Append(" INJECTIVE");
            if (attr.IsHierarchical)
                attrSb.Append(" HIERARCHICAL");
            entries.Add(attrSb.ToString());
        }

        sb.AppendLine(string.Join(",\n", entries));
        sb.AppendLine(")");

        sb.AppendLine($"PRIMARY KEY {string.Join(", ", node.PrimaryKeys.Select(QuoteIdentifier))}");

        // Source
        sb.Append(RenderDictionarySource(node.SourceType, node.SourceSettings));

        // Lifetime
        sb.AppendLine($"LIFETIME(MIN {node.LifetimeMin} MAX {node.LifetimeMax})");

        // Layout
        sb.Append(RenderDictionaryLayout(node.LayoutType, node.LayoutParameters));

        if (node.Comment is not null)
            sb.AppendLine($"COMMENT '{EscapeString(node.Comment)}'");

        return sb.ToString().TrimEnd();
    }

    protected override string VisitDropDictionary(DropDictionaryNode node)
    {
        var sb = new StringBuilder();
        sb.Append("DROP DICTIONARY ");
        if (_options.Idempotent || node.IfExists)
            sb.Append("IF EXISTS ");
        sb.Append(QuotedName(node.Database, node.DictionaryName));
        if (node.OnCluster is not null)
            sb.Append($" ON CLUSTER '{node.OnCluster}'");
        return sb.ToString();
    }

    private static string RenderDictionarySource(string sourceType, IReadOnlyDictionary<string, string> settings)
    {
        var sb = new StringBuilder();
        sb.Append($"SOURCE({sourceType.ToUpperInvariant()}(");
        var pairs = settings.Select(kv => $"{kv.Key.ToUpperInvariant()} '{kv.Value}'");
        sb.Append(string.Join(" ", pairs));
        sb.AppendLine("))");
        return sb.ToString();
    }

    private static string RenderDictionaryLayout(string layoutType, IReadOnlyDictionary<string, string>? parameters)
    {
        var sb = new StringBuilder();
        sb.Append($"LAYOUT({layoutType.ToUpperInvariant()}(");
        if (parameters is { Count: > 0 })
        {
            var pairs = parameters.Select(kv => $"{kv.Key.ToUpperInvariant()} {kv.Value}");
            sb.Append(string.Join(" ", pairs));
        }
        sb.AppendLine("))");
        return sb.ToString();
    }

    // ── SELECT query rendering ──

    protected override string VisitSelectQuery(SelectQueryNode node) => RenderSelectQuery(node);

    protected override string VisitSetOperationQuery(SetOperationQueryNode node)
    {
        var sb = new StringBuilder();
        sb.Append(RenderSelectQuery(node.First));
        foreach (var op in node.Operations)
        {
            sb.AppendLine();
            sb.Append(op.Kind switch
            {
                SetOperationKind.UnionAll => "UNION ALL",
                SetOperationKind.UnionDistinct => "UNION DISTINCT",
                SetOperationKind.IntersectAll => "INTERSECT ALL",
                SetOperationKind.IntersectDistinct => "INTERSECT DISTINCT",
                SetOperationKind.ExceptAll => "EXCEPT ALL",
                SetOperationKind.ExceptDistinct => "EXCEPT DISTINCT",
                _ => throw new NotSupportedException($"Unknown set operation: {op.Kind}")
            });
            sb.AppendLine();
            sb.Append(RenderSelectQuery(op.Query));
        }
        return sb.ToString();
    }

    protected override string VisitInsertSelect(InsertSelectNode node)
    {
        var sb = new StringBuilder();
        sb.Append("INSERT INTO ");
        sb.Append(node.Database is not null ? QuotedName(node.Database, node.Table) : QuoteIdentifier(node.Table));
        if (node.Columns is { Count: > 0 })
            sb.Append($" ({string.Join(", ", node.Columns.Select(QuoteIdentifier))})");
        sb.AppendLine();
        sb.Append(Visit(node.Query));
        return sb.ToString();
    }

    private string RenderSelectQuery(SelectQueryNode node)
    {
        var sb = new StringBuilder();

        // WITH (CTEs)
        if (node.Ctes is { Count: > 0 })
        {
            sb.Append("WITH ");
            sb.AppendLine(string.Join(",\n     ",
                node.Ctes.Select(cte => $"{QuoteIdentifier(cte.Name)} AS ({RenderSelectQuery(cte.Query)})")));
        }

        // SELECT [DISTINCT [ON (cols)]]
        sb.Append("SELECT ");
        if (node.Distinct)
        {
            sb.Append("DISTINCT ");
            if (node.DistinctOn is { Count: > 0 })
                sb.Append($"ON ({string.Join(", ", node.DistinctOn.Select(RenderExpression))}) ");
        }
        sb.AppendLine(string.Join(", ", node.Columns.Select(RenderSelectExpression)));

        // FROM source [FINAL] [SAMPLE n [OFFSET m]]
        if (node.From is not null)
        {
            sb.Append($"FROM {RenderFromSource(node.From.Source)}");
            if (node.From.Final)
                sb.Append(" FINAL");
            if (node.From.Sample is not null)
            {
                sb.Append($" SAMPLE {RenderExpression(node.From.Sample.SampleSize)}");
                if (node.From.Sample.Offset is not null)
                    sb.Append($" OFFSET {RenderExpression(node.From.Sample.Offset)}");
            }
            sb.AppendLine();
        }

        // ARRAY JOIN (after FROM, before WHERE)
        if (node.ArrayJoin is not null)
        {
            var keyword = node.ArrayJoin.Left ? "LEFT ARRAY JOIN" : "ARRAY JOIN";
            sb.AppendLine($"{keyword} {string.Join(", ", node.ArrayJoin.Expressions.Select(RenderExpression))}");
        }

        // JOINs
        if (node.Joins is { Count: > 0 })
        {
            foreach (var join in node.Joins)
                sb.AppendLine(RenderJoin(join));
        }

        // PREWHERE (ClickHouse-specific, before WHERE)
        if (node.Prewhere is not null)
            sb.AppendLine($"PREWHERE {RenderExpression(node.Prewhere)}");

        // WHERE
        if (node.Where is not null)
            sb.AppendLine($"WHERE {RenderExpression(node.Where)}");

        // GROUP BY [WITH TOTALS|ROLLUP|CUBE]
        if (node.GroupBy is { Count: > 0 })
        {
            sb.Append($"GROUP BY {string.Join(", ", node.GroupBy.Select(RenderExpression))}");
            sb.Append(node.GroupByModifier switch
            {
                GroupByModifier.WithTotals => " WITH TOTALS",
                GroupByModifier.WithRollup => " WITH ROLLUP",
                GroupByModifier.WithCube => " WITH CUBE",
                _ => ""
            });
            sb.AppendLine();
        }

        // HAVING
        if (node.Having is not null)
            sb.AppendLine($"HAVING {RenderExpression(node.Having)}");

        // ORDER BY [WITH FILL]
        if (node.OrderBy is { Count: > 0 })
            sb.AppendLine($"ORDER BY {string.Join(", ", node.OrderBy.Select(RenderOrderByItem))}");

        // LIMIT n [OFFSET m]
        if (node.Limit is not null)
        {
            sb.Append($"LIMIT {RenderExpression(node.Limit.Count)}");
            if (node.Limit.Offset is not null)
                sb.Append($" OFFSET {RenderExpression(node.Limit.Offset)}");
            sb.AppendLine();
        }

        // LIMIT n BY cols (ClickHouse-specific)
        if (node.LimitBy is not null)
            sb.AppendLine($"LIMIT {RenderExpression(node.LimitBy.Count)} BY {string.Join(", ", node.LimitBy.ByExpressions.Select(RenderExpression))}");

        // SETTINGS
        if (node.Settings is { Count: > 0 })
            sb.AppendLine($"SETTINGS {string.Join(", ", node.Settings.Select(s => $"{s.Key} = {s.Value}"))}");

        return sb.ToString().TrimEnd();
    }

    private string RenderSelectExpression(SelectExpressionNode node)
    {
        var expr = RenderExpression(node.Expression);
        return node.Alias is not null ? $"{expr} AS {QuoteIdentifier(node.Alias)}" : expr;
    }

    private string RenderFromSource(FromSourceNode source) => source switch
    {
        TableRefNode t => RenderTableRef(t),
        SubqueryNode s => $"({RenderSelectQuery(s.Query)}){(s.Alias is not null ? $" AS {QuoteIdentifier(s.Alias)}" : "")}",
        TableFunctionNode f => $"{f.FunctionName}({string.Join(", ", f.Args.Select(RenderExpression))}){(f.Alias is not null ? $" AS {QuoteIdentifier(f.Alias)}" : "")}",
        _ => throw new NotSupportedException($"Unknown from source: {source.GetType().Name}")
    };

    private string RenderTableRef(TableRefNode t)
    {
        var name = t.Database is not null ? QuotedName(t.Database, t.Table) : QuoteIdentifier(t.Table);
        return t.Alias is not null ? $"{name} AS {QuoteIdentifier(t.Alias)}" : name;
    }

    private string RenderJoin(JoinClauseNode join)
    {
        var sb = new StringBuilder();
        if (join.Global)
            sb.Append("GLOBAL ");

        sb.Append(join.Type switch
        {
            JoinType.Inner => "INNER JOIN",
            JoinType.Left or JoinType.LeftOuter => "LEFT JOIN",
            JoinType.Right or JoinType.RightOuter => "RIGHT JOIN",
            JoinType.Full or JoinType.FullOuter => "FULL JOIN",
            JoinType.Cross => "CROSS JOIN",
            JoinType.AnyLeft => "ANY LEFT JOIN",
            JoinType.AnyRight => "ANY RIGHT JOIN",
            JoinType.AnyInner => "ANY INNER JOIN",
            JoinType.AllLeft => "ALL LEFT JOIN",
            JoinType.AllRight => "ALL RIGHT JOIN",
            JoinType.AllInner => "ALL INNER JOIN",
            JoinType.AsofLeft => "ASOF LEFT JOIN",
            JoinType.AsofRight => "ASOF RIGHT JOIN",
            JoinType.LeftSemi => "LEFT SEMI JOIN",
            JoinType.RightSemi => "RIGHT SEMI JOIN",
            JoinType.LeftAnti => "LEFT ANTI JOIN",
            JoinType.RightAnti => "RIGHT ANTI JOIN",
            _ => throw new NotSupportedException($"Unknown join type: {join.Type}")
        });

        sb.Append($" {RenderFromSource(join.Source)}");

        if (join.Final)
            sb.Append(" FINAL");

        if (join.On is not null)
            sb.Append($" ON {RenderExpression(join.On)}");
        else if (join.Using is { Count: > 0 })
            sb.Append($" USING ({string.Join(", ", join.Using.Select(QuoteIdentifier))})");

        return sb.ToString();
    }

    private string RenderOrderByItem(OrderByItemNode item)
    {
        var sb = new StringBuilder();
        sb.Append(RenderExpression(item.Expression));
        sb.Append(item.Direction == SortDirection.Desc ? " DESC" : " ASC");

        if (item.Nulls is not null)
            sb.Append(item.Nulls == NullsPosition.First ? " NULLS FIRST" : " NULLS LAST");

        if (item.WithFill is not null)
        {
            sb.Append(" WITH FILL");
            if (item.WithFill.From is not null)
                sb.Append($" FROM {RenderExpression(item.WithFill.From)}");
            if (item.WithFill.To is not null)
                sb.Append($" TO {RenderExpression(item.WithFill.To)}");
            if (item.WithFill.Step is not null)
                sb.Append($" STEP {RenderExpression(item.WithFill.Step)}");
        }

        return sb.ToString();
    }

    // ── Expression rendering ──

    internal string RenderExpression(ExpressionNode expr) => expr switch
    {
        ColumnRefNode c => c.Table is not null
            ? $"{QuoteIdentifier(c.Table)}.{QuoteIdentifier(c.Column)}"
            : QuoteIdentifier(c.Column),
        StarNode s => s.Table is not null ? $"{QuoteIdentifier(s.Table)}.*" : "*",
        LiteralNode l => RenderLiteral(l),
        FunctionCallNode f => RenderFunctionCall(f),
        BinaryOpNode b => $"({RenderExpression(b.Left)} {b.Operator} {RenderExpression(b.Right)})",
        UnaryOpNode u => $"{u.Operator} ({RenderExpression(u.Operand)})",
        BetweenNode b => $"{RenderExpression(b.Expression)} BETWEEN {RenderExpression(b.Low)} AND {RenderExpression(b.High)}",
        InNode i => RenderIn(i),
        CaseNode c => RenderCase(c),
        CastNode c => $"CAST({RenderExpression(c.Expression)} AS {c.TargetType})",
        RawExpressionNode r => r.Sql,
        ParameterNode p => $"{{{p.Name}:{p.ClickHouseType}}}",
        TupleNode t => $"({string.Join(", ", t.Elements.Select(RenderExpression))})",
        ArrayNode a => $"[{string.Join(", ", a.Elements.Select(RenderExpression))}]",
        WindowFunctionNode w => RenderWindowFunction(w),
        LambdaNode l => $"{string.Join(", ", l.Parameters)} -> {RenderExpression(l.Body)}",
        ArrayJoinClauseNode => throw new NotSupportedException("ArrayJoinClauseNode should not be rendered as expression"),
        _ => throw new NotSupportedException($"Unknown expression node: {expr.GetType().Name}")
    };

    private string RenderLiteral(LiteralNode lit) => lit.Type switch
    {
        LiteralType.Null => "NULL",
        LiteralType.Boolean => lit.Value is true ? "1" : "0",
        LiteralType.Integer => lit.Value?.ToString() ?? "0",
        LiteralType.Float => ((IFormattable)lit.Value!).ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        LiteralType.String => $"'{EscapeString(lit.Value?.ToString() ?? "")}'",
        _ => throw new NotSupportedException($"Unknown literal type: {lit.Type}")
    };

    private string RenderWindowFunction(WindowFunctionNode window)
    {
        var sb = new StringBuilder();
        sb.Append(RenderFunctionCall(window.Function));
        sb.Append(" OVER (");
        sb.Append(RenderWindowSpec(window.WindowSpec));
        sb.Append(')');
        return sb.ToString();
    }

    private string RenderWindowSpec(WindowSpecNode spec)
    {
        var parts = new List<string>();

        if (spec.PartitionBy is { Count: > 0 })
            parts.Add($"PARTITION BY {string.Join(", ", spec.PartitionBy.Select(RenderExpression))}");

        if (spec.OrderBy is { Count: > 0 })
            parts.Add($"ORDER BY {string.Join(", ", spec.OrderBy.Select(RenderOrderByItem))}");

        if (spec.Frame is not null)
            parts.Add(RenderWindowFrame(spec.Frame));

        return string.Join(" ", parts);
    }

    private string RenderWindowFrame(WindowFrameNode frame)
    {
        var type = frame.Type switch
        {
            WindowFrameType.Rows => "ROWS",
            WindowFrameType.Range => "RANGE",
            WindowFrameType.Groups => "GROUPS",
            _ => throw new NotSupportedException($"Unknown frame type: {frame.Type}")
        };

        if (frame.End is not null)
            return $"{type} BETWEEN {RenderFrameBound(frame.Start)} AND {RenderFrameBound(frame.End)}";
        return $"{type} {RenderFrameBound(frame.Start)}";
    }

    private string RenderFrameBound(WindowFrameBound bound) => bound.Kind switch
    {
        WindowFrameBoundKind.UnboundedPreceding => "UNBOUNDED PRECEDING",
        WindowFrameBoundKind.Preceding => $"{RenderExpression(bound.Offset!)} PRECEDING",
        WindowFrameBoundKind.CurrentRow => "CURRENT ROW",
        WindowFrameBoundKind.Following => $"{RenderExpression(bound.Offset!)} FOLLOWING",
        WindowFrameBoundKind.UnboundedFollowing => "UNBOUNDED FOLLOWING",
        _ => throw new NotSupportedException($"Unknown frame bound: {bound.Kind}")
    };

    private string RenderFunctionCall(FunctionCallNode func)
    {
        var sb = new StringBuilder();
        sb.Append(func.FunctionName);
        sb.Append('(');
        if (func.Distinct)
            sb.Append("DISTINCT ");
        sb.Append(string.Join(", ", func.Arguments.Select(RenderExpression)));
        sb.Append(')');
        return sb.ToString();
    }

    private string RenderIn(InNode inNode)
    {
        var prefix = inNode.Global ? "GLOBAL " : "";
        var notKeyword = inNode.Not ? "NOT " : "";
        var source = inNode.Source switch
        {
            InListSource list => $"({string.Join(", ", list.Values.Select(RenderExpression))})",
            InSubquerySource subq => $"({RenderSelectQuery(subq.Query)})",
            _ => throw new NotSupportedException($"Unknown IN source: {inNode.Source.GetType().Name}")
        };
        return $"{RenderExpression(inNode.Expression)} {prefix}{notKeyword}IN {source}";
    }

    private string RenderCase(CaseNode caseNode)
    {
        var sb = new StringBuilder();
        sb.Append("CASE");
        foreach (var when in caseNode.WhenClauses)
            sb.Append($" WHEN {RenderExpression(when.Condition)} THEN {RenderExpression(when.Result)}");
        if (caseNode.Else is not null)
            sb.Append($" ELSE {RenderExpression(caseNode.Else)}");
        sb.Append(" END");
        return sb.ToString();
    }
}
