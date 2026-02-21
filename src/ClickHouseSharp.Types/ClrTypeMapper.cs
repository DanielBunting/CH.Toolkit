using System.Net;

namespace ClickHouseSharp.Types;

public static class ClrTypeMapper
{
    public static ClickHouseType FromClr(Type clrType, TypeMappingOptions? options = null)
    {
        var underlying = Nullable.GetUnderlyingType(clrType);
        if (underlying is not null)
            return new ChNullable(FromClr(underlying, options));

        if (options is not null && options.TryGetMapping(clrType, out var custom))
            return custom!;

        if (clrType.IsArray)
        {
            var elementType = clrType.GetElementType()!;
            return new ChArray(FromClr(elementType, options));
        }

        if (clrType.IsGenericType && clrType.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var args = clrType.GetGenericArguments();
            return new ChMap(FromClr(args[0], options), FromClr(args[1], options));
        }

        if (clrType == typeof(bool)) return new ChBool();
        if (clrType == typeof(byte)) return new ChUInt8();
        if (clrType == typeof(sbyte)) return new ChInt8();
        if (clrType == typeof(short)) return new ChInt16();
        if (clrType == typeof(ushort)) return new ChUInt16();
        if (clrType == typeof(int)) return new ChInt32();
        if (clrType == typeof(uint)) return new ChUInt32();
        if (clrType == typeof(long)) return new ChInt64();
        if (clrType == typeof(ulong)) return new ChUInt64();
        if (clrType == typeof(float)) return new ChFloat32();
        if (clrType == typeof(double)) return new ChFloat64();
        if (clrType == typeof(decimal)) return new ChDecimal(18, 4);
        if (clrType == typeof(string)) return new ChString();
        if (clrType == typeof(DateTime)) return new ChDateTime();
        if (clrType == typeof(DateTimeOffset)) return new ChDateTime64(3);
        if (clrType == typeof(DateOnly)) return new ChDate();
        if (clrType == typeof(Guid)) return new ChUuid();
        if (clrType == typeof(IPAddress)) return new ChIPv6();

        throw new NotSupportedException($"No default ClickHouse mapping for CLR type: {clrType.FullName}");
    }

    public static Type ToClr(ClickHouseType chType) => chType switch
    {
        ChBool => typeof(bool),
        ChUInt8 => typeof(byte),
        ChInt8 => typeof(sbyte),
        ChUInt16 => typeof(ushort),
        ChInt16 => typeof(short),
        ChUInt32 => typeof(uint),
        ChInt32 => typeof(int),
        ChUInt64 => typeof(ulong),
        ChInt64 => typeof(long),
        ChFloat32 => typeof(float),
        ChFloat64 => typeof(double),
        ChDecimal => typeof(decimal),
        ChString => typeof(string),
        ChFixedString => typeof(string),
        ChDateTime => typeof(DateTime),
        ChDateTime64 => typeof(DateTimeOffset),
        ChDate => typeof(DateOnly),
        ChDate32 => typeof(DateOnly),
        ChUuid => typeof(Guid),
        ChIPv4 => typeof(IPAddress),
        ChIPv6 => typeof(IPAddress),
        ChNullable n => MakeNullable(ToClr(n.Inner)),
        ChArray a => ToClr(a.Element).MakeArrayType(),
        ChMap m => typeof(Dictionary<,>).MakeGenericType(ToClr(m.Key), ToClr(m.Value)),
        ChLowCardinality lc => ToClr(lc.Inner),
        ChEnum8 => typeof(sbyte),
        ChEnum16 => typeof(short),
        ChSimpleAggregateFunction saf => saf.ArgumentTypes.Count > 0 ? ToClr(saf.ArgumentTypes[0]) : typeof(byte[]),
        ChAggregateFunction => typeof(byte[]),
        _ => throw new NotSupportedException($"No CLR mapping for ClickHouse type: {chType.ToSql()}")
    };

    private static Type MakeNullable(Type type) =>
        type.IsValueType ? typeof(Nullable<>).MakeGenericType(type) : type;
}
