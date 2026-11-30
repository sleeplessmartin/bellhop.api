using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Bellhop.IntegrationTests;

/// <summary>
/// End-to-end: real API with Storage:Provider=Postgres and migrations on startup, against the test container.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresEndpointTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Post_with_postgres_provider_returns_201_and_persists_row()
    {
        await using var factory = new BellhopApiFactory();
        factory.Settings["Storage:Provider"] = "Postgres";
        factory.Settings["ConnectionStrings:Bellhop"] = postgres.ConnectionString;
        factory.Settings["Storage:Postgres:ApplyMigrationsOnStartup"] = "true";

        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/items")
        {
            Content = JsonContent.Create(new { name = "Valet ticket", description = "Stored in Postgres" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create());
        request.Headers.Add("X-Api-Key", BellhopApiFactory.ApiKey);

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        await using var dataSource = NpgsqlDataSource.Create(postgres.ConnectionString);
        await using var command = dataSource.CreateCommand("SELECT name FROM items WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id });
        Assert.Equal("Valet ticket", await command.ExecuteScalarAsync(Ct));

        Assert.False(File.Exists(factory.DataFilePath), "JSON store must not be used when Provider=Postgres.");
    }
}
