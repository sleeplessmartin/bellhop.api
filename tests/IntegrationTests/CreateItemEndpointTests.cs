using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Bellhop.IntegrationTests;

public sealed class CreateItemEndpointTests(BellhopApiFactory factory) : IClassFixture<BellhopApiFactory>
{
    private const string Url = "/api/v1/items";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Valid_request_returns_201_with_created_item_and_persists_it()
    {
        using var response = await SendAsync(new { name = "Luggage cart", description = "Brass, four wheels" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(response.Headers.Location);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = body.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal("Luggage cart", body.GetProperty("name").GetString());
        Assert.Equal("Brass, four wheels", body.GetProperty("description").GetString());
        var createdAt = body.GetProperty("createdAtUtc").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, createdAt.Offset);
        Assert.InRange(createdAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));

        // Persisted in this factory's Postgres database (migrated on startup).
        await using var dataSource = NpgsqlDataSource.Create(factory.ConnectionString);
        await using var command = dataSource.CreateCommand("SELECT name, description FROM items WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id });
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct), "The created item was not stored.");
        Assert.Equal("Luggage cart", reader.GetString(0));
        Assert.Equal("Brass, four wheels", reader.GetString(1));
    }

    [Fact]
    public async Task Rejected_requests_store_nothing()
    {
        await using var dataSource = NpgsqlDataSource.Create(factory.ConnectionString);
        await using var countCommand = dataSource.CreateCommand("SELECT count(*) FROM items WHERE name = 'must-not-be-stored'");
        var body = new { name = "must-not-be-stored" };

        using (await SendAsync(body, token: null)) { }
        using (await SendAsync(body, apiKey: null)) { }
        using (await SendAsync(body, token: TestTokens.Create(scope: null))) { }

        Assert.Equal(0L, await countCommand.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Description_is_optional()
    {
        using var response = await SendAsync(new { name = "Bell" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("description").ValueKind);
    }

    public static TheoryData<string, string> InvalidBodies => new()
    {
        { """{ "description": "no name" }""", "name" },
        { """{ "name": "   " }""", "name" },
        { $$"""{ "name": "{{new string('n', 101)}}" }""", "name" },
        { $$"""{ "name": "ok", "description": "{{new string('d', 501)}}" }""", "description" },
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_body_returns_400_validation_problem(string json, string expectedErrorKey)
    {
        using var response = await SendRawAsync(json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.Contains(expectedErrorKey, problem.Errors.Keys);
    }

    [Fact]
    public async Task Malformed_json_returns_400_problem()
    {
        using var response = await SendRawAsync("{ not json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Missing_token_returns_401_with_bearer_challenge()
    {
        using var response = await SendAsync(new { name = "x" }, token: null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    public static TheoryData<string, string> InvalidTokens => new()
    {
        { "untrusted signing key", TestTokens.Create(signingKey: TestTokens.UntrustedKey) },
        { "expired", TestTokens.Create(expires: DateTimeOffset.UtcNow.AddMinutes(-10)) },
        { "wrong audience", TestTokens.Create(audience: "some-other-api") },
        { "wrong issuer", TestTokens.Create(issuer: "https://evil.example/realms/test") },
        { "garbage", "not-a-jwt" },
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task Invalid_token_returns_401(string reason, string token)
    {
        using var response = await SendAsync(new { name = "x" }, token: token);

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"Expected 401 for {reason}.");
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Missing_api_key_returns_401()
    {
        using var response = await SendAsync(new { name = "x" }, apiKey: null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_api_key_returns_401()
    {
        using var response = await SendAsync(new { name = "x" }, apiKey: "wrong-key");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Missing_api_key_takes_precedence_over_missing_scope()
    {
        using var response = await SendAsync(new { name = "x" }, token: TestTokens.Create(scope: null), apiKey: null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("items.read")]
    [InlineData("openid profile")]
    [InlineData("items.writer")]
    public async Task Valid_token_without_required_scope_returns_403(string? scope)
    {
        using var response = await SendAsync(new { name = "x" }, token: TestTokens.Create(scope: scope));

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Contains(response.Headers.WwwAuthenticate,
            h => h.Scheme == "Bearer" && h.Parameter!.Contains("insufficient_scope", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scope_is_found_among_several_scopes()
    {
        using var response = await SendAsync(new { name = "x" }, token: TestTokens.Create(scope: "openid items.write profile"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_anonymous()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/healthz", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.NotNull(problem);
        Assert.Equal((int)expected, problem.Status);
    }

    private Task<HttpResponseMessage> SendAsync(
        object body, string? token = "__default__", string? apiKey = BellhopApiFactory.ApiKey) =>
        SendRawAsync(JsonSerializer.Serialize(body), token, apiKey);

    private async Task<HttpResponseMessage> SendRawAsync(
        string json, string? token = "__default__", string? apiKey = BellhopApiFactory.ApiKey)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent(json, MediaTypeHeaderValue.Parse("application/json")),
        };

        token = token == "__default__" ? TestTokens.Create() : token;
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (apiKey is not null)
        {
            request.Headers.Add("X-Api-Key", apiKey);
        }

        return await client.SendAsync(request, Ct);
    }
}
