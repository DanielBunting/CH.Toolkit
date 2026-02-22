using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

/// <summary>
/// Fluent builder for overriding column type, default, codec, TTL, and other options.
/// </summary>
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

    /// <summary>Returns to the parent <see cref="TableBuilder{T}"/> for continued table configuration.</summary>
    public TableBuilder<T> Table => _tableBuilder;

    /// <summary>Overrides the inferred ClickHouse type for this column.</summary>
    /// <param name="type">The ClickHouse type to use.</param>
    public ColumnBuilder<T> AsType(ClickHouseType type) { TypeOverride = type; return this; }
    /// <summary>Sets the column type to LowCardinality(String).</summary>
    public ColumnBuilder<T> LowCardinalityString() { TypeOverride = new ChLowCardinality(new ChString()); return this; }
    /// <summary>Sets the column type to FixedString(n).</summary>
    /// <param name="n">The fixed string length.</param>
    public ColumnBuilder<T> FixedString(int n) { TypeOverride = new ChFixedString(n); return this; }
    /// <summary>Sets the column type to Decimal(precision, scale).</summary>
    /// <param name="precision">The decimal precision.</param>
    /// <param name="scale">The decimal scale.</param>
    public ColumnBuilder<T> Decimal(int precision, int scale) { TypeOverride = new ChDecimal(precision, scale); return this; }
    /// <summary>Sets the column type to DateTime64 with the specified precision and optional timezone.</summary>
    /// <param name="precision">The sub-second precision (0-18).</param>
    /// <param name="timezone">Optional timezone name.</param>
    public ColumnBuilder<T> DateTime64(int precision, string? timezone = null) { TypeOverride = new ChDateTime64(precision, timezone); return this; }

    /// <summary>Sets the column type to Enum8 derived from the specified enum type.</summary>
    public ColumnBuilder<T> Enum8<TEnum>() where TEnum : struct, Enum
    {
        var members = Enum.GetValues<TEnum>()
            .Select(v => (v.ToString(), (sbyte)Convert.ToInt32(v)))
            .ToList();
        TypeOverride = new ChEnum8(members);
        return this;
    }

    /// <summary>Sets the column type to Enum16 derived from the specified enum type.</summary>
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

    /// <summary>Wraps the column type in Nullable.</summary>
    public ColumnBuilder<T> Nullable() { IsNullable = true; return this; }
    /// <summary>Sets a DEFAULT expression for the column.</summary>
    /// <param name="expression">The default expression.</param>
    public ColumnBuilder<T> Default(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Default, expression); return this; }
    /// <summary>Sets a MATERIALIZED expression for the column.</summary>
    /// <param name="expression">The materialized expression.</param>
    public ColumnBuilder<T> Materialized(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Materialized, expression); return this; }
    /// <summary>Sets an ALIAS expression for the column.</summary>
    /// <param name="expression">The alias expression.</param>
    public ColumnBuilder<T> Alias(string expression) { DefaultValue = new ColumnDefault(ColumnDefaultKind.Alias, expression); return this; }
    /// <summary>Sets the compression codec for the column.</summary>
    /// <param name="codec">The codec specification (e.g. LZ4, ZSTD).</param>
    public ColumnBuilder<T> Codec(string codec) { CodecValue = codec; return this; }
    /// <summary>Sets a column-level TTL expression.</summary>
    /// <param name="expression">The TTL expression.</param>
    public ColumnBuilder<T> Ttl(string expression) { TtlExpressionValue = expression; return this; }
    /// <summary>Sets the column comment.</summary>
    /// <param name="comment">The comment text.</param>
    public ColumnBuilder<T> Comment(string comment) { CommentValue = comment; return this; }
}
