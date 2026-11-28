using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.AI.Extraction;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Application.Tasks;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Prioritization;

public record PriorityRecommendationDto(
    int Rank, int TaskId, string Title, string Reason, string? RiskOfDelay,
    TaskPriority CurrentPriority, TaskPriority? SuggestedPriority, IReadOnlyList<string> Facts, bool AiRanked);

public record PrioritizationResultDto(
    IReadOnlyList<PriorityRecommendationDto> Recommendations, string? DailyFocus, string Model, DateTime GeneratedAt);

public record PriorityChange(int TaskId, TaskPriority Priority);
public record ApplyPrioritiesRequest(IReadOnlyList<PriorityChange> Changes);

public class ApplyPrioritiesRequestValidator : AbstractValidator<ApplyPrioritiesRequest>
{
    public ApplyPrioritiesRequestValidator()
    {
        RuleFor(x => x.Changes).NotEmpty().Must(c => c.Count <= 50).WithMessage("At most 50 changes at once.");
        RuleForEach(x => x.Changes).ChildRules(c => c.RuleFor(x => x.Priority).IsInEnum());
    }
}

public interface ITaskPrioritizationService
{
    /// <summary>Recommends a work order. Never modifies tasks.</summary>
    Task<PrioritizationResultDto> RecommendAsync(CancellationToken ct);

    /// <summary>Applies only the priority changes the user explicitly accepted. Due dates are never changed by AI.</summary>
    Task<IReadOnlyList<TaskDto>> ApplyAsync(ApplyPrioritiesRequest request, CancellationToken ct);
}

/// <summary>Facts about one open task, all computed from the database. DaysUntilDue is negative when overdue.</summary>
public record TaskFacts(int Id, string Title, WorkTaskStatus Status, TaskPriority Priority, int? DaysUntilDue,
    int AgeDays, string? OpenBlocker, string? WaitingOn);

public class RawPrioritization
{
    public string? DailyFocus { get; set; }
    public List<RawRank>? Ranking { get; set; }
}

public class RawRank
{
    public int? TaskId { get; set; }
    public string? Reason { get; set; }
    public string? RiskOfDelay { get; set; }
    public string? SuggestedPriority { get; set; }
}

