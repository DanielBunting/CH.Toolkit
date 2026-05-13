using System.Globalization;
using System.Text;
using CH.Toolkit.Types;

namespace CH.Toolkit.Schema.Snapshots;

/// <summary>
/// Emits a literal C# constructor expression for any <see cref="ClickHouseType"/> instance.
/// The emitted expression, when compiled, reconstructs an equal instance.
/// </summary>
public static class ClickHouseTypeCSharpEmitter
{
    /// <summary>
    /// Returns a C# expression string (e.g. <c>new ChNullable(new ChString())</c>) that
    /// reconstructs the supplied <paramref name="type"/> when compiled.
    /// </summary>
    public static string Emit(ClickHouseType type) => type switch
    {
        // Primitives — no constructor args
        ChUInt8 => "new ChUInt8()",
        ChUInt16 => "new ChUInt16()",
        ChUInt32 => "new ChUInt32()",
        ChUInt64 => "new ChUInt64()",
        ChUInt128 => "new ChUInt128()",
        ChUInt256 => "new ChUInt256()",
        ChInt8 => "new ChInt8()",
        ChInt16 => "new ChInt16()",
        ChInt32 => "new ChInt32()",
        ChInt64 => "new ChInt64()",
        ChInt128 => "new ChInt128()",
        ChInt256 => "new ChInt256()",
        ChFloat32 => "new ChFloat32()",
        ChFloat64 => "new ChFloat64()",
        ChBool => "new ChBool()",
        ChString => "new ChString()",
        ChUuid => "new ChUuid()",
        ChDate => "new ChDate()",
        ChDate32 => "new ChDate32()",
        ChIPv4 => "new ChIPv4()",
        ChIPv6 => "new ChIPv6()",
        ChPoint => "new ChPoint()",
        ChRing => "new ChRing()",
        ChPolygon => "new ChPolygon()",
        ChMultiPolygon => "new ChMultiPolygon()",

        // Parameterised primitives
        ChFixedString fs => $"new ChFixedString({fs.N.ToString(CultureInfo.InvariantCulture)})",
        ChDateTime dt => dt.TimeZone is null
            ? "new ChDateTime()"
            : $"new ChDateTime({EmitString(dt.TimeZone)})",
        ChDateTime64 dt64 => dt64.TimeZone is null
            ? $"new ChDateTime64({dt64.Precision.ToString(CultureInfo.InvariantCulture)})"
            : $"new ChDateTime64({dt64.Precision.ToString(CultureInfo.InvariantCulture)}, {EmitString(dt64.TimeZone)})",
        ChDecimal dec => $"new ChDecimal({dec.Precision.ToString(CultureInfo.InvariantCulture)}, {dec.Scale.ToString(CultureInfo.InvariantCulture)})",
        ChJson json => EmitJson(json),

        // Compound — single inner type
        ChNullable n => $"new ChNullable({Emit(n.Inner)})",
        ChArray a => $"new ChArray({Emit(a.Element)})",
        ChLowCardinality lc => $"new ChLowCardinality({Emit(lc.Inner)})",

        // Compound — two type args
        ChMap m => $"new ChMap({Emit(m.Key)}, {Emit(m.Value)})",

        // Tuples & nested type lists
        ChTuple t => $"new ChTuple(new ClickHouseType[] {{ {string.Join(", ", t.Elements.Select(Emit))} }})",
        ChNested n => $"new ChNested(new (string, ClickHouseType)[] {{ {string.Join(", ", n.Fields.Select(f => $"({EmitString(f.Name)}, {Emit(f.Type)})"))} }})",

        // Enums
        ChEnum8 e8 => $"new ChEnum8(new (string, sbyte)[] {{ {string.Join(", ", e8.Members.Select(m => $"({EmitString(m.Name)}, (sbyte){m.Value.ToString(CultureInfo.InvariantCulture)})"))} }})",
        ChEnum16 e16 => $"new ChEnum16(new (string, short)[] {{ {string.Join(", ", e16.Members.Select(m => $"({EmitString(m.Name)}, (short){m.Value.ToString(CultureInfo.InvariantCulture)})"))} }})",

        // Aggregate functions
        ChSimpleAggregateFunction saf => $"new ChSimpleAggregateFunction({EmitString(saf.FunctionName)}, new ClickHouseType[] {{ {string.Join(", ", saf.ArgumentTypes.Select(Emit))} }})",
        ChAggregateFunction af => $"new ChAggregateFunction({EmitString(af.FunctionName)}, new ClickHouseType[] {{ {string.Join(", ", af.ArgumentTypes.Select(Emit))} }})",

        _ => throw new NotSupportedException(
            $"ClickHouseTypeCSharpEmitter does not yet support {type.GetType().Name}. " +
            "Add a switch arm in ClickHouseTypeCSharpEmitter.Emit.")
    };

    private static string EmitJson(ChJson json)
    {
        if (json.MaxDynamicTypes is null && json.MaxDynamicPaths is null)
            return "new ChJson()";

        var parts = new List<string>(2);
        if (json.MaxDynamicTypes is { } mdt)
            parts.Add($"maxDynamicTypes: {mdt.ToString(CultureInfo.InvariantCulture)}");
        if (json.MaxDynamicPaths is { } mdp)
            parts.Add($"maxDynamicPaths: {mdp.ToString(CultureInfo.InvariantCulture)}");
        return $"new ChJson({string.Join(", ", parts)})";
    }

    /// <summary>
    /// Emits a quoted C# string literal, escaping backslashes, double quotes, and control characters.
    /// </summary>
    public static string EmitString(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\0': sb.Append("\\0"); break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
