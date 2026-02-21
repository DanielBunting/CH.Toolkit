using System.Reflection;
using System.Text.RegularExpressions;

namespace ClickHouseSharp.Query;

public abstract partial class ColumnNamingConvention
{
    public static readonly ColumnNamingConvention SnakeCase = new SnakeCaseNaming();
    public static readonly ColumnNamingConvention Exact = new ExactNaming();

    public abstract string GetColumnName(string propertyName);
    public abstract string GetTableName(string typeName);

    public virtual string GetColumnName(MemberInfo member)
    {
        var colAttr = member.GetCustomAttribute<ColumnAttribute>();
        if (colAttr is not null)
            return colAttr.Name;
        return GetColumnName(member.Name);
    }

    public virtual string GetTableName(Type type)
    {
        var tableAttr = type.GetCustomAttribute<TableAttribute>();
        if (tableAttr is not null)
            return tableAttr.Name;
        return GetTableName(type.Name);
    }

    public virtual string? GetDatabaseName(Type type)
    {
        var tableAttr = type.GetCustomAttribute<TableAttribute>();
        return tableAttr?.Database;
    }

    private sealed partial class SnakeCaseNaming : ColumnNamingConvention
    {
        public override string GetColumnName(string propertyName) =>
            SnakeCaseRegex().Replace(propertyName, "$1_$2").ToLowerInvariant();

        public override string GetTableName(string typeName) =>
            SnakeCaseRegex().Replace(typeName, "$1_$2").ToLowerInvariant();

        [GeneratedRegex("([a-z0-9])([A-Z])")]
        private static partial Regex SnakeCaseRegex();
    }

    private sealed class ExactNaming : ColumnNamingConvention
    {
        public override string GetColumnName(string propertyName) => propertyName;
        public override string GetTableName(string typeName) => typeName;
    }
}

[AttributeUsage(AttributeTargets.Property)]
public class ColumnAttribute : Attribute
{
    public string Name { get; }
    public ColumnAttribute(string name) => Name = name;
}

[AttributeUsage(AttributeTargets.Class)]
public class TableAttribute : Attribute
{
    public string Name { get; }
    public string? Database { get; set; }
    public TableAttribute(string name) => Name = name;
}
