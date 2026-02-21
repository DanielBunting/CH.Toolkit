namespace ClickHouseSharp.Types;

public sealed class TypeMappingOptions
{
    private readonly Dictionary<Type, Func<ClickHouseType>> _mappings = new();

    public TypeMappingOptions Map<TClr>(ClickHouseType clickHouseType)
    {
        _mappings[typeof(TClr)] = () => clickHouseType;
        return this;
    }

    public TypeMappingOptions Map<TClr>(Func<ClickHouseType> factory)
    {
        _mappings[typeof(TClr)] = factory;
        return this;
    }

    internal bool TryGetMapping(Type clrType, out ClickHouseType? result)
    {
        if (_mappings.TryGetValue(clrType, out var factory))
        {
            result = factory();
            return true;
        }

        result = null;
        return false;
    }
}
