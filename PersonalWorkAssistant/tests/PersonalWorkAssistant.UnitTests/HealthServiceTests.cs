using FluentAssertions;
using PersonalWorkAssistant.Application.Health;

namespace PersonalWorkAssistant.UnitTests;

public class HealthServiceTests
{
    private sealed class FakeProbe(bool result) : IDatabaseHealthProbe
    {
        public Task<bool> CanConnectAsync(CancellationToken ct) => Task.FromResult(result);
    }

    [Theory]
    [InlineData(true, "Healthy")]
    [InlineData(false, "Unhealthy")]
    public async Task Reports_status_based_on_database_probe(bool dbUp, string expected)
    {
        var result = await new HealthService(new FakeProbe(dbUp)).GetAsync(CancellationToken.None);

        result.Status.Should().Be(expected);
        result.DatabaseAvailable.Should().Be(dbUp);
        result.TimestampUtc.Kind.Should().Be(DateTimeKind.Utc);
    }
}
