using System.Reflection;

namespace ClickHouseSharp.Migrations.Engine;

public static class MigrationDiscovery
{
    public static IReadOnlyList<MigrationBase> FromAssembly(Assembly assembly)
    {
        return assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(MigrationBase)) && !t.IsAbstract)
            .Select(t => (MigrationBase)Activator.CreateInstance(t)!)
            .OrderBy(m => m.Id)
            .ToList();
    }
}
