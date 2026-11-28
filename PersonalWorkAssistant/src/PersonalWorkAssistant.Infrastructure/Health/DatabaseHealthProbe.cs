using PersonalWorkAssistant.Application.Health;
using PersonalWorkAssistant.Infrastructure.Persistence;

namespace PersonalWorkAssistant.Infrastructure.Health;

public class DatabaseHealthProbe(AppDbContext db) : IDatabaseHealthProbe
{
    public async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        try { return await db.Database.CanConnectAsync(ct); }
        catch { return false; }
    }
}
