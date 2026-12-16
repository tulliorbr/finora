using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Finora.Api.Tests;

/// <summary>SPEC-016 acceptance criteria over HTTP (T-122). Users and data are SIMULATED.</summary>
[Collection(ApiCollection.Name)]
public class SecurityApiTests(ApiFactory factory)
{
    private const string PayloadErrors = "errors { __typename ... on Error { code message } }";

    private static async Task<(string Id, string Token)> Invite(ApiClient owner, string role)
    {
        var data = await owner.OkAsync($"mutation {{ createInvitation(input: {{ role: {role} }}) {{ createdInvitationResult {{ invitationId token }} {PayloadErrors} }} }}");
        var r = data["createInvitation"]!["createdInvitationResult"]!;
        return (r["invitationId"]!.GetValue<string>(), r["token"]!.GetValue<string>());
    }

    private static async Task<JsonNode> Accept(ApiClient user, string token) =>
        (await user.GraphQLAsync($"mutation($t: String!) {{ acceptInvitation(input: {{ token: $t }}) {{ acceptedInvitation {{ workspaceId }} {PayloadErrors} }} }}", new { t = token }, workspace: null))["data"]!["acceptInvitation"]!;

    private static string? PayloadCode(JsonNode payload) => payload["errors"]?[0]?["code"]?.GetValue<string>();

    /// <summary>Code of a mutation result: payload error (domain rule) or top-level error (authorization).</summary>
    private static string? AnyCode(JsonNode json, string field) =>
        json["data"]?[field] is { } payload && PayloadCode(payload) is { } code ? code : json["errors"]?[0]?["extensions"]?["code"]?.GetValue<string>();

    /// <summary>Joins <paramref name="member"/> to the owner's workspace and returns the membership id.</summary>
    private static async Task<string> Join(ApiClient owner, ApiClient member, string role)
    {
        var (_, token) = await Invite(owner, role);
        Assert.Null(PayloadCode(await Accept(member, token)));
        var members = (await owner.OkAsync("{ members { membershipId email } }"))["members"]!.AsArray();
        return members.Single(m => m!["email"]?.GetValue<string>() == member.Email)!["membershipId"]!.GetValue<string>();
    }

    [Fact]
    [Trait("AC", "AC-016-01")]
    [Trait("AC", "AC-008-01")]
    public async Task Registration_creates_personal_workspace_owner_membership_and_default_categories()
    {
        var api = await factory.NewUserAsync("Cadastro");
        var ws = (await api.OkAsync("{ workspace { currency timeZone role } categories { id } }"));
        Assert.Equal("BRL", ws["workspace"]!["currency"]!.GetValue<string>());
        Assert.Equal("America/Sao_Paulo", ws["workspace"]!["timeZone"]!.GetValue<string>());
        Assert.Equal("OWNER", ws["workspace"]!["role"]!.GetValue<string>());
        Assert.NotEmpty(ws["categories"]!.AsArray());
    }

    [Fact]
    [Trait("AC", "AC-016-05")]
    public async Task Admin_cannot_promote_to_owner_and_last_owner_cannot_leave()
    {
        var owner = await factory.NewUserAsync("Dona");
        var admin = await factory.NewUserAsync("Admin");
        var other = await factory.NewUserAsync("Outro");
        await Join(owner, admin, "ADMIN");
        var otherId = await Join(owner, other, "EDITOR");
        admin.WorkspaceId = owner.WorkspaceId;

        var promote = await admin.GraphQLAsync($"mutation($m: UUID!) {{ changeMemberRole(input: {{ membershipId: $m, role: OWNER }}) {{ done {{ id }} {PayloadErrors} }} }}", new { m = otherId });
        Assert.True(AnyCode(promote, "changeMemberRole") == "FORBIDDEN", promote.ToJsonString());

        var leave = await owner.GraphQLAsync($"mutation {{ leaveWorkspace {{ done {{ id }} {PayloadErrors} }} }}");
        Assert.True(AnyCode(leave, "leaveWorkspace") == "LAST_OWNER", leave.ToJsonString());
    }

    [Fact]
    [Trait("AC", "AC-016-06")]
    public async Task Invitation_cannot_be_used_twice()
    {
        var owner = await factory.NewUserAsync("Dona");
        var first = await factory.NewUserAsync("Primeira");
        var second = await factory.NewUserAsync("Segunda");
        var (_, token) = await Invite(owner, "VIEWER");
        Assert.Null(PayloadCode(await Accept(first, token)));
        Assert.Equal("INVITATION_INVALID", PayloadCode(await Accept(second, token)));
        Assert.Equal("INVITATION_INVALID", PayloadCode(await Accept(second, "token-inexistente-simulado")));
    }

