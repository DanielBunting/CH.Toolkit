namespace ClickHouseSharp.Types;

public static class ClickHouseTypeParser
{
    public static ClickHouseType Parse(string typeString)
    {
        var reader = new TypeReader(typeString.AsMemory().Trim());
        var result = ParseType(ref reader);
        if (!reader.IsEmpty)
            throw new FormatException($"Unexpected trailing content: '{reader.Remaining}'");
        return result;
    }

    private static ClickHouseType ParseType(ref TypeReader reader)
    {
        var name = reader.ReadIdentifier();

        if (!reader.TryConsume('('))
            return ParseSimpleType(name);

        return name switch
        {
            "Nullable" => ParseNullable(ref reader),
            "Array" => ParseArray(ref reader),
            "Map" => ParseMap(ref reader),
            "Tuple" => ParseTuple(ref reader),
            "Enum8" => ParseEnum8(ref reader),
            "Enum16" => ParseEnum16(ref reader),
            "LowCardinality" => ParseLowCardinality(ref reader),
            "Nested" => ParseNested(ref reader),
            "FixedString" => ParseFixedString(ref reader),
            "DateTime" => ParseDateTime(ref reader),
            "DateTime64" => ParseDateTime64(ref reader),
            "Decimal" => ParseDecimal(ref reader),
            "SimpleAggregateFunction" => ParseSimpleAggregateFunction(ref reader),
            "AggregateFunction" => ParseAggregateFunction(ref reader),
            "JSON" => ParseJson(ref reader),
            _ => throw new FormatException($"Unknown parameterized type: {name}")
        };
    }

    private static ClickHouseType ParseSimpleType(string name) => name switch
    {
        "UInt8" => new ChUInt8(),
        "UInt16" => new ChUInt16(),
        "UInt32" => new ChUInt32(),
        "UInt64" => new ChUInt64(),
        "UInt128" => new ChUInt128(),
        "UInt256" => new ChUInt256(),
        "Int8" => new ChInt8(),
        "Int16" => new ChInt16(),
        "Int32" => new ChInt32(),
        "Int64" => new ChInt64(),
        "Int128" => new ChInt128(),
        "Int256" => new ChInt256(),
        "Float32" => new ChFloat32(),
        "Float64" => new ChFloat64(),
        "Bool" => new ChBool(),
        "String" => new ChString(),
        "UUID" => new ChUuid(),
        "Date" => new ChDate(),
        "Date32" => new ChDate32(),
        "DateTime" => new ChDateTime(),
        "IPv4" => new ChIPv4(),
        "IPv6" => new ChIPv6(),
        "Point" => new ChPoint(),
        "Ring" => new ChRing(),
        "Polygon" => new ChPolygon(),
        "MultiPolygon" => new ChMultiPolygon(),
        "JSON" => new ChJson(),
        _ => throw new FormatException($"Unknown type: {name}")
    };

    private static ChNullable ParseNullable(ref TypeReader reader)
    {
        var inner = ParseType(ref reader);
        reader.Consume(')');
        return new ChNullable(inner);
    }

    private static ChArray ParseArray(ref TypeReader reader)
    {
        var element = ParseType(ref reader);
        reader.Consume(')');
        return new ChArray(element);
    }

    private static ChMap ParseMap(ref TypeReader reader)
    {
        var key = ParseType(ref reader);
        reader.ConsumeComma();
        var value = ParseType(ref reader);
        reader.Consume(')');
        return new ChMap(key, value);
    }

    private static ChTuple ParseTuple(ref TypeReader reader)
    {
        var elements = new List<ClickHouseType>();
        elements.Add(ParseType(ref reader));
        while (reader.TryConsumeComma())
            elements.Add(ParseType(ref reader));
        reader.Consume(')');
        return new ChTuple(elements);
    }

    private static ChEnum8 ParseEnum8(ref TypeReader reader)
    {
        var members = ParseEnumMembers(ref reader);
        return new ChEnum8(members.Select(m => (m.Name, (sbyte)m.Value)).ToList());
    }

    private static ChEnum16 ParseEnum16(ref TypeReader reader)
    {
        var members = ParseEnumMembers(ref reader);
        return new ChEnum16(members.Select(m => (m.Name, m.Value)).ToList());
    }

    private static List<(string Name, short Value)> ParseEnumMembers(ref TypeReader reader)
    {
        var members = new List<(string Name, short Value)>();
        members.Add(ParseEnumMember(ref reader));
        while (reader.TryConsumeComma())
            members.Add(ParseEnumMember(ref reader));
        reader.Consume(')');
        return members;
    }

    private static (string Name, short Value) ParseEnumMember(ref TypeReader reader)
    {
        reader.SkipWhitespace();
        var name = reader.ReadQuotedString();
        reader.SkipWhitespace();
        reader.Consume('=');
        reader.SkipWhitespace();
        var value = reader.ReadInt();
        return (name, (short)value);
    }

    private static ChLowCardinality ParseLowCardinality(ref TypeReader reader)
    {
        var inner = ParseType(ref reader);
        reader.Consume(')');
        return new ChLowCardinality(inner);
    }

    private static ChNested ParseNested(ref TypeReader reader)
    {
        var fields = new List<(string Name, ClickHouseType Type)>();
        fields.Add(ParseNestedField(ref reader));
        while (reader.TryConsumeComma())
            fields.Add(ParseNestedField(ref reader));
        reader.Consume(')');
        return new ChNested(fields);
    }

    private static (string Name, ClickHouseType Type) ParseNestedField(ref TypeReader reader)
    {
        reader.SkipWhitespace();
        var name = reader.ReadIdentifier();
        reader.SkipWhitespace();
        var type = ParseType(ref reader);
        return (name, type);
    }

