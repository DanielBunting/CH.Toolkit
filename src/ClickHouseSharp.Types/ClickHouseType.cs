namespace ClickHouseSharp.Types;

public abstract record ClickHouseType
{
    public abstract string ToSql();
}

// Unsigned integers
public sealed record ChUInt8() : ClickHouseType { public override string ToSql() => "UInt8"; }
public sealed record ChUInt16() : ClickHouseType { public override string ToSql() => "UInt16"; }
public sealed record ChUInt32() : ClickHouseType { public override string ToSql() => "UInt32"; }
public sealed record ChUInt64() : ClickHouseType { public override string ToSql() => "UInt64"; }
public sealed record ChUInt128() : ClickHouseType { public override string ToSql() => "UInt128"; }
public sealed record ChUInt256() : ClickHouseType { public override string ToSql() => "UInt256"; }

// Signed integers
public sealed record ChInt8() : ClickHouseType { public override string ToSql() => "Int8"; }
public sealed record ChInt16() : ClickHouseType { public override string ToSql() => "Int16"; }
public sealed record ChInt32() : ClickHouseType { public override string ToSql() => "Int32"; }
public sealed record ChInt64() : ClickHouseType { public override string ToSql() => "Int64"; }
public sealed record ChInt128() : ClickHouseType { public override string ToSql() => "Int128"; }
public sealed record ChInt256() : ClickHouseType { public override string ToSql() => "Int256"; }

// Floats
public sealed record ChFloat32() : ClickHouseType { public override string ToSql() => "Float32"; }
public sealed record ChFloat64() : ClickHouseType { public override string ToSql() => "Float64"; }

// Bool
public sealed record ChBool() : ClickHouseType { public override string ToSql() => "Bool"; }

// Strings
public sealed record ChString() : ClickHouseType { public override string ToSql() => "String"; }
public sealed record ChFixedString(int N) : ClickHouseType { public override string ToSql() => $"FixedString({N})"; }

// UUID
public sealed record ChUuid() : ClickHouseType { public override string ToSql() => "UUID"; }

// Dates
public sealed record ChDate() : ClickHouseType { public override string ToSql() => "Date"; }
public sealed record ChDate32() : ClickHouseType { public override string ToSql() => "Date32"; }
public sealed record ChDateTime(string? TimeZone = null) : ClickHouseType
{
    public override string ToSql() => TimeZone is null ? "DateTime" : $"DateTime('{TimeZone}')";
}
public sealed record ChDateTime64(int Precision, string? TimeZone = null) : ClickHouseType
{
    public override string ToSql() => TimeZone is null
        ? $"DateTime64({Precision})"
        : $"DateTime64({Precision}, '{TimeZone}')";
}

// Decimal
public sealed record ChDecimal(int Precision, int Scale) : ClickHouseType
{
    public override string ToSql() => $"Decimal({Precision}, {Scale})";
}

// Network
public sealed record ChIPv4() : ClickHouseType { public override string ToSql() => "IPv4"; }
public sealed record ChIPv6() : ClickHouseType { public override string ToSql() => "IPv6"; }

// Geo types
public sealed record ChPoint() : ClickHouseType { public override string ToSql() => "Point"; }
public sealed record ChRing() : ClickHouseType { public override string ToSql() => "Ring"; }
public sealed record ChPolygon() : ClickHouseType { public override string ToSql() => "Polygon"; }
public sealed record ChMultiPolygon() : ClickHouseType { public override string ToSql() => "MultiPolygon"; }

// JSON
public sealed record ChJson(int? MaxDynamicTypes = null, int? MaxDynamicPaths = null) : ClickHouseType
{
    public override string ToSql()
    {
        var parts = new List<string>();
        if (MaxDynamicTypes is not null) parts.Add($"max_dynamic_types={MaxDynamicTypes}");
        if (MaxDynamicPaths is not null) parts.Add($"max_dynamic_paths={MaxDynamicPaths}");
        return parts.Count == 0 ? "JSON" : $"JSON({string.Join(", ", parts)})";
    }
}

