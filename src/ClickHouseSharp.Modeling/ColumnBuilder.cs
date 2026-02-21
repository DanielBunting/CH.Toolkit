using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

public class ColumnBuilder<T> where T : class
{
    private readonly TableBuilder<T> _tableBuilder;
    private readonly string _columnName;
    internal ClickHouseType? TypeOverride { get; private set; }
    internal bool IsNullable { get; private set; }
    internal ColumnDefault? DefaultValue { get; private set; }
    internal string? CodecValue { get; private set; }
    internal string? TtlExpressionValue { get; private set; }
    internal string? CommentValue { get; private set; }

    internal ColumnBuilder(TableBuilder<T> tableBuilder, string columnName)
    {
        _tableBuilder = tableBuilder;
        _columnName = columnName;
    }

    public TableBuilder<T> Table => _tableBuilder;

    public ColumnBuilder<T> AsType(ClickHouseType type) { TypeOverride = type; return this; }
    public ColumnBuilder<T> LowCardinalityString() { TypeOverride = new ChLowCardinality(new ChString()); return this; }
    public ColumnBuilder<T> FixedString(int n) { TypeOverride = new ChFixedString(n); return this; }
    public ColumnBuilder<T> Decimal(int precision, int scale) { TypeOverride = new ChDecimal(precision, scale); return this; }
    public ColumnBuilder<T> DateTime64(int precision, string? timezone = null) { TypeOverride = new ChDateTime64(precision, timezone); return this; }

    public ColumnBuilder<T> Enum8<TEnum>() where TEnum : struct, Enum
    {
        var members = Enum.GetValues<TEnum>()
            .Select(v => (v.ToString(), (sbyte)Convert.ToInt32(v)))
            .ToList();
        TypeOverride = new ChEnum8(members);
        return this;
    }

    public ColumnBuilder<T> Enum16<TEnum>() where TEnum : struct, Enum
    {
        var members = Enum.GetValues<TEnum>()
            .Select(v => (v.ToString(), (short)Convert.ToInt32(v)))
            .ToList();
        TypeOverride = new ChEnum16(members);
        return this;
    }

    public ColumnBuilder<T> SimpleAggregateFunction(string funcName, params ClickHouseType[] argTypes) { TypeOverride = new ChSimpleAggregateFunction(funcName, argTypes); return this; }
    public ColumnBuilder<T> AggregateFunction(string funcName, params ClickHouseType[] argTypes) { TypeOverride = new ChAggregateFunction(funcName, argTypes); return this; }

    public ColumnBuilder<T> Nullable() { IsNullable = true; return this; }
    public ColumnBuilder<T> Default(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Default, expression); return this; }
    public ColumnBuilder<T> Materialized(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Materialized, expression); return this; }
    public ColumnBuilder<T> Alias(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Alias, expression); return this; }
    public ColumnBuilder<T> Codec(string codec) { CodecValue = codec; return this; }
    public ColumnBuilder<T> Ttl(string expression) { TtlExpressionValue = expression; return this; }
    public ColumnBuilder<T> Comment(string comment) { CommentValue = comment; return this; }
}
