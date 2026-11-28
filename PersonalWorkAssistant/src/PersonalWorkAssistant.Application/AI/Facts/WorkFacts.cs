using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Facts;

public record FactTask(int Id, string Title, WorkTaskStatus Status, TaskPriority Priority, DateOnly? Due,
    string? Category, IReadOnlyList<string> Tags, DateOnly? CompletedOn);

public record FactBlocker(int Id, string Title, BlockerStatus Status, string? TaskTitle, DateOnly IdentifiedOn,
    DateOnly? ResolvedOn, string? Impact, string? ResolutionNotes);

public record FactNote(int Id, DateOnly Date, string Content);

/// <summary>Everything the database says about a date range (inclusive, in the user's local calendar).</summary>
public record RangeFacts(
    DateOnly From, DateOnly To,
    IReadOnlyList<FactTask> Completed,
    IReadOnlyList<FactTask> InProgress,
    IReadOnlyList<FactTask> Pending,
    IReadOnlyList<FactBlocker> BlockersEncountered,
    IReadOnlyList<FactBlocker> Resolved,
    IReadOnlyList<FactNote> Notes)
{
    public bool IsEmpty => Completed.Count == 0 && InProgress.Count == 0 && Pending.Count == 0
                           && BlockersEncountered.Count == 0 && Resolved.Count == 0 && Notes.Count == 0;
}

public interface IWorkFactsService
{
    Task<RangeFacts> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<FactTask>> GetOpenTasksAsync(CancellationToken ct);
    /// <summary>Every task regardless of status, most urgent first.</summary>
    Task<IReadOnlyList<FactTask>> GetAllTasksAsync(CancellationToken ct);
    Task<IReadOnlyList<FactBlocker>> GetOpenBlockersAsync(CancellationToken ct);
}

public class WorkFactsService(IAppDbContext db, IClientClock clock) : IWorkFactsService
{
    public const int PendingCap = 15;

    public async Task<RangeFacts> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var today = clock.Today;
        var startUtc = clock.StartOfDayUtc(from);
        var endUtc = clock.StartOfDayUtc(to.AddDays(1));

        var completed = await Tasks().Where(t => t.CompletedAt >= startUtc && t.CompletedAt < endUtc)
            .OrderBy(t => t.CompletedAt).ToListAsync(ct);

        // Tasks with any recorded activity in the range (history rows), used for past-date "in progress" reporting.
        var activeIds = await db.TaskHistory.AsNoTracking()
            .Where(h => h.CreatedAt >= startUtc && h.CreatedAt < endUtc).Select(h => h.TaskId).Distinct().ToListAsync(ct);
        var rangeIncludesNow = to >= today;
        var inProgress = await Tasks().Where(t => t.Status == WorkTaskStatus.InProgress && (rangeIncludesNow || activeIds.Contains(t.Id)))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ToListAsync(ct);

        var pending = (await Tasks().Where(t => (t.Status == WorkTaskStatus.NotStarted || t.Status == WorkTaskStatus.Blocked) && t.CreatedAt < endUtc)
            .ToListAsync(ct))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Id).ToList();

        var blockers = await db.Blockers.AsNoTracking().Include(b => b.Task)
            .Where(b => (b.IdentifiedOn >= from && b.IdentifiedOn <= to) || (b.Status != BlockerStatus.Resolved && b.IdentifiedOn <= to))
            .OrderBy(b => b.IdentifiedOn).ToListAsync(ct);
        var resolved = await db.Blockers.AsNoTracking().Include(b => b.Task)
            .Where(b => b.ResolvedAt >= startUtc && b.ResolvedAt < endUtc).OrderBy(b => b.ResolvedAt).ToListAsync(ct);

        var notes = await db.Notes.AsNoTracking().Where(n => n.NoteDate >= from && n.NoteDate <= to)
            .OrderBy(n => n.NoteDate).ThenBy(n => n.CreatedAt).ToListAsync(ct);

        return new RangeFacts(from, to,
            completed.Select(ToFact).ToList(), inProgress.Select(ToFact).ToList(), pending.Select(ToFact).ToList(),
            blockers.Select(ToFact).ToList(), resolved.Select(ToFact).ToList(),
            notes.Select(n => new FactNote(n.Id, n.NoteDate, n.Content)).ToList());
    }

    public async Task<IReadOnlyList<FactTask>> GetOpenTasksAsync(CancellationToken ct) =>
        (await Tasks().Where(t => t.Status != WorkTaskStatus.Completed).ToListAsync(ct))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Id)
            .Select(ToFact).ToList();

    public async Task<IReadOnlyList<FactTask>> GetAllTasksAsync(CancellationToken ct) =>
        (await Tasks().ToListAsync(ct))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Id)
            .Select(ToFact).ToList();

    public async Task<IReadOnlyList<FactBlocker>> GetOpenBlockersAsync(CancellationToken ct) =>
        (await db.Blockers.AsNoTracking().Include(b => b.Task).Where(b => b.Status != BlockerStatus.Resolved)
            .OrderByDescending(b => b.IdentifiedOn).ToListAsync(ct)).Select(ToFact).ToList();

    private IQueryable<WorkTask> Tasks() => db.Tasks.AsNoTracking()
        .Include(t => t.Category).Include(t => t.TaskTags).ThenInclude(x => x.Tag);

    private FactTask ToFact(WorkTask t) => new(t.Id, t.Title, t.Status, t.Priority, t.DueDate, t.Category?.Name,
        t.TaskTags.Select(x => x.Tag.Name).OrderBy(n => n).ToList(),
        t.CompletedAt is { } c ? clock.ToLocalDate(c) : null);

    private FactBlocker ToFact(WorkBlocker b) => new(b.Id, b.Title, b.Status, b.Task?.Title, b.IdentifiedOn,
        b.ResolvedAt is { } r ? clock.ToLocalDate(r) : null, b.Impact, b.ResolutionNotes);
}
