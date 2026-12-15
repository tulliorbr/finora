using Finora.Infrastructure;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: CaptureConsole]

namespace Finora.IntegrationTests.Support;

/// <summary>One real PostgreSQL 17 container per test assembly (SPEC-018 §2). Migrations applied once.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("finora_test")
        .WithUsername("finora")
        .WithPassword("finora")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        var options = new DbContextOptionsBuilder<FinoraDbContext>();
        DependencyInjection.Configure(options, ConnectionString);
        await using var db = new FinoraDbContext(options.Options, new Application.Common.RequestContext());
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>TRUNCATE bypasses the row-level append-only triggers, which is intended for tests only.</summary>
    public async Task ResetAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var list = new NpgsqlCommand(
            "select string_agg(format('%I', tablename), ', ') from pg_tables where schemaname = 'public' and tablename <> '__ef_migrations_history'", conn);
        var tables = (string)(await list.ExecuteScalarAsync())!;
        await using var truncate = new NpgsqlCommand($"truncate {tables} restart identity cascade", conn);
        await truncate.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
