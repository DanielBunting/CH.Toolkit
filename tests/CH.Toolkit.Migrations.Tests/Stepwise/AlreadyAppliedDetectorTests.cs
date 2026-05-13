using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Stepwise;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.Stepwise;

public class AlreadyAppliedDetectorTests
{
    private static readonly TableSchema DummyTable = new(
        "events",
        [new ColumnSchema("id", new ChUInt64())],
        new EngineSchema("MergeTree", OrderBy: ["id"]));

    private static readonly ColumnSchema DummyColumn = new("name", new ChString());

    [Theory]
    [InlineData("Code: 57. DB::Exception: Table test.events already exists.")]
    [InlineData("DB::Exception: events already exists")]
    [InlineData("ERROR: relation already exists")]
    public void CreateTable_AlreadyExistsError_IsRecognised(string message)
    {
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception(message), new CreateTableOp(DummyTable))
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("Code: 44. DB::Exception: Cannot add column `name`: column with this name already exists")]
    [InlineData("column already exists")]
    public void AddColumn_AlreadyExistsError_IsRecognised(string message)
    {
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception(message), new AddColumnOp("events", DummyColumn))
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("Code: 60. DB::Exception: Table test.events doesn't exist.")]
    [InlineData("Unknown table test.events")]
    [InlineData("does not exist")]
    public void DropTable_NotFoundError_IsRecognised(string message)
    {
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception(message), new DropTableOp("events"))
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("Code: 16. DB::Exception: There is no column with name 'foo' in table")]
    [InlineData("Wrong column name")]
    [InlineData("doesn't exist")]
    public void DropColumn_NotFoundError_IsRecognised(string message)
    {
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception(message), new DropColumnOp("events", "foo"))
            .Should().BeTrue();
    }

    [Fact]
    public void AddIndex_AlreadyExistsError_IsRecognised()
    {
        var op = new AddIndexOp("events", new SkippingIndexDef("idx", "country", "bloom_filter(0.01)", 4));
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception("Index 'idx' already exists"), op)
            .Should().BeTrue();
    }

    [Fact]
    public void RenameColumn_SourceMissingError_IsRecognised()
    {
        // ClickHouse has no IF EXISTS for RENAME COLUMN. If the source is gone, assume it
        // was already renamed on a previous attempt.
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(
                new Exception("There is no column with name 'old_name' in table"),
                new RenameColumnOp("events", "old_name", "new_name"))
            .Should().BeTrue();
    }

    [Fact]
    public void UnrecognizedErrorMessage_DoesNotMatch()
    {
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(
                new Exception("Code: 999. Some completely unrelated transient failure"),
                new CreateTableOp(DummyTable))
            .Should().BeFalse();
    }

    [Fact]
    public void RawSqlOp_NeverMatches_RegardlessOfMessage()
    {
        // Raw SQL is opaque — the detector can't know which conditions are recoverable.
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(
                new Exception("anything already exists"),
                new RawSqlOp("INSERT INTO events VALUES (1)"))
            .Should().BeFalse();
    }

    [Fact]
    public void DropTableOp_AlreadyExistsMessage_DoesNotMatch()
    {
        // Cross-pattern guard: a "already exists" error during a DROP doesn't make sense and
        // we should not silently swallow it.
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(new Exception("already exists"), new DropTableOp("events"))
            .Should().BeFalse();
    }

    [Fact]
    public void NullExceptionMessage_IsHandledGracefully()
    {
        // Some exception types have null messages. The detector should not throw.
        var ex = new TestException(message: null);
        AlreadyAppliedDetector
            .IsBenignAlreadyAppliedError(ex, new CreateTableOp(DummyTable))
            .Should().BeFalse();
    }

    private sealed class TestException : Exception
    {
        public TestException(string? message) : base(message ?? "") { }
    }
}