public class PrioritizationService(IAppDbContext db, IClientClock clock, ILocalAIService ai, ITaskService tasks,
    IOptionsMonitor<AiOptions> options) : ITaskPrioritizationService
{
    private const int MaxCandidates = 20;

    public async Task<PrioritizationResultDto> RecommendAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var facts = await LoadFactsAsync(today, ct);
        if (facts.Count == 0)
            return new PrioritizationResultDto([], null, options.CurrentValue.ChatModel, DateTime.UtcNow);

        // Deterministic baseline first; the model only sees (and re-orders) the most relevant candidates.
        var baseline = facts.OrderByDescending(Score).ThenBy(f => f.Id).ToList();
        var candidates = baseline.Take(MaxCandidates).ToList();

        var raw = await StructuredCompletion.RunAsync<RawPrioritization>(
            ai, "prioritize", Prompts.PrioritizationSystem, BuildUserPrompt(candidates, today), ct,
            options.CurrentValue.MaxOutputTokens + 300);

        return new PrioritizationResultDto(Merge(baseline, candidates, raw), Clean(raw.DailyFocus, 600),
            options.CurrentValue.ChatModel, DateTime.UtcNow);
    }

    public async Task<IReadOnlyList<TaskDto>> ApplyAsync(ApplyPrioritiesRequest request, CancellationToken ct)
    {
        var updated = new List<TaskDto>();
        foreach (var change in request.Changes.DistinctBy(c => c.TaskId))
            updated.Add(await tasks.SetPriorityAsync(change.TaskId, change.Priority, ct));
        return updated;
    }

    // ---------- pure helpers (unit tested) ----------

    /// <summary>Deterministic urgency score: baseline order, and the position of any task the model does not rank.</summary>
    public static int Score(TaskFacts f)
    {
        var score = (int)f.Priority * 100;
        score += f.DaysUntilDue switch
        {
            < 0 => 120 + Math.Min(-f.DaysUntilDue.Value, 30) * 4,
            0 => 90,
            <= 2 => 60,
            <= 7 => 30,
            _ => 0,
        };
        if (f.Status == WorkTaskStatus.InProgress) score += 25;
        if (f.Status == WorkTaskStatus.Blocked || f.OpenBlocker is not null) score -= 90;
        if (f.WaitingOn is not null) score -= 60;
        score += Math.Min(f.AgeDays, 60) / 3;
        return score;
    }

    public static IReadOnlyList<string> DescribeFacts(TaskFacts f)
    {
        var list = new List<string> { $"Priority {f.Priority}", $"Status {f.Status}" };
        list.Add(f.DaysUntilDue switch
        {
            null => "No due date",
            < 0 => $"Overdue by {-f.DaysUntilDue.Value} day{(f.DaysUntilDue == -1 ? "" : "s")}",
            0 => "Due today",
            1 => "Due tomorrow",
            var d => $"Due in {d} days",
        });
        list.Add($"Created {f.AgeDays} day{(f.AgeDays == 1 ? "" : "s")} ago");
        if (f.OpenBlocker is not null) list.Add($"Open blocker: {f.OpenBlocker}");
        if (f.WaitingOn is not null) list.Add($"Waiting on unfinished task: {f.WaitingOn}");
        return list;
    }

    /// <summary>Validates the model's ranking against real task ids and fills in anything it skipped.</summary>
    public static List<PriorityRecommendationDto> Merge(IReadOnlyList<TaskFacts> baseline, IReadOnlyList<TaskFacts> candidates, RawPrioritization raw)
    {
        var byId = candidates.ToDictionary(c => c.Id);
        var used = new HashSet<int>();
        var items = new List<PriorityRecommendationDto>();

        foreach (var r in raw.Ranking ?? [])
        {
            if (r.TaskId is not { } id || !byId.TryGetValue(id, out var f) || !used.Add(id)) continue; // unknown or duplicate ids are ignored
            var suggested = ExtractionNormalizer.ParsePriority(r.SuggestedPriority);
            if (suggested == f.Priority) suggested = null;
            items.Add(new PriorityRecommendationDto(items.Count + 1, id, f.Title,
                Clean(r.Reason, 400) ?? "Ranked by the model from priority, due date and status.",
                Clean(r.RiskOfDelay, 400), f.Priority, suggested, DescribeFacts(f), true));
        }

        foreach (var f in baseline.Where(b => !used.Contains(b.Id)))
            items.Add(new PriorityRecommendationDto(items.Count + 1, f.Id, f.Title,
                "Ordered by priority, due date and status (not ranked by the AI).", null, f.Priority, null, DescribeFacts(f), false));
        return items;
    }

    private static string BuildUserPrompt(IReadOnlyList<TaskFacts> candidates, DateOnly today)
    {
        var sb = new StringBuilder().Append("Today is ").Append(today.ToString("yyyy-MM-dd (dddd)")).AppendLine(".").AppendLine("Open tasks:");
        foreach (var f in candidates)
            sb.Append("- taskId=").Append(f.Id).Append(" | \"").Append(f.Title).Append("\" | ").AppendJoin("; ", DescribeFacts(f)).AppendLine();
        return sb.ToString();
    }

    private async Task<List<TaskFacts>> LoadFactsAsync(DateOnly today, CancellationToken ct)
    {
        var open = await db.Tasks.AsNoTracking().Include(t => t.DependsOnTask).Include(t => t.Blockers)
            .Where(t => t.Status != WorkTaskStatus.Completed).ToListAsync(ct);

        return open.Select(t =>
        {
            var blocker = t.Blockers.FirstOrDefault(b => !b.IsDeleted && b.Status != BlockerStatus.Resolved)?.Title;
            var waiting = t.DependsOnTask is { IsDeleted: false } d && d.Status != WorkTaskStatus.Completed ? d.Title : null;
            int? until = t.DueDate is { } due ? due.DayNumber - today.DayNumber : null;
            var age = Math.Max(0, today.DayNumber - clock.ToLocalDate(t.CreatedAt).DayNumber);
            return new TaskFacts(t.Id, t.Title, t.Status, t.Priority, until, age, blocker, waiting);
        }).ToList();
    }

    private static string? Clean(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length > max ? t[..max].TrimEnd() + "…" : t;
    }
}
