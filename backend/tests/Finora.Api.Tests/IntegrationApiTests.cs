using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Finora.Api.Http;

namespace Finora.Api.Tests;

[Collection(ApiCollection.Name)]
public class IntegrationApiTests(ApiFactory factory)
{
    private static async Task<string> NewAccount(ApiClient api, string balance = "0")
    {
        var data = await api.OkAsync("mutation($k: UUID!, $b: Decimal!) { createAccount(input: { idempotencyKey: $k, name: \"Corrente\", type: CHECKING, initialBalance: $b }) { financialAccount { id } } }", new { k = Guid.NewGuid(), b = balance });
        return data["createAccount"]!["financialAccount"]!["id"]!.GetValue<string>();
    }

    private static async Task<HttpResponseMessage> Upload(ApiClient api, string accountId, byte[] content, string name = "extrato.csv")
    {
        await api.RefreshCsrfAsync();
        var csrf = (await api.Http.GetFromJsonAsync<JsonObject>("/api/auth/antiforgery"))!["token"]!.GetValue<string>();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(accountId), "accountId");
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", name);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/imports") { Content = form };
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        req.Headers.Add("Finora-Workspace-Id", api.WorkspaceId);
        return await api.Http.SendAsync(req);
    }

    private static async Task<JsonNode> WaitImport(ApiClient api, string id, string status)
    {
        for (var i = 0; i < 200; i++)
        {
            var data = await api.OkAsync("query($id: UUID!) { import(id: $id) { id status version error summary { total new invalid included } detected { separator header } rows(first: 50) { totalCount nodes { lineNumber amount classification include category { name } } } } }", new { id });
            if (data["import"]!["status"]!.GetValue<string>() == status)
            {
                return data["import"]!;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"import {id} never reached {status}");
    }

    [Fact]
    [Trait("AC", "AC-014-01")]
    public async Task Full_import_flow_over_http()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api, "100.00");
        var csv = "Data;Descrição;Valor\n01/12/2026;Salário Fictício;1.000,00\n02/12/2026;Mercado Simulado;-250,10\n31/02/2026;Data ruim;-1,00\n";
        var res = await Upload(api, acc, Encoding.UTF8.GetBytes(csv));
        Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);
        var importId = (await res.Content.ReadFromJsonAsync<JsonObject>())!["importId"]!.GetValue<string>();

        var parsed = await WaitImport(api, importId, "PARSED");
        Assert.Equal(";", parsed["detected"]!["separator"]!.GetValue<string>());

        var mapped = await api.OkAsync("""
            mutation($id: UUID!, $v: Int!) {
              setImportMapping(input: { importId: $id, expectedVersion: $v, saveProfile: true,
                mapping: { dateColumn: 0, dateFormat: "dd/MM/yyyy", amountColumn: 2, decimalSeparator: ",", thousandsSeparator: ".", descriptionColumns: [1] } }) {
                importBatch { status } errors { __typename ... on Error { code message } }
              }
            }
            """, new { id = importId, v = parsed["version"]!.GetValue<int>() });
        Assert.Equal("VALIDATING", mapped["setImportMapping"]!["importBatch"]!["status"]!.GetValue<string>());

        var preview = await WaitImport(api, importId, "PREVIEW_READY");
        Assert.Equal(3, preview["summary"]!["total"]!.GetValue<int>());
        Assert.Equal(1, preview["summary"]!["invalid"]!.GetValue<int>());
        Assert.Equal(2, preview["summary"]!["included"]!.GetValue<int>());

        var confirmed = await api.OkAsync("mutation($id: UUID!, $v: Int!, $k: UUID!) { confirmImport(input: { importId: $id, expectedVersion: $v, idempotencyKey: $k }) { importBatch { status } } }",
            new { id = importId, v = preview["version"]!.GetValue<int>(), k = Guid.NewGuid() });
        Assert.Equal("IMPORTING", confirmed["confirmImport"]!["importBatch"]!["status"]!.GetValue<string>());
        await WaitImport(api, importId, "COMPLETED");

        var bal = await api.OkAsync("query($id: UUID!) { account(id: $id) { currentBalance } }", new { id = acc });
        Assert.Equal("849.90", bal["account"]!["currentBalance"]!.GetValue<string>());
    }

    [Fact]
    [Trait("AC", "AC-013-03")]
    public async Task Upload_over_five_megabytes_returns_413()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api);
        var res = await Upload(api, acc, new byte[6 * 1024 * 1024]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
    }

    [Fact]
    [Trait("AC", "AC-013-04")]
    public async Task Webhook_validates_signature_timestamp_and_is_idempotent()
    {
        var api = await factory.NewUserAsync();
        var acc = await NewAccount(api, "10.00");
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var body = $$"""{"type":"transaction.posted","workspaceId":"{{api.WorkspaceId}}","accountId":"{{acc}}","externalId":"ext-1","date":"{{DateTime.UtcNow:yyyy-MM-dd}}","amount":"-3.50","description":"Compra simulada"}""";

        async Task<HttpResponseMessage> Send(string signature, string eventId = "evt-1")
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/sandbox-bank") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            req.Headers.Add("Finora-Signature", signature);
            req.Headers.Add("Finora-Event-Id", eventId);
            return await client.SendAsync(req);
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(IntegrationEndpoints.Sign("outro-segredo", now, body))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(IntegrationEndpoints.Sign(ApiFactory.WebhookSecret, now - 360, body))).StatusCode);
        var ok = await Send(IntegrationEndpoints.Sign(ApiFactory.WebhookSecret, now, body));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var again = await Send(IntegrationEndpoints.Sign(ApiFactory.WebhookSecret, now, body));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var otherEventSameExternal = await Send(IntegrationEndpoints.Sign(ApiFactory.WebhookSecret, now, body), "evt-2");
        Assert.Equal("duplicate_external_id", (await otherEventSameExternal.Content.ReadFromJsonAsync<JsonObject>())!["status"]!.GetValue<string>());

        var bal = await api.OkAsync("query($id: UUID!) { account(id: $id) { currentBalance } transactions(first: 10) { edges { node { origin amount } } } }", new { id = acc });
        Assert.Equal("6.50", bal["account"]!["currentBalance"]!.GetValue<string>());
        Assert.Single(bal["transactions"]!["edges"]!.AsArray());
        Assert.Equal("INTEGRATION", bal["transactions"]!["edges"]![0]!["node"]!["origin"]!.GetValue<string>());
    }
}
