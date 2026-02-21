using ClickHouseSharp.Types;

namespace ClickHouseSharp.Schema;

public sealed record DictionaryAttribute(
    string Name,
    ClickHouseType Type,
    string? DefaultExpression = null,
    bool IsInjective = false,
    bool IsHierarchical = false
);

public sealed record DictionaryLifetime(int Min, int Max);

public sealed record DictionaryLayout(
    string Type,
    IReadOnlyDictionary<string, string>? Parameters = null
)
{
    public bool Equals(DictionaryLayout? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        return Type == other.Type &&
               DictionaryEqual(Parameters, other.Parameters);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type);
        if (Parameters is not null)
        {
            foreach (var kvp in Parameters.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                hash.Add(kvp.Key);
                hash.Add(kvp.Value);
            }
        }
        return hash.ToHashCode();
    }

    private static bool DictionaryEqual(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a.Count != b.Count) return false;
        foreach (var kvp in a)
        {
            if (!b.TryGetValue(kvp.Key, out var val) || val != kvp.Value)
                return false;
        }
        return true;
    }
}

public sealed record DictionarySourceConfig(
    string Type,
    IReadOnlyDictionary<string, string> Settings
)
{
    public bool Equals(DictionarySourceConfig? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        return Type == other.Type &&
               DictionaryEqual(Settings, other.Settings);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type);
        foreach (var kvp in Settings.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            hash.Add(kvp.Key);
            hash.Add(kvp.Value);
        }
        return hash.ToHashCode();
    }

    private static bool DictionaryEqual(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var kvp in a)
        {
            if (!b.TryGetValue(kvp.Key, out var val) || val != kvp.Value)
                return false;
        }
        return true;
    }
}

public sealed record DictionarySchema(
    string Name,
    IReadOnlyList<string> PrimaryKeys,
    IReadOnlyList<DictionaryAttribute> Attributes,
    DictionarySourceConfig Source,
    DictionaryLayout Layout,
    DictionaryLifetime Lifetime,
    string? Comment = null
)
{
    public bool Equals(DictionarySchema? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        return Name == other.Name &&
               ListEqual(PrimaryKeys, other.PrimaryKeys) &&
               ListEqual(Attributes, other.Attributes) &&
               Source == other.Source &&
               Layout == other.Layout &&
               Lifetime == other.Lifetime &&
               Comment == other.Comment;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name);
        foreach (var key in PrimaryKeys)
            hash.Add(key);
        foreach (var attr in Attributes)
            hash.Add(attr);
        hash.Add(Source);
        hash.Add(Layout);
        hash.Add(Lifetime);
        hash.Add(Comment);
        return hash.ToHashCode();
    }

    private static bool ListEqual<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(a[i], b[i]))
                return false;
        }
        return true;
    }
}
