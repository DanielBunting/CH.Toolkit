using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Query;

public class FluentWindowSpec
{
    private readonly List<ExpressionNode> _partitionBy = [];
    private readonly List<OrderByItemNode> _orderBy = [];
    private WindowFrameNode? _frame;

    public FluentWindowSpec PartitionBy(string column)
    {
        _partitionBy.Add(new RawExpressionNode(column));
        return this;
    }

    public FluentWindowSpec OrderBy(string column)
    {
        _orderBy.Add(new OrderByItemNode(new RawExpressionNode(column), SortDirection.Asc));
        return this;
    }

    public FluentWindowSpec OrderByDesc(string column)
    {
        _orderBy.Add(new OrderByItemNode(new RawExpressionNode(column), SortDirection.Desc));
        return this;
    }

    public FluentWindowSpec RowsBetween(WindowFrameBound start, WindowFrameBound end)
    {
        _frame = new WindowFrameNode(WindowFrameType.Rows, start, end);
        return this;
    }

    public FluentWindowSpec RangeBetween(WindowFrameBound start, WindowFrameBound end)
    {
        _frame = new WindowFrameNode(WindowFrameType.Range, start, end);
        return this;
    }

    internal WindowSpecNode Build() => new(
        _partitionBy.Count > 0 ? _partitionBy : null,
        _orderBy.Count > 0 ? _orderBy : null,
        _frame);
}

public static class FrameBounds
{
    public static WindowFrameBound UnboundedPreceding() =>
        new(WindowFrameBoundKind.UnboundedPreceding);

    public static WindowFrameBound Preceding(int offset) =>
        new(WindowFrameBoundKind.Preceding, new LiteralNode(offset, LiteralType.Integer));

    public static WindowFrameBound CurrentRow() =>
        new(WindowFrameBoundKind.CurrentRow);

    public static WindowFrameBound Following(int offset) =>
        new(WindowFrameBoundKind.Following, new LiteralNode(offset, LiteralType.Integer));

    public static WindowFrameBound UnboundedFollowing() =>
        new(WindowFrameBoundKind.UnboundedFollowing);
}
