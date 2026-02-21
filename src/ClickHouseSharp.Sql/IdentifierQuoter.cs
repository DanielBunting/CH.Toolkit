using System.Text.RegularExpressions;

namespace ClickHouseSharp.Sql;

public static partial class IdentifierQuoter
{
    private static readonly HashSet<string> ReservedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "database", "table", "column", "index", "key", "order", "by", "partition",
        "primary", "sample", "settings", "format", "select", "insert", "create",
        "drop", "alter", "delete", "system", "default", "materialized", "alias",
        "comment", "if", "exists", "not", "and", "or", "in", "between", "like",
        "join", "on", "where", "group", "having", "limit", "offset", "union",
        "all", "any", "as", "from", "into", "values", "set", "engine", "final"
    };

    public static string Quote(string identifier)
    {
        if (SafeIdentifierRegex().IsMatch(identifier) && !ReservedWords.Contains(identifier))
            return identifier;

        return $"`{identifier.Replace("`", "\\`")}`";
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex SafeIdentifierRegex();
}
