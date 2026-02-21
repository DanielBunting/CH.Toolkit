namespace ClickHouseSharp.Query;

public interface IClickHouseQueryable<out T> : IOrderedQueryable<T>
{
    string ToSql();
}
