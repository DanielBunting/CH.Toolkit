using System.Reflection;
using CH.Toolkit.Schema.Snapshots;

namespace CH.Toolkit.Migrations.Snapshots;

/// <summary>
/// Reflective discovery of <see cref="SchemaSnapshot"/> subclasses in a user assembly.
/// </summary>
/// <remarks>
/// Mirrors <see cref="Engine.MigrationDiscovery"/>. Generated snapshot files inherit
/// <see cref="SchemaSnapshot"/>; this class loads them, instantiates each one, and groups by
/// database so callers can ask "what is the latest snapshot for database X?".
/// </remarks>
public static class SnapshotDiscovery
{
    /// <summary>
    /// Returns every <see cref="SchemaSnapshot"/> instance defined in the assembly, ordered by
    /// <see cref="SchemaSnapshot.MigrationId"/> ascending.
    /// </summary>
    public static IReadOnlyList<SchemaSnapshot> FromAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(SchemaSnapshot)) && !t.IsAbstract)
            .Select(t => (SchemaSnapshot)Activator.CreateInstance(t)!)
            .OrderBy(s => s.MigrationId, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Returns the latest snapshot per database in <paramref name="assembly"/>, where "latest"
    /// is the snapshot with the highest <see cref="SchemaSnapshot.MigrationId"/> for that database.
    /// </summary>
    public static IReadOnlyDictionary<string, SchemaSnapshot> LatestPerDatabase(Assembly assembly)
    {
        var all = FromAssembly(assembly);
        var latest = new Dictionary<string, SchemaSnapshot>(StringComparer.Ordinal);
        foreach (var snapshot in all)
        {
            // Already ordered ascending; later writes overwrite earlier ones, leaving the highest.
            latest[snapshot.DatabaseName] = snapshot;
        }
        return latest;
    }

    /// <summary>
    /// Returns the latest snapshot for the specified database, or <c>null</c> if none exists.
    /// </summary>
    public static SchemaSnapshot? LatestForDatabase(Assembly assembly, string databaseName)
    {
        ArgumentException.ThrowIfNullOrEmpty(databaseName);
        return LatestPerDatabase(assembly).TryGetValue(databaseName, out var snap) ? snap : null;
    }
}
