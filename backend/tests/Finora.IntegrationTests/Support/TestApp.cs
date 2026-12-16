using Finora.Application.Common;
using Finora.Application.Workspaces;
using Finora.Domain.Workspaces;
using Finora.Infrastructure;
using Finora.Infrastructure.Identity;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Finora.IntegrationTests.Support;

/// <summary>Application services wired to the real database, with a controllable clock.</summary>
public sealed class TestApp : IAsyncDisposable
{
    /// <summary>2026-12-15 12:00 in America/Sao_Paulo.</summary>
    public static readonly DateTimeOffset DefaultNow = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _provider;

    private TestApp(ServiceProvider provider, FakeTimeProvider time)
    {
        _provider = provider;
        Time = time;
    }

    public FakeTimeProvider Time { get; }

    public DateOnly Today => new(2026, 12, 15);

    public static async Task<TestApp> CreateAsync(PostgresFixture fixture, Action<IServiceCollection>? configure = null)
    {
        await fixture.ResetAsync();
        var time = new FakeTimeProvider(DefaultNow);
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddFinoraInfrastructure(fixture.ConnectionString);
        services.AddSingleton<TimeProvider>(time);
        configure?.Invoke(services);
        return new TestApp(services.BuildServiceProvider(), time);
    }

    public async Task<Guid> NewUserAsync(string name = "Ana")
    {
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinoraDbContext>();
        var id = Guid.CreateVersion7();
        var email = $"{name.ToLowerInvariant()}-{id:N}@example.test";
        db.Users.Add(new AppUser { Id = id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(), DisplayName = name, CreatedAt = DefaultNow, SecurityStamp = Guid.NewGuid().ToString() });
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>User + personal workspace (Owner), like the registration flow.</summary>
    public async Task<Actor> NewWorkspaceAsync(string name = "Ana")
    {
        var userId = await NewUserAsync(name);
        await using var scope = _provider.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<RequestContext>();
        ctx.SetUser(userId);
        var ws = await scope.ServiceProvider.GetRequiredService<WorkspaceService>().CreateWorkspaceAsync(userId, $"Espaço de {name}", null, null, CancellationToken.None);
        return new Actor(this, userId, ws);
    }

    public async Task<Actor> AddMemberAsync(Actor owner, WorkspaceRole role, string name = "Bia")
    {
        var userId = await NewUserAsync(name);
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinoraDbContext>();
        db.Memberships.Add(Membership.Create(owner.WorkspaceId, userId, role, DefaultNow));
        await db.SaveChangesAsync();
        return new Actor(this, userId, owner.WorkspaceId);
    }

    /// <summary>Runs code in a fresh DI scope as the given user/workspace (role resolved from membership).</summary>
    public async Task<T> RunAsync<T>(Guid userId, Guid? workspaceId, Func<IServiceProvider, Task<T>> body)
    {
        await using var scope = _provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var ctx = sp.GetRequiredService<RequestContext>();
        ctx.SetUser(userId);
        ctx.CorrelationId = "test-" + Guid.NewGuid().ToString("N")[..8];
        if (workspaceId is { } ws)
        {
            var info = await sp.GetRequiredService<WorkspaceService>().ResolveAsync(userId, ws, CancellationToken.None)
                ?? throw new InvalidOperationException("not a member");
            ctx.SetWorkspace(info);
        }

        return await body(sp);
    }

    /// <summary>Unfiltered database access for assertions.</summary>
    public async Task<T> DbAsync<T>(Func<FinoraDbContext, Task<T>> body)
    {
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinoraDbContext>();
        return await body(db);
    }

    /// <summary>Runs queued background jobs synchronously (the API host runs them in a worker).</summary>
    public Task<int> DrainJobsAsync() => _provider.GetRequiredService<Finora.Application.Jobs.JobProcessor>().DrainAsync(CancellationToken.None);

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}

public sealed record Actor(TestApp App, Guid UserId, Guid WorkspaceId)
{
    public Task<T> Run<T>(Func<IServiceProvider, Task<T>> body) => App.RunAsync(UserId, WorkspaceId, body);

    public Task<T> Svc<TService, T>(Func<TService, Task<T>> body)
        where TService : notnull =>
        App.RunAsync(UserId, WorkspaceId, sp => body(sp.GetRequiredService<TService>()));
}
