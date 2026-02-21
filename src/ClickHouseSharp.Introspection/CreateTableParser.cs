using System.Text.RegularExpressions;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Introspection;

public static partial class CreateTableParser
{
    public static MaterializedViewParsed ParseMaterializedView(string createQuery)
    {
        // Parse: CREATE MATERIALIZED VIEW [db.]name [TO [db.]target] [ENGINE = ...] [POPULATE] AS SELECT ...
        string? targetTable = null;
        EngineSchema? engine = null;
        var populate = false;

        // Extract target table (TO clause)
        var toMatch = ToClauseRegex().Match(createQuery);
        if (toMatch.Success)
            targetTable = toMatch.Groups[1].Value;

        // Extract POPULATE
        if (createQuery.Contains("POPULATE", StringComparison.OrdinalIgnoreCase))
            populate = true;

        // Extract ENGINE using balanced paren matching
        var engineParsed = ParseEngineDeclaration(createQuery);
        if (engineParsed is not null)
        {
            var (engineName, args, engineStartIdx) = engineParsed.Value;

            // Extract ORDER BY from create query (between ENGINE and AS)
            var asIdx = FindAsKeyword(createQuery);
            var engineSection = asIdx > 0
                ? createQuery[engineStartIdx..asIdx]
                : createQuery[engineStartIdx..];

            var orderBy = ExtractClauseList(engineSection, "ORDER BY");
            var partitionBy = ExtractClauseList(engineSection, "PARTITION BY");

            engine = new EngineSchema(
                engineName,
                args,
                orderBy ?? [],
                partitionBy
            );
        }

        // Extract SELECT query (everything after AS)
        var selectQuery = "";
        var asIndex = FindAsKeyword(createQuery);
        if (asIndex >= 0)
            selectQuery = createQuery[(asIndex + 3)..].Trim();

        return new MaterializedViewParsed(selectQuery, targetTable, engine, populate);
    }

