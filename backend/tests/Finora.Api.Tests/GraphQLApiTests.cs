using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using HotChocolate.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Api.Tests;

[Collection(ApiCollection.Name)]
public class GraphQLApiTests(ApiFactory factory)
{
    private const string CreateAccount = """
        mutation($key: UUID!, $name: String!, $balance: Decimal!) {
          createAccount(input: { idempotencyKey: $key, name: $name, type: CHECKING, initialBalance: $balance }) {
            financialAccount { id name currentBalance version }
            errors { __typename ... on Error { code message } ... on ValidationError { field } }
          }
        }
        """;

    private const string CreateExpense = """
        mutation($key: UUID!, $account: UUID!, $category: UUID!, $amount: Decimal!) {
          createTransaction(input: { idempotencyKey: $key, type: EXPENSE, status: SETTLED, description: "Mercado", amount: $amount, accountId: $account, categoryId: $category }) {
            transaction { id amount status account { currentBalance } }
            errors { __typename ... on Error { code message } }
          }
        }
        """;

    private static async Task<string> NewAccount(ApiClient api, string name = "Conta Corrente", string balance = "1000.00")
    {
        var data = await api.OkAsync(CreateAccount, new { key = Guid.NewGuid(), name, balance });
        Assert.Equal(0, data["createAccount"]!["errors"]?.AsArray().Count ?? 0);
        return data["createAccount"]!["financialAccount"]!["id"]!.GetValue<string>();
    }

    private static async Task<string> Category(ApiClient api, string name)
    {
        var data = await api.OkAsync("{ categories(kind: EXPENSE) { id name } }");
        return data["categories"]!.AsArray().First(c => c!["name"]!.GetValue<string>() == name)!["id"]!.GetValue<string>();
    }