    private static ChFixedString ParseFixedString(ref TypeReader reader)
    {
        var n = reader.ReadInt();
        reader.Consume(')');
        return new ChFixedString(n);
    }

    private static ChDateTime ParseDateTime(ref TypeReader reader)
    {
        reader.SkipWhitespace();
        if (reader.TryConsume(')'))
            return new ChDateTime();
        var tz = reader.ReadQuotedString();
        reader.Consume(')');
        return new ChDateTime(tz);
    }

    private static ChDateTime64 ParseDateTime64(ref TypeReader reader)
    {
        var precision = reader.ReadInt();
        if (reader.TryConsumeComma())
        {
            reader.SkipWhitespace();
            var tz = reader.ReadQuotedString();
            reader.Consume(')');
            return new ChDateTime64(precision, tz);
        }
        reader.Consume(')');
        return new ChDateTime64(precision);
    }

    private static ChDecimal ParseDecimal(ref TypeReader reader)
    {
        var precision = reader.ReadInt();
        reader.ConsumeComma();
        var scale = reader.ReadInt();
        reader.Consume(')');
        return new ChDecimal(precision, scale);
    }

    private static ChSimpleAggregateFunction ParseSimpleAggregateFunction(ref TypeReader reader)
    {
        var (funcName, argTypes) = ParseAggregateFunctionArgs(ref reader);
        return new ChSimpleAggregateFunction(funcName, argTypes);
    }

    private static ChAggregateFunction ParseAggregateFunction(ref TypeReader reader)
    {
        var (funcName, argTypes) = ParseAggregateFunctionArgs(ref reader);
        return new ChAggregateFunction(funcName, argTypes);
    }

    private static (string FunctionName, List<ClickHouseType> ArgumentTypes) ParseAggregateFunctionArgs(ref TypeReader reader)
    {
        reader.SkipWhitespace();
        var funcName = reader.ReadIdentifier();
        var argTypes = new List<ClickHouseType>();
        while (reader.TryConsumeComma())
            argTypes.Add(ParseType(ref reader));
        reader.Consume(')');
        return (funcName, argTypes);
    }

    private static ChJson ParseJson(ref TypeReader reader)
    {
        int? maxDynamicTypes = null;
        int? maxDynamicPaths = null;

        reader.SkipWhitespace();
        if (reader.TryConsume(')'))
            return new ChJson();

        do
        {
            reader.SkipWhitespace();
            var key = reader.ReadIdentifier();
            reader.Consume('=');
            var value = reader.ReadInt();
            switch (key)
            {
                case "max_dynamic_types":
                    maxDynamicTypes = value;
                    break;
                case "max_dynamic_paths":
                    maxDynamicPaths = value;
                    break;
                default:
                    throw new FormatException($"Unknown JSON parameter: {key}");
            }
        } while (reader.TryConsumeComma());

        reader.Consume(')');
        return new ChJson(maxDynamicTypes, maxDynamicPaths);
    }

    private ref struct TypeReader
    {
        private ReadOnlyMemory<char> _remaining;
        private int _pos;

        public TypeReader(ReadOnlyMemory<char> input)
        {
            _remaining = input;
            _pos = 0;
        }

        public readonly bool IsEmpty => _pos >= _remaining.Length;

        public readonly string Remaining => _remaining[_pos..].ToString();

        public void SkipWhitespace()
        {
            var span = _remaining.Span;
            while (_pos < span.Length && char.IsWhiteSpace(span[_pos]))
                _pos++;
        }

        public string ReadIdentifier()
        {
            SkipWhitespace();
            var span = _remaining.Span;
            var start = _pos;
            while (_pos < span.Length && (char.IsLetterOrDigit(span[_pos]) || span[_pos] == '_'))
                _pos++;
            if (_pos == start)
                throw new FormatException($"Expected identifier at position {_pos}");
            return span[start.._pos].ToString();
        }

        public string ReadQuotedString()
        {
            SkipWhitespace();
            var span = _remaining.Span;
            if (_pos >= span.Length || span[_pos] != '\'')
                throw new FormatException($"Expected quoted string at position {_pos}");
            _pos++; // skip opening quote
            var start = _pos;
            while (_pos < span.Length && span[_pos] != '\'')
                _pos++;
            if (_pos >= span.Length)
                throw new FormatException("Unterminated string");
            var result = span[start.._pos].ToString();
            _pos++; // skip closing quote
            return result;
        }

        public int ReadInt()
        {
            SkipWhitespace();
            var span = _remaining.Span;
            var start = _pos;
            if (_pos < span.Length && (span[_pos] == '-' || span[_pos] == '+'))
                _pos++;
            while (_pos < span.Length && char.IsDigit(span[_pos]))
                _pos++;
            if (_pos == start)
                throw new FormatException($"Expected integer at position {_pos}");
            return int.Parse(span[start.._pos]);
        }

        public bool TryConsume(char c)
        {
            SkipWhitespace();
            if (_pos < _remaining.Length && _remaining.Span[_pos] == c)
            {
                _pos++;
                return true;
            }
            return false;
        }

        public void Consume(char c)
        {
            SkipWhitespace();
            if (_pos >= _remaining.Length || _remaining.Span[_pos] != c)
                throw new FormatException($"Expected '{c}' at position {_pos}");
            _pos++;
        }

        public void ConsumeComma()
        {
            SkipWhitespace();
            Consume(',');
            SkipWhitespace();
        }

        public bool TryConsumeComma()
        {
            SkipWhitespace();
            if (TryConsume(','))
            {
                SkipWhitespace();
                return true;
            }
            return false;
        }
    }
}
