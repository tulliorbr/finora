using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Finora.Api.Tests;

/// <summary>API host against a real PostgreSQL 17 container (SPEC-018).</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("finora_api").WithUsername("finora").WithPassword("finora").Build();

    public int SqlCommands => Volatile.Read(ref _sqlCommands);

    public const string WebhookSecret = "segredo-de-teste-simulado";

    /// <summary>Small export limit so the over-limit path is reachable in tests (BR-015-23).</summary>
    public const int ExportMaxRows = 5;

    private int _sqlCommands;

    /// <summary>Every log line written by the host (message, exception and scopes), for AC-016-11.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Logs { get; } = new();

    public void ResetSqlCount() => Volatile.Write(ref _sqlCommands, 0);

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FinoraDbContext>().Database.MigrateAsync();
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Finora", _db.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("RateLimits:Scale", "1000");
        builder.UseSetting("Webhooks:SandboxBank:Secret", WebhookSecret);
        builder.UseSetting("Jobs:PollMilliseconds", "50");
        builder.ConfigureLogging(l =>
        {
            l.AddProvider(new CapturingLoggerProvider(Logs));
            l.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Information);
        });
        builder.ConfigureServices(s =>
        {
            s.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(new CountingInterceptor(this));
            s.AddSingleton(new Application.Exports.ExportLimits { MaxRows = ExportMaxRows });
        });
    }

    internal void Increment() => Interlocked.Increment(ref _sqlCommands);

    public async Task<ApiClient> NewUserAsync(string name = "Ana")
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var api = new ApiClient(client);
        var email = $"{name.ToLowerInvariant()}.{Guid.NewGuid():N}@example.test";
        var password = "Uma-Senha-Longa-9" + Guid.NewGuid().ToString("N")[..6]; // BR-016-01: upper, lower, digit, symbol
        (await api.PostJsonAsync("/api/auth/register", new { displayName = name, email, password })).EnsureSuccessStatusCode();
        (await api.PostJsonAsync("/api/auth/login", new { email, password })).EnsureSuccessStatusCode();
        await api.RefreshCsrfAsync(); // token is bound to the authenticated identity
        var viewer = await api.GraphQLAsync("{ viewer { id workspaces { workspaceId role } } }");
        api.WorkspaceId = viewer["data"]!["viewer"]!["workspaces"]![0]!["workspaceId"]!.GetValue<string>();
        api.Email = email;
        api.Password = password;
        return api;
    }
}

internal sealed class CapturingLoggerProvider(System.Collections.Concurrent.ConcurrentQueue<string> sink) : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ISupportExternalScope
{
    private Microsoft.Extensions.Logging.IExternalScopeProvider _scopes = new Microsoft.Extensions.Logging.LoggerExternalScopeProvider();

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void SetScopeProvider(Microsoft.Extensions.Logging.IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class Logger(CapturingLoggerProvider owner, string category) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var line = new System.Text.StringBuilder($"{logLevel} {category}: {formatter(state, exception)} {state}");
            owner._scopes.ForEachScope((scope, sb) => sb.Append(" | ").Append(scope), line);
            if (exception is not null)
            {
                line.Append(' ').Append(exception);
            }

            owner.sink_.Enqueue(line.ToString());
        }
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<string> sink_ = sink;
}

internal sealed class CountingInterceptor(ApiFactory factory) : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData, Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (!command.CommandText.Contains("background_jobs", StringComparison.Ordinal))
        {
            factory.Increment(); // the job worker polls concurrently; only request SQL is counted
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

public sealed class ApiClient(HttpClient http)
{
    public HttpClient Http { get; } = http;

    public string? WorkspaceId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    private string? _csrf;

    public async Task RefreshCsrfAsync()
    {
        var r = await Http.GetFromJsonAsync<JsonObject>("/api/auth/antiforgery");
        _csrf = r!["token"]!.GetValue<string>();
    }

    public async Task<HttpResponseMessage> PostJsonAsync(string url, object body)
    {
        if (_csrf is null)
        {
            await RefreshCsrfAsync();
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add("X-CSRF-TOKEN", _csrf);
        return await Http.SendAsync(req);
    }

    public async Task<HttpResponseMessage> RawGraphQLAsync(string query, object? variables = null, bool preflight = true, string? workspace = "")
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/graphql") { Content = JsonContent.Create(new { query, variables }) };
        if (preflight)
        {
            req.Headers.Add("GraphQL-Preflight", "1");
        }

        var ws = workspace == "" ? WorkspaceId : workspace;
        if (ws is not null)
        {
            req.Headers.Add("Finora-Workspace-Id", ws);
        }

        return await Http.SendAsync(req);
    }

    public async Task<JsonNode> GraphQLAsync(string query, object? variables = null, string? workspace = "")
    {
        var res = await RawGraphQLAsync(query, variables, true, workspace);
        var text = await res.Content.ReadAsStringAsync();
        return JsonNode.Parse(text) ?? throw new InvalidOperationException(text);
    }

    /// <summary>Runs a query/mutation and fails on any error, returning <c>data</c>.</summary>
    public async Task<JsonNode> OkAsync(string query, object? variables = null)
    {
        var json = await GraphQLAsync(query, variables);
        Assert.True(json["errors"] is null, json.ToJsonString());
        return json["data"]!;
    }

    public static string Code(JsonNode json) => json["errors"]?[0]?["extensions"]?["code"]?.GetValue<string>() ?? throw new InvalidOperationException(json.ToJsonString());
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
