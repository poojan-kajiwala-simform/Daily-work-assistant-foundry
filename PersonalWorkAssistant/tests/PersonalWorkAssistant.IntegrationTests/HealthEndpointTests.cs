using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Application.Health;

namespace PersonalWorkAssistant.IntegrationTests;

/// <summary>
/// Test stand-in for the local model, used ONLY in tests so AI features can be exercised deterministically.
/// The product itself never fakes AI: it always talks to Foundry Local or reports that it is unavailable.
/// </summary>
public class ScriptedAi : ILocalAIService
{
    public Func<AiCompletionRequest, string>? Handler { get; set; }
    public List<string> Features { get; } = [];

    public Task<string> CompleteAsync(AiCompletionRequest request, CancellationToken ct)
    {
        lock (Features) Features.Add(request.Feature);
        if (Handler is null) throw new AiUnavailableException("Local AI is not running.");
        return Task.FromResult(Handler(request));
    }

    public void Reset() { lock (Features) Features.Clear(); Handler = null; }
}

public class TestAppFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"pwa-test-{Guid.NewGuid():N}.db");

    public ScriptedAi Ai { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath};Pooling=False");
        builder.UseSetting("AI:AutoInitialize", "false"); // never start the real runtime from tests
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<ILocalAIService>();
            s.AddSingleton<ILocalAIService>(Ai);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_dbPath); } catch { /* best effort */ }
    }
}

public class HealthEndpointTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    [Fact]
    public async Task Health_returns_healthy_with_database_available()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthDto>();
        Assert.NotNull(body);
        Assert.Equal("Healthy", body.Status);
        Assert.True(body.DatabaseAvailable);
    }

    [Fact]
    public async Task Ai_status_reports_unavailable_when_the_runtime_has_not_been_started()
    {
        var body = await factory.CreateClient().GetFromJsonAsync<System.Text.Json.JsonElement>("/api/ai/status");

        Assert.Equal("Unavailable", body.GetProperty("state").GetString()); // enums serialize as names
        Assert.False(body.GetProperty("embeddingsAvailable").GetBoolean());
        Assert.Equal("qwen2.5-1.5b", body.GetProperty("chatModel").GetString()); // model comes from configuration
    }

    [Fact]
    public async Task Unknown_route_returns_404()
    {
        var response = await factory.CreateClient().GetAsync("/api/nope");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
