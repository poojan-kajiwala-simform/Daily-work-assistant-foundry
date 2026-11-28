using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.AI.Facts;
using PersonalWorkAssistant.Application.AI.Prioritization;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Summaries;

/// <summary>
/// Builds end-of-day and weekly reports.
/// <list type="bullet">
/// <item>Task/blocker lists, counts, themes and plans are computed from the database, so they cannot be fabricated.</item>
/// <item>The local model writes only the narrative sections (accomplishments, follow-ups, learnings) from short fact sheets;
/// every bullet is checked against those facts, and claims of completion must be backed by completed records or notes.</item>
/// <item>Sections with no data say "No information recorded." without calling the model.</item>
/// </list>
/// (Validated against the real qwen2.5-1.5b model: free-form overviews and plans from a model this small contradicted the
/// records, so those parts are computed instead.)
/// </summary>
public partial class SummaryGenerationService(IWorkFactsService facts, ILocalAIService ai, IOptionsMonitor<AiOptions> options,
    IClientClock clock) : ISummaryGenerationService
{
    private const int SectionTokens = 320;

    [GeneratedRegex(@"\b(learn(?:ed|t|ing)?|lesson|realiz(?:ed|ation)|discover(?:ed|y)|turns? out|found out|TIL|insight|mistake|takeaway|understood)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LearningCue();

    [GeneratedRegex(@"\b(need(?:s)? to|must|should|have to|todo|to-do|follow[- ]?up|remind|email|send|discuss|check|review|schedule|call|ask|waiting|pending|plan to|will)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ActionCue();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n+")]
    private static partial Regex SentenceSplit();

    // ---------------------------------------------------------------- daily

    public async Task<SummaryDraftDto> GenerateDailyAsync(DateOnly date, CancellationToken ct)
    {
        var f = await facts.GetRangeAsync(date, date, ct);
        var open = await facts.GetOpenTasksAsync(ct);
        var openBlockers = await facts.GetOpenBlockersAsync(ct);
        var isPast = date < clock.Today;

        var md = new StringBuilder();
        md.AppendLine($"# End-of-Day Summary — {date.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture)}").AppendLine();

        Section(md, "1. Work completed", TaskBullets(f.Completed, date));
        Section(md, "2. Work in progress", TaskBullets(f.InProgress, date, withNote: isPast ? "_Statuses reflect the current records._" : null));
        Section(md, "3. Pending tasks", PendingBullets(f.Pending, date));
        Section(md, "4. Blockers encountered", BlockerBullets(f.BlockersEncountered, f.Resolved));

        // 5. Key accomplishments (model): only completed tasks, resolved blockers and what the notes say was finished.
        var noteDone = f.Notes.SelectMany(n => Sentences(n.Content)).Where(Grounding.ClaimsCompletion).ToList();
        var completionEvidence = CompletionEvidence(f.Completed, f.Resolved, noteDone);
        var accomplishments = completionEvidence.Count == 0
            ? Grounding.NoInformation
            : await WriteBulletsAsync("summary.accomplishments",
                "List the key accomplishments of the day. Only things that are listed as completed, resolved or fixed count.",
                FactsText(f.Completed, f.Resolved, noteDone), 5, ct,
                fallback: string.Join('\n', f.Completed.Take(5).Select(t => "- " + t.Title)), completionEvidence: completionEvidence);
        Section(md, "5. Key accomplishments", accomplishments);

        // 6. Follow-ups (model): sentences in the day's notes that express something still to do, plus open blockers.
        var actionSentences = f.Notes.SelectMany(n => Sentences(n.Content)).Where(s => ActionCue().IsMatch(s)).ToList();
        var followFacts = string.Join('\n', actionSentences.Select(s => "- " + s)) +
                          (openBlockers.Count == 0 ? "" : "\nOPEN BLOCKERS:\n" + string.Join('\n', openBlockers.Take(8).Select(b => $"- Waiting on: {b.Title}")));
        var blockerFallback = openBlockers.Count == 0 ? null : string.Join('\n', openBlockers.Take(5).Select(b => $"- Clear blocker: {b.Title}"));
        var followUps = actionSentences.Count == 0 && openBlockers.Count == 0
            ? Grounding.NoInformation
            : await WriteBulletsAsync("summary.followups",
                "List the follow-up actions that are still required, as short imperative bullets (things to discuss, send, check or do later).",
                followFacts.Trim(), 6, ct, fallback: blockerFallback);
        Section(md, "6. Follow-ups required", followUps);

        // 7. Tomorrow: computed urgency order (priority, due dates, status, blockers), never written by the model.
        Section(md, "7. Suggested priorities for tomorrow", PlanBullets(open, asOf: date.AddDays(1), take: 6));

        var sources = Sources(f.Completed, f.InProgress, f.Pending.Take(WorkFactsService.PendingCap), f.BlockersEncountered, f.Resolved, f.Notes);
        return new SummaryDraftDto(md.ToString().TrimEnd(), sources, options.CurrentValue.ChatModel, DateTime.UtcNow, date, date);
    }

    // --------------------------------------------------------------- weekly

    public async Task<SummaryDraftDto> GenerateWeeklyAsync(DateOnly anyDayInWeek, CancellationToken ct)
    {
        var from = WeekMath.MondayOf(anyDayInWeek);
        var to = from.AddDays(6);
        var f = await facts.GetRangeAsync(from, to, ct);
        var open = await facts.GetOpenTasksAsync(ct);
        var isPast = to < clock.Today;

        var md = new StringBuilder();
        md.AppendLine($"# Weekly Progress Report — {from.ToString("d MMM", CultureInfo.InvariantCulture)} to {to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}").AppendLine();

        Section(md, "1. Weekly Overview", f.IsEmpty ? Grounding.NoInformation : Overview(f));
        Section(md, "2. Completed Work", TaskBullets(f.Completed, to, showCompletedDate: true));
        Section(md, "3. Work in Progress", TaskBullets(f.InProgress, to, withNote: isPast ? "_Statuses reflect the current records._" : null));
        Section(md, "4. Pending Tasks", PendingBullets(f.Pending, to));
        Section(md, "5. Blockers and Challenges", BlockerBullets(f.BlockersEncountered, []));
        Section(md, "6. Issues Resolved", f.Resolved.Count == 0 ? Grounding.NoInformation
            : string.Join('\n', f.Resolved.Select(b => $"- {b.Title}" + (b.ResolutionNotes is null ? "" : $" — {b.ResolutionNotes}") + (b.ResolvedOn is { } r ? $" (resolved {r:d MMM})" : ""))));

        // 7. Key learnings (model): only sentences in which the person themself wrote about learning something.
        var learningSentences = f.Notes.SelectMany(n => Sentences(n.Content)).Where(s => LearningCue().IsMatch(s)).ToList();
        var learnings = learningSentences.Count == 0
            ? Grounding.NoInformation
            : await WriteBulletsAsync("weekly.learnings",
                "Write the lessons or learnings the person explicitly wrote about. Do not infer lessons that are not stated.",
                string.Join('\n', learningSentences.Select(s => "- " + s)), 4, ct, fallback: string.Join('\n', learningSentences.Take(3).Select(s => "- " + s)), minSupport: 0.6);
        Section(md, "7. Key Learnings", learnings);

        // 8. Next week: computed from open work, most urgent first.
        Section(md, "8. Next Week's Plan", PlanBullets(open, asOf: to.AddDays(1), take: 8));

        var sources = Sources(f.Completed, f.InProgress, f.Pending.Take(WorkFactsService.PendingCap), f.BlockersEncountered, f.Resolved, f.Notes);
        return new SummaryDraftDto(md.ToString().TrimEnd(), sources, options.CurrentValue.ChatModel, DateTime.UtcNow, from, to);
    }

    /// <summary>Computed overview: finished work is kept strictly separate from ongoing work.</summary>
    private static string Overview(RangeFacts f)
    {
        var parts = new List<string>();
        if (f.Completed.Count > 0)
            parts.Add($"Completed {f.Completed.Count} task{(f.Completed.Count == 1 ? "" : "s")}: {TitleList(f.Completed.Select(t => t.Title))}.");
        else parts.Add("No tasks were completed this week.");
        if (f.InProgress.Count > 0)
            parts.Add($"{f.InProgress.Count} task{(f.InProgress.Count == 1 ? " is" : "s are")} still in progress: {TitleList(f.InProgress.Select(t => t.Title))}.");
        if (f.Pending.Count > 0) parts.Add($"{f.Pending.Count} task{(f.Pending.Count == 1 ? " is" : "s are")} pending.");
        var open = f.BlockersEncountered.Count(b => b.Status != BlockerStatus.Resolved);
        if (open > 0) parts.Add($"{open} blocker{(open == 1 ? " is" : "s are")} open ({TitleList(f.BlockersEncountered.Where(b => b.Status != BlockerStatus.Resolved).Select(b => b.Title))}).");
        if (f.Resolved.Count > 0) parts.Add($"{f.Resolved.Count} blocker{(f.Resolved.Count == 1 ? " was" : "s were")} resolved.");
        if (f.Notes.Count > 0) parts.Add($"{f.Notes.Count} daily note{(f.Notes.Count == 1 ? " was" : "s were")} recorded.");

        var themes = Themes(f.Completed.Concat(f.InProgress).ToList());
        return string.Join(' ', parts) + (themes.Count > 0 ? $"\n\n**Recurring activities:** {string.Join(", ", themes)}" : "");
    }

    // ------------------------------------------------------- model calls

    private async Task<string> WriteBulletsAsync(string feature, string instruction, string factSheet, int maxBullets,
        CancellationToken ct, string? fallback, double minSupport = 0.5, IReadOnlyList<string>? completionEvidence = null)
    {
        try
        {
            var system = Prompts.SectionWriterSystem.Replace("{MAX}", maxBullets.ToString());
            var reply = await ai.CompleteAsync(new AiCompletionRequest(feature,
                [ChatTurn.System(system), ChatTurn.User(Prompts.SectionWriterUser(instruction, factSheet))], 0.1, SectionTokens), ct);
            var cleaned = Grounding.CleanBullets(reply, factSheet, maxBullets, minSupport, completionEvidence);
            if (cleaned is not null) return cleaned;
        }
        catch (AiResponseException) { /* fall through to the deterministic text */ }
        return string.IsNullOrWhiteSpace(fallback) ? Grounding.NoInformation : fallback;
    }

    // -------------------------------------------------------- formatting

    private static void Section(StringBuilder md, string heading, string body) =>
        md.AppendLine($"## {heading}").AppendLine().AppendLine(string.IsNullOrWhiteSpace(body) ? Grounding.NoInformation : body.TrimEnd()).AppendLine();

    private static string TaskBullets(IReadOnlyList<FactTask> tasks, DateOnly asOf, string? withNote = null, bool showCompletedDate = false)
    {
        if (tasks.Count == 0) return Grounding.NoInformation;
        var lines = tasks.Select(t => "- " + t.Title + Meta(t, asOf) + (showCompletedDate && t.CompletedOn is { } d ? $" — completed {d:ddd d MMM}" : ""));
        return string.Join('\n', lines) + (withNote is null ? "" : "\n\n" + withNote);
    }

    private static string PendingBullets(IReadOnlyList<FactTask> tasks, DateOnly asOf)
    {
        if (tasks.Count == 0) return Grounding.NoInformation;
        var shown = tasks.Take(WorkFactsService.PendingCap).Select(t => "- " + t.Title + Meta(t, asOf) + (t.Status == WorkTaskStatus.Blocked ? " — blocked" : ""));
        var more = tasks.Count - WorkFactsService.PendingCap;
        return string.Join('\n', shown) + (more > 0 ? $"\n- …and {more} more" : "");
    }

    /// <summary>Open tasks in urgency order with the facts that put them there. Computed, never model-written.</summary>
    private string PlanBullets(IReadOnlyList<FactTask> open, DateOnly asOf, int take)
    {
        var ordered = OrderByUrgency(open, asOf).Take(take).ToList();
        if (ordered.Count == 0) return Grounding.NoInformation;
        return string.Join('\n', ordered.Select(t => "- " + t.Title + Meta(t, asOf) + (t.Status == WorkTaskStatus.Blocked ? " — blocked, clear the blocker first" : t.Status == WorkTaskStatus.InProgress ? " — continue" : "")));
    }

    private static string BlockerBullets(IReadOnlyList<FactBlocker> encountered, IReadOnlyList<FactBlocker> resolvedToday)
    {
        if (encountered.Count == 0 && resolvedToday.Count == 0) return Grounding.NoInformation;
        var lines = encountered.Select(b => $"- {b.Title} ({(b.Status == BlockerStatus.Resolved ? "resolved" : b.Status == BlockerStatus.InProgress ? "in progress" : "open")}"
                                            + (b.TaskTitle is null ? "" : $", task: {b.TaskTitle}") + ")"
                                            + (b.Impact is null ? "" : $" — impact: {b.Impact}"));
        var res = resolvedToday.Where(r => encountered.All(e => e.Id != r.Id))
            .Select(b => $"- {b.Title} (resolved)" + (b.ResolutionNotes is null ? "" : $" — {b.ResolutionNotes}"));
        return string.Join('\n', lines.Concat(res));
    }

    /// <summary>Category, priority and due information; overdue is judged as of the report date.</summary>
    private static string Meta(FactTask t, DateOnly asOf)
    {
        var parts = new List<string>();
        if (t.Category is not null) parts.Add(t.Category);
        if (t.Priority >= TaskPriority.High) parts.Add($"{t.Priority} priority");
        if (t.Status != WorkTaskStatus.Completed && t.Due is { } d)
        {
            var diff = d.DayNumber - asOf.DayNumber;
            parts.Add(diff < 0 ? $"overdue by {-diff} day{(diff == -1 ? "" : "s")}" : diff == 0 ? "due today" : $"due {d:d MMM}");
        }
        else if (t.Due is { } done) parts.Add($"due {done:d MMM}");
        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
    }

    private static IEnumerable<FactTask> OrderByUrgency(IReadOnlyList<FactTask> open, DateOnly asOf) =>
        open.Select(t => (Task: t, Score: PrioritizationService.Score(new TaskFacts(t.Id, t.Title, t.Status, t.Priority,
                t.Due is { } d ? d.DayNumber - asOf.DayNumber : null, 0, null, null))))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Task.Id).Select(x => x.Task);

    /// <summary>Lines that justify a "finished" claim: completed tasks, resolved blockers, and notes where the person says it was done.</summary>
    private static List<string> CompletionEvidence(IReadOnlyList<FactTask> completed, IReadOnlyList<FactBlocker> resolved, IReadOnlyList<string> noteDoneSentences)
    {
        var e = completed.Select(t => t.Title).ToList();
        e.AddRange(resolved.Select(b => b.Title + (b.ResolutionNotes is null ? "" : " " + b.ResolutionNotes)));
        e.AddRange(noteDoneSentences);
        return e;
    }

    private static string FactsText(IReadOnlyList<FactTask> completed, IReadOnlyList<FactBlocker> resolved, IEnumerable<string> noteSentences)
    {
        var sb = new StringBuilder();
        if (completed.Count > 0) sb.AppendLine("COMPLETED TASKS:").AppendJoin('\n', completed.Select(t => $"- {t.Title}")).AppendLine();
        if (resolved.Count > 0) sb.AppendLine("RESOLVED BLOCKERS:").AppendJoin('\n', resolved.Select(b => $"- {b.Title}{(b.ResolutionNotes is null ? "" : ": " + b.ResolutionNotes)}")).AppendLine();
        var sentences = noteSentences.ToList();
        if (sentences.Count > 0) sb.AppendLine("THINGS THE PERSON WROTE WERE DONE:").AppendJoin('\n', sentences.Select(s => "- " + s)).AppendLine();
        return sb.ToString().Trim();
    }

    private static IEnumerable<string> Sentences(string text) =>
        SentenceSplit().Split(text).Select(s => s.Trim()).Where(s => s.Length > 3);

    private static List<string> Themes(IReadOnlyList<FactTask> tasks)
    {
        var cats = tasks.Where(t => t.Category is not null).GroupBy(t => t.Category!).Where(g => g.Count() >= 2).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key} ({g.Count()} tasks)");
        var tags = tasks.SelectMany(t => t.Tags).GroupBy(t => t).Where(g => g.Count() >= 2).OrderByDescending(g => g.Count())
            .Select(g => $"#{g.Key} ({g.Count()})");
        return cats.Concat(tags).Take(5).ToList();
    }

    private static string TitleList(IEnumerable<string> titles)
    {
        var l = titles.ToList();
        var shown = string.Join("; ", l.Take(5));
        return l.Count > 5 ? $"{shown} and {l.Count - 5} more" : shown;
    }

    private static IReadOnlyList<SummarySourceDto> Sources(IEnumerable<FactTask> completed, IEnumerable<FactTask> progress, IEnumerable<FactTask> pending,
        IEnumerable<FactBlocker> blockers, IEnumerable<FactBlocker> resolved, IEnumerable<FactNote> notes) =>
        completed.Concat(progress).Concat(pending).DistinctBy(t => t.Id).Select(t => new SummarySourceDto("task", t.Id, t.Title, t.CompletedOn ?? t.Due))
            .Concat(blockers.Concat(resolved).DistinctBy(b => b.Id).Select(b => new SummarySourceDto("blocker", b.Id, b.Title, b.IdentifiedOn)))
            .Concat(notes.Select(n => new SummarySourceDto("note", n.Id, Truncate(n.Content, 70), n.Date))).ToList();

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n].TrimEnd() + "…";
}
