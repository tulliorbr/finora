using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Finora.Api.Tests;

/// <summary>
/// AC-016-11 / AC-017-02 (NFR-SEC-07, NFR-OBS-04): logs never contain passwords, cookies, e-mails, monetary values
/// or descriptions. Drives the main flows (auth success and failure, financial mutation, import, export, errors)
/// with distinctive SIMULATED values, then scans every captured log line of the host.
/// </summary>
[Collection(ApiCollection.Name)]
public class LogScanTests(ApiFactory factory)
{
    private const string SecretDescription = "Descricao-Sigilosa-7Q2";
    private const string SecretAmount = "4321.87";

    [Fact]
    [Trait("AC", "AC-016-11")]
    [Trait("AC", "AC-017-02")]
    public async Task Logs_contain_no_secrets_personal_data_or_amounts()
    {
        var api = await factory.NewUserAsync("Logscan");

        // Failed login with a distinctive wrong password.
        var jar = new System.Net.CookieContainer();
        var anon = new ApiClient(factory.CreateDefaultClient(new Uri("https://localhost"), new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler(jar)));
        const string wrongPassword = "senha-errada-distinta-9X4";
        await anon.PostJsonAsync("/api/auth/login", new { email = api.Email, password = wrongPassword });

        // Session and antiforgery cookie values as the browser holds them.
        (await anon.PostJsonAsync("/api/auth/login", new { email = api.Email, password = api.Password })).EnsureSuccessStatusCode();
        var cookies = jar.GetAllCookies().Select(c => c.Value).Where(v => v.Length > 20).ToList();
        Assert.NotEmpty(cookies);

        // Financial mutation with known description and amount, then a domain error that echoes neither.
        var acc = (await api.OkAsync("mutation($k: UUID!) { createAccount(input: { idempotencyKey: $k, name: \"Corrente\", type: CHECKING, initialBalance: \"0\" }) { financialAccount { id } } }", new { k = Guid.NewGuid() }))["createAccount"]!["financialAccount"]!["id"]!.GetValue<string>();
        var cat = (await api.OkAsync("{ categories(kind: EXPENSE) { id } }"))["categories"]![0]!["id"]!.GetValue<string>();
        await api.OkAsync("""
            mutation($k: UUID!, $a: UUID!, $c: UUID!, $d: String!, $v: Decimal!) {
              createTransaction(input: { idempotencyKey: $k, type: EXPENSE, status: SETTLED, description: $d, amount: $v, accountId: $a, categoryId: $c }) { transaction { id } }
            }
            """, new { k = Guid.NewGuid(), a = acc, c = cat, d = SecretDescription, v = SecretAmount });
        await api.RawGraphQLAsync("mutation($a: UUID!, $c: UUID!, $d: String!) { createTransaction(input: { idempotencyKey: \"00000000-0000-0000-0000-000000000000\", type: EXPENSE, status: SETTLED, description: $d, amount: \"-1\", accountId: $a, categoryId: $c }) { errors { __typename } } }", new { a = acc, c = cat, d = SecretDescription });

        // Import upload (parsed by a background job) containing the same secrets.
        var csrf = (await api.Http.GetFromJsonAsync<JsonObject>("/api/auth/antiforgery"))!["token"]!.GetValue<string>();
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new StringContent(acc), "accountId");
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"Data;Descrição;Valor\n01/11/2026;{SecretDescription};-4321,87\n"));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
            form.Add(file, "file", "extrato.csv");
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/imports") { Content = form };
            req.Headers.Add("X-CSRF-TOKEN", csrf);
            req.Headers.Add("Finora-Workspace-Id", api.WorkspaceId);
            Assert.Equal(System.Net.HttpStatusCode.Accepted, (await api.Http.SendAsync(req)).StatusCode);
        }

        // Export (streams descriptions and amounts).
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/exports/transactions.csv"))
        {
            req.Headers.Add("Finora-Workspace-Id", api.WorkspaceId);
            (await api.Http.SendAsync(req)).EnsureSuccessStatusCode();
        }

        await Task.Delay(500); // let the job worker log whatever it logs
        var logs = factory.Logs.ToArray();
        Assert.NotEmpty(logs);
        string[] forbidden = [api.Password, wrongPassword, api.Email, SecretDescription, SecretAmount, "4321,87", .. cookies];
        foreach (var secret in forbidden)
        {
            var leak = logs.FirstOrDefault(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase));
            Assert.True(leak is null, $"log leaks a sensitive value: {leak?[..Math.Min(leak.Length, 300)]}");
        }
    }
}