    [Fact]
    [Trait("AC", "AC-012-01")]
    public async Task Schema_snapshot_matches_versioned_file()
    {
        var executor = await factory.Services.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();
        var sdl = executor.Schema.ToString().ReplaceLineEndings("\n").Trim() + "\n";
        var path = Path.Combine(FindBackendRoot(), "schema.graphql");
        if (Environment.GetEnvironmentVariable("UPDATE_SCHEMA_SNAPSHOT") == "1" || !File.Exists(path))
        {
            await File.WriteAllTextAsync(path, sdl);
        }

        var expected = (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n");
        Assert.True(expected == sdl, "schema.graphql está desatualizado: rode os testes com UPDATE_SCHEMA_SNAPSHOT=1 e revise o diff (breaking changes).");
    }

    [Fact]
    [Trait("AC", "AC-009-01")]
    public async Task End_to_end_create_account_and_expense_returns_decimal_strings()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        var data = await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "123.45" });
        var tx = data["createTransaction"]!["transaction"]!;
        Assert.Equal("123.45", tx["amount"]!.GetValue<string>());
        Assert.Equal("876.55", tx["account"]!["currentBalance"]!.GetValue<string>());
        Assert.Equal("SETTLED", tx["status"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-012-05")]
    public async Task Decimal_sent_as_number_is_rejected()
    {
        var api = await factory.NewUserAsync();
        var json = await api.GraphQLAsync(CreateAccount, new { key = Guid.NewGuid(), name = "X", balance = 10.5 });
        Assert.NotNull(json["errors"]);
        Assert.Null(json["data"]?["createAccount"]);
    }

    [Fact]
    [Trait("AC", "AC-012-02")]
    public async Task Query_deeper_than_ten_levels_is_rejected()
    {
        var api = await factory.NewUserAsync();
        var json = await api.GraphQLAsync("{ categories { parent { parent { parent { parent { parent { parent { parent { parent { parent { parent { id } } } } } } } } } } } }");
        // HC16 validation errors bypass error filters; AC-012-02 accepts the server's equivalent signal.
        Assert.Null(json["data"]);
        Assert.Contains(json["errors"]!.AsArray(), e => e!["extensions"]?["allowedExecutionDepth"]?.GetValue<int>() == 10);
    }

    [Fact]
    [Trait("AC", "AC-012-03")]
    [Trait("AC", "AC-009-17")]
    public async Task Page_size_above_one_hundred_is_rejected()
    {
        var api = await factory.NewUserAsync();
        var json = await api.GraphQLAsync("{ transactions(first: 101) { edges { node { id } } } }");
        Assert.Equal("PAGE_SIZE_EXCEEDED", ApiClient.Code(json));
    }

    [Fact]
    [Trait("AC", "AC-003-02")]
    public async Task Accounts_and_statement_use_a_constant_number_of_queries()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        const string accounts = "{ accounts(first: 100) { edges { node { id name currentBalance } } } }";
        const string statement = """
            query($id: UUID!, $from: LocalDate!, $to: LocalDate!) {
              account(id: $id) { statement(from: $from, to: $to, first: 100) { summary { closingBalance } edges { node { amount runningBalance counterpartName } } } }
            }
            """;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var vars = new { id = acc, from = today.AddDays(-30).ToString("yyyy-MM-dd"), to = today.AddDays(1).ToString("yyyy-MM-dd") };
        await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "1.00" });

        factory.ResetSqlCount();
        await api.OkAsync(accounts);
        var accountsFew = factory.SqlCommands;
        factory.ResetSqlCount();
        await api.OkAsync(statement, vars);
        var statementFew = factory.SqlCommands;

        for (var i = 0; i < 10; i++)
        {
            await NewAccount(api, $"Conta extra {i}");
            await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "1.00" });
            await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "1.00" });
        }

        factory.ResetSqlCount();
        var a = await api.OkAsync(accounts);
        Assert.Equal(11, a["accounts"]!["edges"]!.AsArray().Count);
        Assert.Equal(accountsFew, factory.SqlCommands);
        factory.ResetSqlCount();
        var st = await api.OkAsync(statement, vars);
        Assert.True(st["account"]!["statement"]!["edges"]!.AsArray().Count >= 21);
        Assert.Equal(statementFew, factory.SqlCommands);
    }

    [Fact]
    [Trait("AC", "AC-012-04")]
    [Trait("AC", "AC-003-02")]
    public async Task Listing_transactions_with_relations_uses_constant_number_of_queries()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        const string q = "{ transactions(first: 100) { edges { node { id account { name currentBalance } category { name parent { name } } createdBy { displayName } } } pageInfo { hasNextPage } } }";

        await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "1.00" });
        factory.ResetSqlCount();
        await api.OkAsync(q);
        var few = factory.SqlCommands;

        for (var i = 0; i < 30; i++)
        {
            await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "1.00" });
        }

        factory.ResetSqlCount();
        var data = await api.OkAsync(q);
        Assert.Equal(31, data["transactions"]!["edges"]!.AsArray().Count);
        Assert.Equal(few, factory.SqlCommands);
        Assert.True(factory.SqlCommands <= 8, $"{factory.SqlCommands} SQL commands");
    }

    [Fact]
    [Trait("AC", "AC-016-12")]
    public async Task GraphQL_without_preflight_header_is_rejected()
    {
        var api = await factory.NewUserAsync();
        var res = await api.RawGraphQLAsync("{ viewer { id } }", preflight: false);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorized()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var api = new ApiClient(client);
        var res = await api.RawGraphQLAsync("{ viewer { id } }", workspace: null);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    [Trait("AC", "AC-016-08")]
    public async Task Other_workspace_header_is_not_found_and_missing_header_requires_workspace()
    {
        var ana = await factory.NewUserAsync("Ana");
        var bia = await factory.NewUserAsync("Bia");
        var json = await ana.GraphQLAsync("{ accounts { edges { node { id } } } }", workspace: bia.WorkspaceId);
        Assert.Equal("NOT_FOUND", ApiClient.Code(json));
        var none = await ana.GraphQLAsync("{ accounts { edges { node { id } } } }", workspace: null);
        Assert.Equal("WORKSPACE_REQUIRED", ApiClient.Code(none));
    }

    [Fact]
    public async Task Domain_errors_are_returned_in_the_payload_with_stable_codes()
    {
        var api = await factory.NewUserAsync();
        var data = await api.OkAsync(CreateAccount, new { key = Guid.NewGuid(), name = "Conta", balance = "10.001" });
        var err = data["createAccount"]!["errors"]![0]!;
        Assert.Equal("ValidationError", err["__typename"]!.GetValue<string>());
        Assert.Equal("INVALID_MONEY_SCALE", err["code"]!.GetValue<string>());

        await NewAccount(api, "Duplicada");
        var dup = await api.OkAsync(CreateAccount, new { key = Guid.NewGuid(), name = "duplicada", balance = "0" });
        Assert.Equal("BusinessRuleError", dup["createAccount"]!["errors"]![0]!["__typename"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-011-08")]
    public async Task Idempotent_replay_over_http_has_single_effect()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        var key = Guid.NewGuid();
        var a = await api.OkAsync(CreateExpense, new { key, account = acc, category = cat, amount = "10.00" });
        var b = await api.OkAsync(CreateExpense, new { key, account = acc, category = cat, amount = "10.00" });
        Assert.Equal(a["createTransaction"]!["transaction"]!["id"]!.GetValue<string>(), b["createTransaction"]!["transaction"]!["id"]!.GetValue<string>());
        var bal = await api.OkAsync("query($id: UUID!) { account(id: $id) { currentBalance } }", new { id = acc });
        Assert.Equal("990.00", bal["account"]!["currentBalance"]!.GetValue<string>());

        var reused = await api.OkAsync(CreateExpense, new { key, account = acc, category = cat, amount = "11.00" });
        Assert.Equal("IdempotencyKeyReusedError", reused["createTransaction"]!["errors"]![0]!["__typename"]!.GetValue<string>());
    }

    [Fact]
    public async Task Dashboard_and_reports_resolve()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        await api.OkAsync(CreateExpense, new { key = Guid.NewGuid(), account = acc, category = cat, amount = "40.00" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var data = await api.OkAsync("""
            query($from: LocalDate!, $to: LocalDate!) {
              dashboardSummary { balance { total } month { expenses result } openUntilMonthEnd { payableCount } lastSixMonths { year month closingBalance } }
              cashFlow(from: $from, to: $to, granularity: DAY) { buckets { start inflows outflows closingBalance } }
              financialReport(filter: { from: $from, to: $to }) { totals { expenses } byCategory { expenses { name amount percentage } } }
            }
            """, new { from = today.AddDays(-2).ToString("yyyy-MM-dd"), to = today.ToString("yyyy-MM-dd") });
        Assert.Equal("960.00", data["dashboardSummary"]!["balance"]!["total"]!.GetValue<string>());
        Assert.Equal("40.00", data["financialReport"]!["totals"]!["expenses"]!.GetValue<string>());
        Assert.Equal("100.00", data["financialReport"]!["byCategory"]!["expenses"]![0]!["percentage"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-013-05")]
    public async Task Csv_export_uses_excel_br_format_and_neutralizes_formulas()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        await api.OkAsync("""
            mutation($key: UUID!, $account: UUID!, $category: UUID!) {
              createTransaction(input: { idempotencyKey: $key, type: EXPENSE, status: SETTLED, description: "=HYPERLINK(1)", amount: "1234.50", accountId: $account, categoryId: $category }) { transaction { id } }
            }
            """, new { key = Guid.NewGuid(), account = acc, category = cat });
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/exports/transactions.csv");
        req.Headers.Add("Finora-Workspace-Id", api.WorkspaceId);
        var res = await api.Http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var text = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("id;tipo;status;descricao;", text, StringComparison.Ordinal);
        Assert.Contains(";'=HYPERLINK(1);", text, StringComparison.Ordinal);
        Assert.Contains(";1234,50;", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("SPEC", "SPEC-013")]
    public async Task OpenApi_document_lists_rest_endpoints_in_development()
    {
        var api = await factory.NewUserAsync();
        var doc = (await api.Http.GetFromJsonAsync<JsonObject>("/openapi/v1.json"))!;
        var paths = doc["paths"]!.AsObject().Select(p => p.Key).ToList();
        Assert.Contains("/api/auth/login", paths);
        Assert.Contains("/api/exports/transactions.csv", paths);
    }

    [Fact]
    [Trait("NFR", "NFR-SEC-04")]
    public async Task Graphql_body_over_256_kb_is_rejected()
    {
        var api = await factory.NewUserAsync();
        var padding = new string(' ', (int)Program.GraphQLMaxBodyBytes);
        var res = await api.RawGraphQLAsync("{ viewer { workspaces { workspaceId } } }" + padding);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
        var ok = await api.RawGraphQLAsync("{ viewer { workspaces { workspaceId } } }" + new string(' ', 200 * 1024));
        Assert.True(ok.StatusCode == HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
    }

    [Fact]
    [Trait("NFR", "NFR-OBS-03")]
    public async Task Graphql_errors_carry_the_trace_id()
    {
        var api = await factory.NewUserAsync();
        var res = await api.RawGraphQLAsync("{ transactions(first: 1000) { edges { node { id } } } }");
        var body = (await res.Content.ReadFromJsonAsync<JsonObject>())!;
        var traceId = body["errors"]![0]!["extensions"]!["traceId"]!.GetValue<string>();
        Assert.Matches("^[0-9a-f]{32}$", traceId);

        // Validation errors (unknown field) bypass HC error filters: the trace travels in the response header.
        var invalid = await api.RawGraphQLAsync("{ viewer { naoExiste } }");
        Assert.Matches("^[0-9a-f]{32}$", invalid.Headers.GetValues("Finora-Trace-Id").Single());
    }

    [Fact]
    [Trait("BR", "BR-015-23")]
    public async Task Csv_export_over_limit_returns_422_instead_of_a_truncated_stream()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var cat = await Category(api, "Mercado");
        for (var i = 0; i <= ApiFactory.ExportMaxRows; i++)
        {
            await api.OkAsync("""
                mutation($key: UUID!, $account: UUID!, $category: UUID!) {
                  createTransaction(input: { idempotencyKey: $key, type: EXPENSE, status: SETTLED, description: "Compra", amount: "1.00", accountId: $account, categoryId: $category }) { transaction { id } }
                }
                """, new { key = Guid.NewGuid(), account = acc, category = cat });
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/exports/transactions.csv");
        req.Headers.Add("Finora-Workspace-Id", api.WorkspaceId);
        var res = await api.Http.SendAsync(req);
        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.Equal("EXPORT_TOO_LARGE", (await res.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-016-02")]
    [Trait("AC", "AC-013-01")]
    public async Task Login_failures_are_generic_and_lock_out_after_five_attempts()
    {
        var api = await factory.NewUserAsync();
        var anon = new ApiClient(factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }));
        var unknown = await anon.PostJsonAsync("/api/auth/login", new { email = "ninguem@example.test", password = "qualquer senha longa" });
        var wrong = await anon.PostJsonAsync("/api/auth/login", new { email = api.Email, password = "senha errada muito longa" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(
            (await unknown.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>(),
            (await wrong.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>());

        for (var i = 0; i < 4; i++)
        {
            await anon.PostJsonAsync("/api/auth/login", new { email = api.Email, password = "senha errada muito longa" });
        }

        var locked = await anon.PostJsonAsync("/api/auth/login", new { email = api.Email, password = api.Password });
        Assert.Equal("AUTH_LOCKED_OUT", (await locked.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-013-02")]
    public async Task Rest_mutation_without_antiforgery_token_is_rejected()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email = "a@b.c", password = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Health_endpoints_respond()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Finora.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("backend root not found");
    }
}
