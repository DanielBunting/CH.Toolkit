using CH.Toolkit.Schema;

namespace CH.Toolkit.Modeling;

/// <summary>
/// Declarative base class for defining a ClickHouse database schema as a single typed unit,
/// inspired by Entity Framework Core's <c>DbContext</c>.
/// </summary>
/// <remarks>
/// <para>
/// Inherit from <see cref="SchemaContext"/> and override <see cref="OnModelCreating"/> to declare
/// your tables, materialized views and dictionaries via the supplied <see cref="SchemaBuilder"/>.
/// Calling <see cref="BuildSchema"/> resolves the declarations into a <see cref="DatabaseSchema"/>.
/// </para>
/// <para>
/// This is purely additive — the imperative <c>new SchemaBuilder().Table&lt;T&gt;(...)</c> pattern
/// continues to work unchanged. <see cref="SchemaContext"/> is just a friendlier home for the same
/// fluent API when you want one canonical place to read "what does this database look like?".
/// </para>
/// </remarks>
/// <example>
/// <code>
/// public sealed class AnalyticsSchema : SchemaContext
/// {
///     public override string DatabaseName => "analytics";
///
///     protected override void OnModelCreating(SchemaBuilder builder)
///     {
///         builder.Table&lt;Event&gt;("events")
///             .MergeTree()
///             .OrderBy(e => e.Timestamp);
///
///         builder.Table&lt;UserProfile&gt;("user_profiles")
///             .ReplacingMergeTree(u => u.UpdatedAt)
///             .OrderBy(u => u.UserId);
///     }
/// }
/// </code>
/// </example>
public abstract class SchemaContext
{
    /// <summary>
    /// The database name this context targets. Override to set explicitly; the default derives
    /// a snake_case name from the implementing type name with the trailing "Schema" or "Context"
    /// suffix removed (e.g. <c>AnalyticsSchema</c> → <c>analytics</c>).
    /// </summary>
    public virtual string DatabaseName => DeriveDatabaseName(GetType().Name);

    /// <summary>
    /// Override to declare tables, materialized views, and dictionaries on the supplied builder.
    /// </summary>
    protected abstract void OnModelCreating(SchemaBuilder builder);

    /// <summary>
    /// Resolves the declarations into a <see cref="DatabaseSchema"/>. Each call instantiates a
    /// fresh <see cref="SchemaBuilder"/>, so the result is independent of any previous invocation.
    /// </summary>
    public DatabaseSchema BuildSchema()
    {
        var builder = new SchemaBuilder();
        OnModelCreating(builder);
        return builder.Build(DatabaseName);
    }

    private static string DeriveDatabaseName(string typeName)
    {
        var trimmed = typeName;
        if (trimmed.EndsWith("SchemaContext", StringComparison.Ordinal))
            trimmed = trimmed[..^"SchemaContext".Length];
        else if (trimmed.EndsWith("Schema", StringComparison.Ordinal))
            trimmed = trimmed[..^"Schema".Length];
        else if (trimmed.EndsWith("Context", StringComparison.Ordinal))
            trimmed = trimmed[..^"Context".Length];

        if (trimmed.Length == 0)
            trimmed = typeName;

        // PascalCase → snake_case
        var sb = new System.Text.StringBuilder(trimmed.Length + 4);
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(trimmed[i - 1]) || (i + 1 < trimmed.Length && char.IsLower(trimmed[i + 1]))))
                sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
