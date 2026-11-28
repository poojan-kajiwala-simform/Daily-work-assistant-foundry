using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Dashboard;

public record DashboardStats(int Total, int Completed, int Pending, int Overdue, int HighPriority, int DueToday, int OpenBlockers);
public record DayCount(DateOnly Date, int Completed);
public record StatusCount(WorkTaskStatus Status, int Count);
public record DashboardTaskDto(int Id, string Title, WorkTaskStatus Status, TaskPriority Priority, DateOnly? DueDate, bool IsOverdue);
public record DashboardBlockerDto(int Id, string Title, int? TaskId, string? TaskTitle, DateOnly IdentifiedOn, BlockerStatus Status);
public record DashboardNoteDto(int Id, DateOnly NoteDate, string Excerpt);
public record ActivityDto(int TaskId, string TaskTitle, string Field, string? OldValue, string? NewValue, DateTime At);

public record DashboardDto(
    DashboardStats Stats,
    IReadOnlyList<DayCount> WeeklyCompletion,
    IReadOnlyList<StatusCount> StatusDistribution,
    IReadOnlyList<DashboardTaskDto> TodaysFocus,
    IReadOnlyList<DashboardTaskDto> UpcomingDeadlines,
    IReadOnlyList<DashboardBlockerDto> OpenBlockers,
    IReadOnlyList<DashboardNoteDto> RecentNotes,
    IReadOnlyList<ActivityDto> RecentActivity);

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct);
}

public class DashboardService(IAppDbContext db, IClientClock clock) : IDashboardService
{
    private const int ListSize = 6;

    public async Task<DashboardDto> GetAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var tasks = db.Tasks.AsNoTracking();
        var open = tasks.Where(t => t.Status != WorkTaskStatus.Completed);

        var stats = new DashboardStats(
            Total: await tasks.CountAsync(ct),
            Completed: await tasks.CountAsync(t => t.Status == WorkTaskStatus.Completed, ct),
            Pending: await open.CountAsync(ct),
            Overdue: await open.CountAsync(t => t.DueDate < today, ct),
            HighPriority: await open.CountAsync(t => t.Priority >= TaskPriority.High, ct),
            DueToday: await open.CountAsync(t => t.DueDate == today, ct),
            OpenBlockers: await db.Blockers.CountAsync(b => b.Status != BlockerStatus.Resolved, ct));

        // Weekly completion: last 7 local days, bucketed by the user's local date.
        var firstDay = today.AddDays(-6);
        var since = clock.StartOfDayUtc(firstDay);
        var completedTimes = await tasks.Where(t => t.CompletedAt != null && t.CompletedAt >= since)
            .Select(t => t.CompletedAt!.Value).ToListAsync(ct);
        var perDay = completedTimes.GroupBy(clock.ToLocalDate).ToDictionary(g => g.Key, g => g.Count());
        var weekly = Enumerable.Range(0, 7).Select(i => firstDay.AddDays(i))
            .Select(d => new DayCount(d, perDay.GetValueOrDefault(d))).ToList();

        var distribution = (await tasks.GroupBy(t => t.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct))
            .ToDictionary(x => x.Key, x => x.N);
        var statusDist = Enum.GetValues<WorkTaskStatus>().Select(s => new StatusCount(s, distribution.GetValueOrDefault(s))).ToList();

        // Today's focus: due today or overdue, or high-priority work already under way.
        var focus = await open
            .Where(t => t.DueDate <= today || (t.Priority >= TaskPriority.High && t.Status == WorkTaskStatus.InProgress))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.DueDate == null).ThenBy(t => t.DueDate)
            .Take(ListSize).ToListAsync(ct);

        var upcoming = await open
            .Where(t => t.DueDate > today && t.DueDate <= today.AddDays(14))
            .OrderBy(t => t.DueDate).ThenByDescending(t => t.Priority)
            .Take(ListSize).ToListAsync(ct);

        var blockers = await db.Blockers.AsNoTracking().Include(b => b.Task)
            .Where(b => b.Status != BlockerStatus.Resolved)
            .OrderByDescending(b => b.IdentifiedOn).Take(5)
            .Select(b => new DashboardBlockerDto(b.Id, b.Title, b.TaskId, b.Task != null ? b.Task.Title : null, b.IdentifiedOn, b.Status))
            .ToListAsync(ct);

        var notes = await db.Notes.AsNoTracking()
            .OrderByDescending(n => n.NoteDate).ThenByDescending(n => n.CreatedAt).Take(5)
            .Select(n => new { n.Id, n.NoteDate, n.Content }).ToListAsync(ct);

        var activity = await db.TaskHistory.AsNoTracking().Include(h => h.Task)
            .OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.Id).Take(10)
            .Select(h => new ActivityDto(h.TaskId, h.Task.Title, h.Field, h.OldValue, h.NewValue, h.CreatedAt))
            .ToListAsync(ct);

        return new DashboardDto(stats, weekly, statusDist,
            focus.Select(t => ToTask(t, today)).ToList(),
            upcoming.Select(t => ToTask(t, today)).ToList(),
            blockers,
            notes.Select(n => new DashboardNoteDto(n.Id, n.NoteDate, Excerpt(n.Content))).ToList(),
            activity);
    }

    private static DashboardTaskDto ToTask(WorkTask t, DateOnly today) =>
        new(t.Id, t.Title, t.Status, t.Priority, t.DueDate, t.DueDate < today);

    private static string Excerpt(string s) => s.Length <= 160 ? s : s[..160].TrimEnd() + "…";
}
