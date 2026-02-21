namespace ClickHouseSharp.Query;

public static class Query
{
    public static IClickHouseQueryable<T> From<T>()
        => CreateQuery<T>(null, null);

    public static IClickHouseQueryable<T> From<T>(string tableName)
        => CreateQuery<T>(null, tableName);

    public static IClickHouseQueryable<T> From<T>(string database, string tableName)
        => CreateQuery<T>(database, tableName);

    public static IClickHouseQueryable<T> FromTableFunction<T>(string functionName, params string[] args)
    {
        var provider = new ClickHouseQueryProvider();
        return new ClickHouseQuery<T>(provider)
        {
            TableFunctionName = functionName,
            TableFunctionArgs = args
        };
    }

    private static IClickHouseQueryable<T> CreateQuery<T>(string? database, string? tableName)
    {
        var provider = new ClickHouseQueryProvider();
        return new ClickHouseQuery<T>(provider)
        {
            Database = database,
            TableName = tableName
        };
    }
}
