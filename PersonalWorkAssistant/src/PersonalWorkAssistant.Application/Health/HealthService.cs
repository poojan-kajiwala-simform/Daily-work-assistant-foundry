namespace PersonalWorkAssistant.Application.Health;

public interface IDatabaseHealthProbe
{
    Task<bool> CanConnectAsync(CancellationToken ct);
}

public record HealthDto(string Status, bool DatabaseAvailable, string Version, DateTime TimestampUtc);

public interface IHealthService
{
    Task<HealthDto> GetAsync(CancellationToken ct);
}

public class HealthService(IDatabaseHealthProbe probe) : IHealthService
{
    public async Task<HealthDto> GetAsync(CancellationToken ct)
    {
        var db = await probe.CanConnectAsync(ct);
        var version = typeof(HealthService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        return new HealthDto(db ? "Healthy" : "Unhealthy", db, version, DateTime.UtcNow);
    }
}
