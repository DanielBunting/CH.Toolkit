namespace ClickHouseSharp.Migrations;

public abstract class MigrationBase
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract void Up(MigrationBuilder builder);
    public abstract void Down(MigrationBuilder builder);
}
