using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Common;

/// <summary>Persistence abstraction used by application services (implemented by Infrastructure's AppDbContext).</summary>
public interface IAppDbContext
{
    DbSet<WorkTask> Tasks { get; }
    DbSet<WorkNote> Notes { get; }
    DbSet<WorkBlocker> Blockers { get; }
    DbSet<TaskHistory> TaskHistory { get; }
    DbSet<Category> Categories { get; }
    DbSet<Tag> Tags { get; }
    DbSet<WorkTaskTag> TaskTags { get; }
    DbSet<NoteTaskLink> NoteTaskLinks { get; }
    DbSet<DailySummary> DailySummaries { get; }
    DbSet<WeeklySummary> WeeklySummaries { get; }
    DbSet<AIInteraction> AIInteractions { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The user's local calendar, derived from the browser time zone. Storage stays UTC.</summary>
public interface IClientClock
{
    DateOnly Today { get; }
    DateOnly ToLocalDate(DateTime utc);
    /// <summary>UTC instant at which the given local calendar day starts.</summary>
    DateTime StartOfDayUtc(DateOnly localDate);
}