    private static int FindAsKeyword(string query)
    {
        // Find standalone AS keyword (not part of a word like "ALIAS")
        var idx = 0;
        while (idx < query.Length)
        {
            idx = query.IndexOf("AS ", idx, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return -1;

            // Check it's preceded by whitespace or newline (standalone keyword)
            if (idx == 0 || !char.IsLetterOrDigit(query[idx - 1]))
            {
                // Verify it's followed by SELECT or a space+SELECT-like pattern
                var afterAs = query[(idx + 3)..].TrimStart();
                if (afterAs.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ||
                    afterAs.StartsWith("(", StringComparison.Ordinal) ||
                    afterAs.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
                {
                    return idx;
                }
            }
            idx++;
        }
        return -1;
    }

    private static List<string>? ExtractClauseList(string section, string keyword)
    {
        var idx = section.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var valueStart = idx + keyword.Length;
        var rest = section[valueStart..].TrimStart();

        // Handle parenthesized list: ORDER BY (func(a,b), c)
        if (rest.StartsWith('('))
        {
            // Balanced paren scan to find matching close
            var depth = 0;
            var closeIdx = -1;
            for (var i = 0; i < rest.Length; i++)
            {
                switch (rest[i])
                {
                    case '(': depth++; break;
                    case ')':
                        depth--;
                        if (depth == 0) { closeIdx = i; goto found; }
                        break;
                }
            }
            found:
            if (closeIdx > 0)
            {
                var inner = rest[1..closeIdx];
                return SplitTopLevel(inner, ',').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
            }
        }

        // Single value: ORDER BY expr
        // Read until next keyword or end
        var endIdx = FindNextKeyword(rest);
        var value = (endIdx > 0 ? rest[..endIdx] : rest).Trim();
        if (string.IsNullOrEmpty(value)) return null;

        return SplitTopLevel(value, ',').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
    }

    private static int FindNextKeyword(string text)
    {
        string[] keywords = ["ORDER BY", "PARTITION BY", "PRIMARY KEY", "SAMPLE BY", "TTL ", "SETTINGS ", "POPULATE", "AS "];
        var min = int.MaxValue;
        foreach (var kw in keywords)
        {
            var idx = text.IndexOf(kw, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0 && idx < min) min = idx;
        }
        return min == int.MaxValue ? -1 : min;
    }

    [GeneratedRegex(@"\bTO\s+(\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex ToClauseRegex();

    private static (string EngineName, List<string>? Args, int StartIdx)? ParseEngineDeclaration(string query)
    {
        // Find whole-word ENGINE keyword (not a substring like "events_daily_engine")
        var idx = 0;
        while (true)
        {
            idx = query.IndexOf("ENGINE", idx, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;

            var before = idx == 0 || !char.IsLetterOrDigit(query[idx - 1]) && query[idx - 1] != '_';
            var afterPos = idx + "ENGINE".Length;
            var after = afterPos >= query.Length || !char.IsLetterOrDigit(query[afterPos]) && query[afterPos] != '_';

            if (before && after) break;
            idx++;
        }

        var startIdx = idx;

        // Skip past ENGINE, optional whitespace, optional '=', optional whitespace
        var pos = idx + "ENGINE".Length;
        while (pos < query.Length && char.IsWhiteSpace(query[pos])) pos++;
        if (pos < query.Length && query[pos] == '=') pos++;
        while (pos < query.Length && char.IsWhiteSpace(query[pos])) pos++;

        // Read engine name
        var nameStart = pos;
        while (pos < query.Length && (char.IsLetterOrDigit(query[pos]) || query[pos] == '_')) pos++;
        if (pos == nameStart) return null;
        var engineName = query[nameStart..pos];

        // Find opening paren (optional — CH 25.3+ omits empty parens)
        while (pos < query.Length && char.IsWhiteSpace(query[pos])) pos++;
        if (pos >= query.Length || query[pos] != '(')
            return (engineName, null, startIdx);

        // Balanced paren scan
        var depth = 0;
        var parenStart = pos;
        for (; pos < query.Length; pos++)
        {
            switch (query[pos])
            {
                case '(': depth++; break;
                case ')':
                    depth--;
                    if (depth == 0)
                    {
                        var argsStr = query[(parenStart + 1)..pos].Trim();
                        List<string>? args = null;
                        if (!string.IsNullOrEmpty(argsStr))
                            args = SplitTopLevel(argsStr, ',').Select(a => a.Trim()).Where(a => !string.IsNullOrEmpty(a)).ToList();
                        return (engineName, args, startIdx);
                    }
                    break;
            }
        }

        return null;
    }

    public static ParsedEngineInfo ParseEngineClause(string createTableQuery)
    {
        var settings = new Dictionary<string, string>();
        var ttls = new List<TtlClause>();

        var settingsIdx = createTableQuery.IndexOf("SETTINGS ", StringComparison.OrdinalIgnoreCase);
        if (settingsIdx >= 0)
        {
            var settingsStr = createTableQuery[(settingsIdx + "SETTINGS ".Length)..].Trim();
            foreach (var pair in SplitTopLevel(settingsStr, ','))
            {
                var eqIdx = pair.IndexOf('=');
                if (eqIdx > 0)
                {
                    var key = pair[..eqIdx].Trim();
                    var value = pair[(eqIdx + 1)..].Trim();
                    settings[key] = value;
                }
            }
        }

        var ttlIdx = FindTtlClause(createTableQuery);
        if (ttlIdx >= 0)
        {
            var endIdx = settingsIdx >= 0 ? settingsIdx : createTableQuery.Length;
            var ttlStr = createTableQuery[(ttlIdx + "TTL ".Length)..endIdx].Trim();
            foreach (var part in SplitTopLevel(ttlStr, ','))
            {
                var trimmed = part.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                string? action = null;
                foreach (var kw in new[] { " DELETE", " TO VOLUME", " TO DISK", " RECOMPRESS" })
                {
                    var kwIdx = trimmed.IndexOf(kw, StringComparison.OrdinalIgnoreCase);
                    if (kwIdx > 0)
                    {
                        action = trimmed[(kwIdx + 1)..].Trim();
                        trimmed = trimmed[..kwIdx].Trim();
                        break;
                    }
                }
                ttls.Add(new TtlClause(trimmed, action));
            }
        }

        return new ParsedEngineInfo(
            settings.Count > 0 ? settings : null,
            ttls.Count > 0 ? ttls : null
        );
    }

    private static int FindTtlClause(string query)
    {
        // Find TTL that is not part of a column definition (i.e., after the ENGINE clause)
        var engineIdx = query.IndexOf("ENGINE", StringComparison.OrdinalIgnoreCase);
        if (engineIdx < 0) return -1;

        var searchFrom = engineIdx;
        var idx = query.IndexOf("TTL ", searchFrom, StringComparison.OrdinalIgnoreCase);
        return idx;
    }

    internal static List<string> SplitTopLevel(string input, char separator)
    {
        var result = new List<string>();
        var depth = 0;
        var inQuote = false;
        var start = 0;

        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];

            if (inQuote)
            {
                if (c == '\\' && i + 1 < input.Length && input[i + 1] == '\'')
                {
                    i++; // skip escaped quote
                }
                else if (c == '\'')
                {
                    inQuote = false;
                }
                continue;
            }

            switch (c)
            {
                case '\'': inQuote = true; break;
                case '(' or '[': depth++; break;
                case ')' or ']': depth--; break;
                default:
                    if (c == separator && depth == 0)
                    {
                        result.Add(input[start..i]);
                        start = i + 1;
                    }
                    break;
            }
        }

        if (start < input.Length)
            result.Add(input[start..]);

        return result;
    }
}

public sealed record ParsedEngineInfo(
    IReadOnlyDictionary<string, string>? Settings,
    IReadOnlyList<TtlClause>? Ttl
);

public sealed record MaterializedViewParsed(
    string SelectQuery,
    string? TargetTable = null,
    EngineSchema? Engine = null,
    bool Populate = false
);
