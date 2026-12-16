using Finora.Application;
using Finora.Application.Abstractions;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFinoraInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<FinoraDbContext>((sp, o) =>
        {
            Configure(o, connectionString);
            o.AddInterceptors(sp.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>());
            o.AddInterceptors(sp.GetRequiredService<SlowCommandInterceptor>());
        });
        services.AddSingleton<SlowCommandInterceptor>();
        services.AddScoped<IFinoraDb>(sp => sp.GetRequiredService<FinoraDbContext>());
        services.AddScoped<ILedgerStore, LedgerStore>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<Application.Jobs.IJobStore, JobStore>();
        services.AddFinoraApplication();
        return services;
    }

    public static void Configure(DbContextOptionsBuilder o, string connectionString) =>
        o.UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention();
}

internal sealed class UserDirectory(FinoraDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToArray();
        return await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new UserSummary(u.Id, u.DisplayName, u.Email ?? string.Empty))
            .ToDictionaryAsync(u => u.Id, ct);
    }

    public async Task<UserSummary?> FindByEmailAsync(string email, CancellationToken ct)
    {
        var normalized = email.Trim().ToUpperInvariant();
        return await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized)
            .Select(u => new UserSummary(u.Id, u.DisplayName, u.Email ?? string.Empty))
            .SingleOrDefaultAsync(ct);
    }
}

/// <summary>Design-time factory for `dotnet ef` (no tenant).</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<FinoraDbContext>
{
    public FinoraDbContext CreateDbContext(string[] args)
    {
        var b = new DbContextOptionsBuilder<FinoraDbContext>();
        DependencyInjection.Configure(b, Environment.GetEnvironmentVariable("FINORA_DB") ?? "Host=localhost;Database=finora;Username=finora;Password=finora");
        return new FinoraDbContext(b.Options, new Application.Common.RequestContext());
    }
}