// Compound types
public sealed record ChNullable(ClickHouseType Inner) : ClickHouseType
{
    public override string ToSql() => $"Nullable({Inner.ToSql()})";
}
public sealed record ChArray(ClickHouseType Element) : ClickHouseType
{
    public override string ToSql() => $"Array({Element.ToSql()})";
}
public sealed record ChMap(ClickHouseType Key, ClickHouseType Value) : ClickHouseType
{
    public override string ToSql() => $"Map({Key.ToSql()}, {Value.ToSql()})";
}
public sealed record ChTuple(IReadOnlyList<ClickHouseType> Elements) : ClickHouseType
{
    public override string ToSql() => $"Tuple({string.Join(", ", Elements.Select(e => e.ToSql()))})";
    public bool Equals(ChTuple? other) =>
        other is not null && Elements.SequenceEqual(other.Elements);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var e in Elements) hash.Add(e);
        return hash.ToHashCode();
    }
}
public sealed record ChEnum8(IReadOnlyList<(string Name, sbyte Value)> Members) : ClickHouseType
{
    public override string ToSql() =>
        $"Enum8({string.Join(", ", Members.Select(m => $"'{m.Name}' = {m.Value}"))})";
    public bool Equals(ChEnum8? other) =>
        other is not null && Members.SequenceEqual(other.Members);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var m in Members) hash.Add(m);
        return hash.ToHashCode();
    }
}
public sealed record ChEnum16(IReadOnlyList<(string Name, short Value)> Members) : ClickHouseType
{
    public override string ToSql() =>
        $"Enum16({string.Join(", ", Members.Select(m => $"'{m.Name}' = {m.Value}"))})";
    public bool Equals(ChEnum16? other) =>
        other is not null && Members.SequenceEqual(other.Members);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var m in Members) hash.Add(m);
        return hash.ToHashCode();
    }
}
public sealed record ChLowCardinality(ClickHouseType Inner) : ClickHouseType
{
    public override string ToSql() => $"LowCardinality({Inner.ToSql()})";
}
public sealed record ChNested(IReadOnlyList<(string Name, ClickHouseType Type)> Fields) : ClickHouseType
{
    public override string ToSql() =>
        $"Nested({string.Join(", ", Fields.Select(f => $"{f.Name} {f.Type.ToSql()}"))})";
    public bool Equals(ChNested? other) =>
        other is not null && Fields.SequenceEqual(other.Fields);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var f in Fields) hash.Add(f);
        return hash.ToHashCode();
    }
}

// Aggregate function types
public sealed record ChSimpleAggregateFunction(string FunctionName, IReadOnlyList<ClickHouseType> ArgumentTypes) : ClickHouseType
{
    public override string ToSql() =>
        $"SimpleAggregateFunction({FunctionName}, {string.Join(", ", ArgumentTypes.Select(t => t.ToSql()))})";
    public bool Equals(ChSimpleAggregateFunction? other) =>
        other is not null && FunctionName == other.FunctionName && ArgumentTypes.SequenceEqual(other.ArgumentTypes);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(FunctionName);
        foreach (var t in ArgumentTypes) hash.Add(t);
        return hash.ToHashCode();
    }
}
public sealed record ChAggregateFunction(string FunctionName, IReadOnlyList<ClickHouseType> ArgumentTypes) : ClickHouseType
{
    public override string ToSql() =>
        $"AggregateFunction({FunctionName}, {string.Join(", ", ArgumentTypes.Select(t => t.ToSql()))})";
    public bool Equals(ChAggregateFunction? other) =>
        other is not null && FunctionName == other.FunctionName && ArgumentTypes.SequenceEqual(other.ArgumentTypes);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(FunctionName);
        foreach (var t in ArgumentTypes) hash.Add(t);
        return hash.ToHashCode();
    }
}
