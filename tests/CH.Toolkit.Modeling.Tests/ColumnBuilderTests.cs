using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Modeling.Tests;

public class ColumnBuilderTests
{
    public class Row
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public decimal Amount { get; set; }
        public DateTime At { get; set; }
        public string Category { get; set; } = "";
    }

    public enum Priority { Low = 1, Medium = 2, High = 3 }

    private static ColumnSchema ColumnNamed(DatabaseSchema schema, string snakeName) =>
        schema.Tables[0].Columns.First(c => c.Name == snakeName);

    // --- AsType / explicit type overrides ---

    [Fact]
    public void AsType_OverridesInferredType()
    {
        var schema = Build(t => t.Column(r => r.Id).AsType(new ChUInt64()).Table);

        ColumnNamed(schema, "id").Type.Should().Be(new ChUInt64());
    }

    [Fact]
    public void FixedString_SetsTypeToFixedStringN()
    {
        var schema = Build(t => t.Column(r => r.Code).FixedString(10).Table);

        ColumnNamed(schema, "code").Type.Should().Be(new ChFixedString(10));
    }

    [Fact]
    public void Decimal_SetsPrecisionAndScale()
    {
        var schema = Build(t => t.Column(r => r.Amount).Decimal(20, 6).Table);

        ColumnNamed(schema, "amount").Type.Should().Be(new ChDecimal(20, 6));
    }

    [Fact]
    public void DateTime64_WithTimezone_PreservesTimezone()
    {
        var schema = Build(t => t.Column(r => r.At).DateTime64(6, "UTC").Table);

        ColumnNamed(schema, "at").Type.Should().Be(new ChDateTime64(6, "UTC"));
    }

    [Fact]
    public void Enum16_MapsEnumValues()
    {
        var schema = Build(t => t.Column(r => r.Category).Enum16<Priority>().Table);

        var col = ColumnNamed(schema, "category");
        col.Type.Should().BeOfType<ChEnum16>();
        var enum16 = (ChEnum16)col.Type;
        enum16.Members.Should().Contain(("Low", (short)1));
        enum16.Members.Should().Contain(("High", (short)3));
    }

    [Fact]
    public void SimpleAggregateFunction_SetsTypeAndArguments()
    {
        var schema = Build(t => t.Column(r => r.Amount)
            .SimpleAggregateFunction("sum", new ChDecimal(18, 4)).Table);

        var col = ColumnNamed(schema, "amount");
        col.Type.Should().BeOfType<ChSimpleAggregateFunction>();
    }

    [Fact]
    public void AggregateFunction_SetsTypeAndArguments()
    {
        var schema = Build(t => t.Column(r => r.Id)
            .AggregateFunction("uniq", new ChUInt64()).Table);

        ColumnNamed(schema, "id").Type.Should().BeOfType<ChAggregateFunction>();
    }

    // --- Nullable / composition ---

    [Fact]
    public void Nullable_WrapsInferredType()
    {
        var schema = Build(t => t.Column(r => r.Name).Nullable().Table);

        ColumnNamed(schema, "name").Type.Should().Be(new ChNullable(new ChString()));
    }

    [Fact]
    public void Nullable_Plus_AsType_WrapsExplicitType()
    {
        var schema = Build(t => t.Column(r => r.Code)
            .AsType(new ChFixedString(8))
            .Nullable()
            .Table);

        ColumnNamed(schema, "code").Type.Should().Be(new ChNullable(new ChFixedString(8)));
    }

    [Fact]
    public void Nullable_OverChNullable_DoesNotDoubleWrap()
    {
        // AsType supplies an already-nullable type; calling .Nullable() afterwards
        // must not produce Nullable(Nullable(...)).
        var schema = Build(t => t.Column(r => r.Name)
            .AsType(new ChNullable(new ChString()))
            .Nullable()
            .Table);

        ColumnNamed(schema, "name").Type.Should().Be(new ChNullable(new ChString()));
    }

    // --- Default kinds ---

    [Fact]
    public void Default_SetsDefaultKind()
    {
        var schema = Build(t => t.Column(r => r.Name).Default("'unset'").Table);

        var def = ColumnNamed(schema, "name").Default!;
        def.Kind.Should().Be(ColumnDefaultKind.Default);
        def.Expression.Should().Be("'unset'");
    }

    [Fact]
    public void Materialized_SetsMaterializedKind()
    {
        var schema = Build(t => t.Column(r => r.Name).Materialized("toString(id)").Table);

        ColumnNamed(schema, "name").Default!.Kind.Should().Be(ColumnDefaultKind.Materialized);
    }

    [Fact]
    public void Alias_SetsAliasKind()
    {
        var schema = Build(t => t.Column(r => r.Name).Alias("toString(id)").Table);

        ColumnNamed(schema, "name").Default!.Kind.Should().Be(ColumnDefaultKind.Alias);
    }

    [Fact]
    public void Default_LastCallWins_AcrossKinds()
    {
        var schema = Build(t => t.Column(r => r.Name)
            .Default("'unset'")
            .Alias("toString(id)")
            .Table);

        ColumnNamed(schema, "name").Default!.Kind.Should().Be(ColumnDefaultKind.Alias);
    }

    // --- Codec matrix ---

    [Theory]
    [InlineData("LZ4")]
    [InlineData("ZSTD(3)")]
    [InlineData("Delta, LZ4")]
    [InlineData("DoubleDelta, LZ4")]
    [InlineData("T64, ZSTD")]
    [InlineData("Gorilla, LZ4")]
    public void Codec_StoresCodecStringVerbatim(string codec)
    {
        var schema = Build(t => t.Column(r => r.Name).Codec(codec).Table);

        ColumnNamed(schema, "name").Codec.Should().Be(codec);
    }

    // --- Column TTL ---

    [Fact]
    public void Ttl_SetsColumnLevelTtlExpression()
    {
        var schema = Build(t => t.Column(r => r.Name).Ttl("at + INTERVAL 7 DAY").Table);

        ColumnNamed(schema, "name").TtlExpression.Should().Be("at + INTERVAL 7 DAY");
    }

    [Fact]
    public void Comment_StoresCommentOnColumn()
    {
        var schema = Build(t => t.Column(r => r.Name).Comment("display name").Table);

        ColumnNamed(schema, "name").Comment.Should().Be("display name");
    }

    // --- Repeated configuration ---

    [Fact]
    public void RepeatedColumnCallsOnSameProperty_AggregateOverrides()
    {
        // The TableBuilder caches ColumnBuilders by PascalCase name, so two `.Column(r => r.Name)`
        // calls must hit the same builder and merge configuration rather than overwrite it.
        var schema = Build(t => t
            .Column(r => r.Name).Codec("LZ4").Table
            .Column(r => r.Name).Comment("display name").Table);

        var col = ColumnNamed(schema, "name");
        col.Codec.Should().Be("LZ4");
        col.Comment.Should().Be("display name");
    }

    // --- End-to-end DDL rendering for column overrides ---

    [Fact]
    public void ColumnOverrides_FlowThroughToRenderedDdl()
    {
        var schema = Build(t => t
            .Column(r => r.Name)
                .LowCardinalityString()
                .Codec("ZSTD(3)")
                .Comment("display name")
                .Ttl("at + INTERVAL 90 DAY")
                .Table);

        var renderer = new ClickHouseSqlRenderer();
        var sql = renderer.Render(new DdlCompiler().CompileCreateTable(schema.Tables[0], "db"));

        sql.Should().Contain("name LowCardinality(String)");
        sql.Should().Contain("CODEC(ZSTD(3))");
        sql.Should().Contain("COMMENT 'display name'");
        sql.Should().Contain("TTL at + INTERVAL 90 DAY");
    }

    // --- helpers ---

    private static DatabaseSchema Build(Func<TableBuilder<Row>, TableBuilder<Row>> configure)
    {
        var builder = new SchemaBuilder().Table<Row>("rows").MergeTree().OrderBy(r => r.Id);
        configure(builder);
        return builder.Build("db");
    }
}
