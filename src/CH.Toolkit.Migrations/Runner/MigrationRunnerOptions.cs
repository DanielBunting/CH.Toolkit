using CH.Toolkit.Schema;
using CH.Toolkit.Migrations.Diff;

namespace CH.Toolkit.Migrations.Runner;

public sealed record MigrationRunnerOptions
{
    public string Database { get; init; } = "default";
    internal DdlOptions DdlOptions { get; init; } = new();
    public SafetyPolicy SafetyPolicy { get; init; } = SafetyPolicy.Default;
    public IReadOnlyList<IMigrationHook> Hooks { get; init; } = [];
    public IReadOnlyList<ICustomOperationHandler> CustomOperationHandlers { get; init; } = [];
}
