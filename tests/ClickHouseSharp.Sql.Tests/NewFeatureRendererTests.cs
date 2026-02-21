using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Sql.Tests;

public class NewFeatureRendererTests
{
    private readonly ClickHouseSqlRenderer _renderer = new();

    // ── Window Functions ──

    [Fact]
    public void WindowFunction_RowNumber_PartitionByOrderBy()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("row_number", []),
            new WindowSpecNode(
                PartitionBy: [new ColumnRefNode("user_id")],
                OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"), SortDirection.Desc)]));

        var sql = _renderer.RenderExpression(node);
        sql.Should().Be("row_number() OVER (PARTITION BY user_id ORDER BY created_at DESC)");
    }

    [Fact]
    public void WindowFunction_Rank_OrderByOnly()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("rank", []),
            new WindowSpecNode(
                OrderBy: [new OrderByItemNode(new ColumnRefNode("score"), SortDirection.Desc)]));

        var sql = _renderer.RenderExpression(node);
        sql.Should().Be("rank() OVER (ORDER BY score DESC)");
    }

    [Fact]
    public void WindowFunction_EmptyOver()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("row_number", []),
            new WindowSpecNode());

        var sql = _renderer.RenderExpression(node);
        sql.Should().Be("row_number() OVER ()");
    }

    [Fact]
    public void WindowFunction_WithFrame_RowsBetween()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("sum", [new ColumnRefNode("amount")]),
            new WindowSpecNode(
                PartitionBy: [new ColumnRefNode("user_id")],
                OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"))],
                Frame: new WindowFrameNode(
                    WindowFrameType.Rows,
                    new WindowFrameBound(WindowFrameBoundKind.UnboundedPreceding),
                    new WindowFrameBound(WindowFrameBoundKind.CurrentRow))));

        var sql = _renderer.RenderExpression(node);
        sql.Should().Contain("ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW");
    }

    [Fact]
    public void WindowFunction_WithFrame_RangePreceding()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("avg", [new ColumnRefNode("price")]),
            new WindowSpecNode(
                OrderBy: [new OrderByItemNode(new ColumnRefNode("dt"))],
                Frame: new WindowFrameNode(
                    WindowFrameType.Range,
                    new WindowFrameBound(WindowFrameBoundKind.Preceding, new LiteralNode(3, LiteralType.Integer)),
                    new WindowFrameBound(WindowFrameBoundKind.Following, new LiteralNode(1, LiteralType.Integer)))));

        var sql = _renderer.RenderExpression(node);
        sql.Should().Contain("RANGE BETWEEN 3 PRECEDING AND 1 FOLLOWING");
    }

    [Fact]
    public void WindowFunction_Lag_WithArgs()
    {
        var node = new WindowFunctionNode(
            new FunctionCallNode("lag", [new ColumnRefNode("value"), new LiteralNode(2, LiteralType.Integer)]),
            new WindowSpecNode(
                OrderBy: [new OrderByItemNode(new ColumnRefNode("ts"))]));

        var sql = _renderer.RenderExpression(node);
        sql.Should().Be("lag(value, 2) OVER (ORDER BY ts ASC)");
    }

    [Fact]
    public void WindowFunction_InSelectQuery()
    {
        var windowExpr = new WindowFunctionNode(
            new FunctionCallNode("row_number", []),
            new WindowSpecNode(
                PartitionBy: [new ColumnRefNode("user_id")],
                OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"), SortDirection.Desc)]));

        var query = new SelectQueryNode(
            Columns: [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(windowExpr, "rn")
            ],
            From: new FromClauseNode(new TableRefNode(null, "events")));

        var sql = _renderer.Render(query);
        sql.Should().Contain("row_number() OVER (PARTITION BY user_id ORDER BY created_at DESC) AS rn");
    }

    // ── Set Operations ──

    [Fact]
    public void SetOperation_UnionAll()
    {
        var first = new SelectQueryNode(
            [new SelectExpressionNode(new ColumnRefNode("id"))],
            new FromClauseNode(new TableRefNode(null, "table_a")));
        var second = new SelectQueryNode(
            [new SelectExpressionNode(new ColumnRefNode("id"))],
            new FromClauseNode(new TableRefNode(null, "table_b")));

        var node = new SetOperationQueryNode(first, [new SetOperationClause(SetOperationKind.UnionAll, second)]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("FROM table_a");
        sql.Should().Contain("UNION ALL");
        sql.Should().Contain("FROM table_b");
    }

    [Fact]
    public void SetOperation_UnionDistinct()
    {
        var first = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t1")));
        var second = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t2")));

        var node = new SetOperationQueryNode(first, [new SetOperationClause(SetOperationKind.UnionDistinct, second)]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("UNION DISTINCT");
    }

    [Fact]
    public void SetOperation_IntersectAll()
    {
        var first = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t1")));
        var second = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t2")));

        var node = new SetOperationQueryNode(first, [new SetOperationClause(SetOperationKind.IntersectAll, second)]);
        _renderer.Render(node).Should().Contain("INTERSECT ALL");
    }

    [Fact]
    public void SetOperation_ExceptDistinct()
    {
        var first = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t1")));
        var second = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "t2")));

        var node = new SetOperationQueryNode(first, [new SetOperationClause(SetOperationKind.ExceptDistinct, second)]);
        _renderer.Render(node).Should().Contain("EXCEPT DISTINCT");
    }

    [Fact]
    public void SetOperation_ChainedUnionAll()
    {
        var q1 = new SelectQueryNode([new SelectExpressionNode(new LiteralNode(1, LiteralType.Integer))]);
        var q2 = new SelectQueryNode([new SelectExpressionNode(new LiteralNode(2, LiteralType.Integer))]);
        var q3 = new SelectQueryNode([new SelectExpressionNode(new LiteralNode(3, LiteralType.Integer))]);

        var node = new SetOperationQueryNode(q1, [
            new SetOperationClause(SetOperationKind.UnionAll, q2),
            new SetOperationClause(SetOperationKind.UnionAll, q3)
        ]);

        var sql = _renderer.Render(node);
        var unionCount = sql.Split("UNION ALL").Length - 1;
        unionCount.Should().Be(2);
    }

    // ── INSERT...SELECT ──

    [Fact]
    public void InsertSelect_WithColumns()
    {
        var query = new SelectQueryNode(
            [new SelectExpressionNode(new ColumnRefNode("id")), new SelectExpressionNode(new ColumnRefNode("name"))],
            new FromClauseNode(new TableRefNode(null, "source")));

        var node = new InsertSelectNode(null, "target", ["id", "name"], query);
        var sql = _renderer.Render(node);

        sql.Should().Contain("INSERT INTO target (id, name)");
        sql.Should().Contain("FROM source");
    }

    [Fact]
    public void InsertSelect_WithoutColumns()
    {
        var query = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "source")));

        var node = new InsertSelectNode(null, "target", null, query);
        var sql = _renderer.Render(node);

        sql.Should().Contain("INSERT INTO target");
        sql.Should().NotContain("(");
        sql.Should().Contain("SELECT *");
    }

    [Fact]
    public void InsertSelect_WithDatabase()
    {
        var query = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "source")));

        var node = new InsertSelectNode("mydb", "target", null, query);
        var sql = _renderer.Render(node);

        sql.Should().Contain("INSERT INTO mydb.target");
    }

    [Fact]
    public void InsertSelect_WithSetOperation()
    {
        var q1 = new SelectQueryNode(
            [new SelectExpressionNode(new ColumnRefNode("id"))],
            new FromClauseNode(new TableRefNode(null, "t1")));
        var q2 = new SelectQueryNode(
            [new SelectExpressionNode(new ColumnRefNode("id"))],
            new FromClauseNode(new TableRefNode(null, "t2")));

        var setOp = new SetOperationQueryNode(q1, [new SetOperationClause(SetOperationKind.UnionAll, q2)]);
        var node = new InsertSelectNode(null, "target", ["id"], setOp);
        var sql = _renderer.Render(node);

        sql.Should().Contain("INSERT INTO target (id)");
        sql.Should().Contain("UNION ALL");
    }

    // ── Parameter Node ──

    [Fact]
    public void ParameterNode_RendersCorrectly()
    {
        var node = new ParameterNode("userId", "UInt64");
        _renderer.RenderExpression(node).Should().Be("{userId:UInt64}");
    }

    [Fact]
    public void ParameterNode_InWhereClause()
    {
        var query = new SelectQueryNode(
            [new SelectExpressionNode(new StarNode())],
            new FromClauseNode(new TableRefNode(null, "events")),
            Where: new BinaryOpNode(
                new ColumnRefNode("id"),
                "=",
                new ParameterNode("id", "Int64")));

        var sql = _renderer.Render(query);
        sql.Should().Contain("WHERE (id = {id:Int64})");
    }

    [Fact]
    public void ParameterNode_StringType()
    {
        var node = new ParameterNode("name", "String");
        _renderer.RenderExpression(node).Should().Be("{name:String}");
    }
}