    [Fact]
    [Trait("AC", "AC-016-07")]
    public async Task Removed_member_loses_access_on_the_next_request()
    {
        var owner = await factory.NewUserAsync("Dona");
        var member = await factory.NewUserAsync("Membro");
        var membershipId = await Join(owner, member, "EDITOR");
        member.WorkspaceId = owner.WorkspaceId;
        await member.OkAsync("{ accounts { edges { node { id } } } }");

        var removed = (await owner.OkAsync($"mutation($m: UUID!) {{ removeMember(input: {{ membershipId: $m }}) {{ done {{ id }} {PayloadErrors} }} }}", new { m = membershipId }))["removeMember"]!;
        Assert.Null(PayloadCode(removed));
        Assert.Equal("NOT_FOUND", ApiClient.Code(await member.GraphQLAsync("{ accounts { edges { node { id } } } }")));
    }

    [Fact]
    [Trait("AC", "AC-016-10")]
    public async Task Depth_and_cost_limits_reject_before_execution()
    {
        var api = await factory.NewUserAsync();
        // Depth 11 through the category tree (parent → parent → …).
        var deep = "{ categories { " + string.Concat(Enumerable.Repeat("parent { ", 10)) + "id" + new string('}', 10) + " } }";
        // HC16 does not route document-validation errors through error filters: no mapped code, but rejected
        // before execution (no data) and self-describing (see docs/execution-log.md).
        var depth = await api.GraphQLAsync(deep);
        Assert.Null(depth["data"]);
        Assert.Equal(10, depth["errors"]![0]!["extensions"]!["allowedExecutionDepth"]!.GetValue<int>());

        // Cost: many aliased full pages with resolved relations in one document.
        var heavy = "{ " + string.Join(" ", Enumerable.Range(0, 30).Select(i => $"p{i}: transactions(first: 100) {{ edges {{ node {{ id account {{ name }} category {{ name }} entries {{ id }} }} }} }}")) + " }";
        var cost = await api.GraphQLAsync(heavy);
        Assert.True(cost["data"] is null && cost["errors"] is not null, cost.ToJsonString()[..Math.Min(600, cost.ToJsonString().Length)]);
        Assert.Contains("cost", cost.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("AC", "AC-015-11")]
    public async Task Viewer_can_export_and_other_workspace_gets_not_found()
    {
        var owner = await factory.NewUserAsync("Dona");
        var viewer = await factory.NewUserAsync("Leitora");
        var stranger = await factory.NewUserAsync("Estranha");
        await Join(owner, viewer, "VIEWER");

        async Task<HttpStatusCode> Export(ApiClient who)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/exports/transactions.csv");
            req.Headers.Add("Finora-Workspace-Id", owner.WorkspaceId);
            return (await who.Http.SendAsync(req)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Export(viewer));
        Assert.Equal(HttpStatusCode.NotFound, await Export(stranger));
    }

    [Fact]
    [Trait("AC", "AC-013-06")]
    public async Task Readiness_is_503_when_the_database_is_unavailable()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Finora", "Host=127.0.0.1;Port=1;Database=finora;Username=x;Password=x;Timeout=2;Command Timeout=2"));
        var client = broken.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    [Trait("AC", "AC-016-13")]
    public async Task Registration_rejects_a_password_without_the_required_composition_and_lists_what_is_missing()
    {
        var anon = new ApiClient(factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true }));
        var email = $"fraca.{Guid.NewGuid():N}@example.test";
        var weak = await anon.PostJsonAsync("/api/auth/register", new { displayName = "Fraca", email, password = "somente minusculas longas" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var body = JsonNode.Parse(await weak.Content.ReadAsStringAsync())!;
        var messages = body["errors"]!["password"]!.AsArray().Select(m => m!.GetValue<string>()).ToList();
        Assert.Equal(["Inclua pelo menos uma letra maiúscula.", "Inclua pelo menos um número.", "Inclua pelo menos um símbolo (por exemplo ! @ # $ %)."], messages);

        var strong = await anon.PostJsonAsync("/api/auth/register", new { displayName = "Forte", email, password = "Orcamento-Mensal-2026!" });
        Assert.Equal(HttpStatusCode.Accepted, strong.StatusCode);
    }

    [Fact]
    [Trait("AC", "AC-016-09")]
    public async Task Eleventh_login_from_the_same_ip_in_a_minute_is_429()
    {
        // Real limits (scale 1) on a host that shares the same database.
        using var strict = factory.WithWebHostBuilder(b => b.UseSetting("RateLimits:Scale", "1"));
        var client = strict.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var anon = new ApiClient(client);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 11; i++)
        {
            // A different e-mail each time, so the per-e-mail limit (5/min) is not what triggers.
            var res = await anon.PostJsonAsync("/api/auth/login", new { email = $"ninguem{i}@example.test", password = "senha qualquer longa" });
            statuses.Add(res.StatusCode);
            if (i == 10)
            {
                Assert.True(res.Headers.Contains("Retry-After"));
            }
        }

        Assert.All(statuses.Take(10), s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[10]);
    }
}
