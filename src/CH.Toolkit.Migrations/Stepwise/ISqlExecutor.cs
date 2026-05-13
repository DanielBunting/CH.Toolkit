namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Single-method abstraction over a non-query SQL executor. Lets <see cref="StepwiseMigrationRunner"/>
/// be unit-tested with an in-memory fake instead of a real <c>DbConnection</c>.
/// </summary>
internal interface ISqlExecutor
{
    Task ExecuteAsync(string sql, CancellationToken ct);
}
