using Nido.Core.Abstractions;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Tasks;
using Nido.Infrastructure.Persistence.Migrations;
using Nido.Infrastructure.Seeding;
using Nido.Tests.Support;

namespace Nido.Tests.Infrastructure;

public sealed class DatabaseInfrastructureTests : IAsyncDisposable
{
    private readonly SqliteTestDatabase _db = new();

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task Migrator_CreatesSchemaAndSetsUserVersion()
    {
        var connection = await _db.Database.GetConnectionAsync();

        var version = await connection.ExecuteScalarAsync<int>("PRAGMA user_version;");
        var tables = await connection.QueryScalarsAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;");

        Assert.Equal(SchemaMigrator.LatestVersion, version);
        Assert.Equal(["completion_events", "memory_notes", "sync_state", "task_lists", "tasks"], tables);
    }

    [Fact]
    public async Task Migrator_IsIdempotent()
    {
        var connection = await _db.Database.GetConnectionAsync();

        await SchemaMigrator.MigrateAsync(connection);

        Assert.Equal(SchemaMigrator.LatestVersion, await connection.ExecuteScalarAsync<int>("PRAGMA user_version;"));
    }

    [Fact]
    public async Task Seeder_FillsEmptyDatabaseOnlyOnce()
    {
        var seeder = _db.Get<DemoDataSeeder>();

        Assert.True(await seeder.SeedIfEmptyAsync());
        Assert.False(await seeder.SeedIfEmptyAsync());

        var lists = await _db.Get<ITaskListRepository>().GetAllAsync();
        Assert.Equal(["Compras", "Casa", "Trabajo", "Salud"], lists.Select(l => l.Name));
    }

    [Fact]
    public async Task Seeder_ProducesAUsefulTodayAndHistory()
    {
        await _db.Get<DemoDataSeeder>().SeedIfEmptyAsync();

        var today = await new GetTodayUseCase(_db.Get<ITaskRepository>(), _db.Clock).ExecuteAsync();
        var answer = await new AskLastCompletionUseCase(_db.Get<ICompletionHistoryRepository>()).ExecuteAsync("¿Ya compré aceite?");

        Assert.NotEmpty(today.Overdue);
        Assert.NotEmpty(today.DueToday);
        Assert.NotEmpty(today.CompletedToday);
        Assert.Equal(LastCompletionStatus.Done, answer.Status);
        Assert.Equal(_db.Clock.GetUtcNow().AddDays(-3), answer.LastCompleted!.OccurredAt);
    }
}
