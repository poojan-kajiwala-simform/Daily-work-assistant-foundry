using System.Text;
using FluentValidation;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.AI.Facts;
using PersonalWorkAssistant.Application.AI.Prioritization;
using PersonalWorkAssistant.Application.AI.Retrieval;
using PersonalWorkAssistant.Application.AI.Summaries;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Chat;

public record ChatRequest(string Question);

public class ChatRequestValidator : AbstractValidator<ChatRequest>
{
    public ChatRequestValidator() => RuleFor(x => x.Question).NotEmpty().MaximumLength(1000);
}

/// <summary>A record the answer is based on. Type: task, note, blocker, summary or weekly.</summary>
public record ChatSourceDto(string Type, int Id, string Title, DateOnly? Date);

/// <summary>Mode: "database" (exact query), "semantic" (embedding search), "keyword" (text search fallback).</summary>
public record ChatAnswerDto(string Answer, IReadOnlyList<ChatSourceDto> Sources, string Mode, bool AiUsed, string? Notice);

public interface IChatAssistantService
{
    Task<ChatAnswerDto> AskAsync(string question, CancellationToken ct);
}

public class ChatAssistantService(IWorkFactsService facts, IWorkKnowledgeRetrievalService retrieval, ILocalAIService ai,
    IClientClock clock, IOptionsMonitor<AiOptions> options) : IChatAssistantService
{
    private const string OfflineNotice = "The local AI model is not available, so this answer lists matching records from your saved data without AI wording.";

    public async Task<ChatAnswerDto> AskAsync(string question, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = ChatRouter.Plan(question, today);

        // Typing (part of) a task title finds that task, before generic task lists or note search take over.
        if (plan.Intent is ChatIntent.Semantic or ChatIntent.AllTasks && await FindByTitleAsync(question, today, ct) is { } byTitle)
            return byTitle;

        return plan.Intent switch
        {
            ChatIntent.PendingTasks => await PendingAsync(ct),
            ChatIntent.OverdueTasks => await OverdueAsync(today, ct),
            ChatIntent.OpenBlockers => await BlockersAsync(ct),
            ChatIntent.AllTasks => await AllTasksAsync(today, ct),
            ChatIntent.TasksByStatus => await ByStatusAsync(plan.Status!.Value, today, ct),
            ChatIntent.StatusBreakdown => await StatusBreakdownAsync(today, ct),
            ChatIntent.TasksByPriority => await ByPriorityAsync(plan.Priority!.Value, today, ct),
            ChatIntent.DueSoon => await DueAsync(plan, ct),
            ChatIntent.WorkedOn => await WorkedOnAsync(plan, ct),
            ChatIntent.Focus => await FocusAsync(today, ct),
            ChatIntent.Accomplishments or ChatIntent.SummarizeRange => await RangeNarrativeAsync(question, plan, ct),
            _ => await SemanticAsync(question, today, ct),
        };
    }

    // ------------------------------------------------ exact (database) answers

    private async Task<ChatAnswerDto> PendingAsync(CancellationToken ct)
    {
        var open = (await facts.GetOpenTasksAsync(ct)).ToList();
        if (open.Count == 0) return Db("You have no pending tasks. Everything recorded is completed.", []);
        var sb = new StringBuilder($"You have **{open.Count}** pending task{(open.Count == 1 ? "" : "s")}:\n\n");
        foreach (var t in open.Take(25)) sb.AppendLine($"- {TaskLine(t)} [T{t.Id}]");
        if (open.Count > 25) sb.AppendLine($"- …and {open.Count - 25} more");
        return Db(sb.ToString(), open.Take(25).Select(TaskSource));
    }

    private static readonly WorkTaskStatus[] StatusOrder =
        [WorkTaskStatus.InProgress, WorkTaskStatus.Blocked, WorkTaskStatus.NotStarted, WorkTaskStatus.Completed];

    private static string StatusName(WorkTaskStatus s) => s switch
    {
        WorkTaskStatus.NotStarted => "Not started", WorkTaskStatus.InProgress => "In progress",
        WorkTaskStatus.Blocked => "Blocked", _ => "Completed",
    };

    private static string DueText(FactTask t, DateOnly today) =>
        t.Status == WorkTaskStatus.Completed || t.Due is null ? ""
        : t.Due < today ? $" — overdue by {today.DayNumber - t.Due.Value.DayNumber} day(s)"
        : t.Due == today ? " — due today" : $" — due {t.Due:ddd d MMM}";

    private static string ListLine(FactTask t, DateOnly today) => $"- {t.Title} ({t.Priority} priority){DueText(t, today)} [T{t.Id}]";

    /// <summary>"Show my tasks": every task grouped by status.</summary>
    private async Task<ChatAnswerDto> AllTasksAsync(DateOnly today, CancellationToken ct)
    {
        var all = await facts.GetAllTasksAsync(ct);
        if (all.Count == 0) return Db("You don't have any tasks yet.", []);
        return Db(GroupedByStatus($"You have **{all.Count}** task{(all.Count == 1 ? "" : "s")}:\n\n", all, today), all.Take(40).Select(TaskSource));
    }

    private static readonly HashSet<string> TitleStopWords = new(
        ["the", "and", "for", "with", "show", "find", "search", "list", "get", "give", "tell", "about", "what", "which", "who", "how",
         "my", "me", "all", "any", "task", "tasks", "details", "detail", "info", "status", "please", "can", "you", "are", "was", "is",
         "of", "to", "on", "in", "a", "an", "do", "does", "have", "has", "named", "called", "titled", "title", "where", "when"]);

    /// <summary>
    /// If the words of the question match a task title (or category/tag), answers with that task's details. Questions that
    /// are explicitly about notes skip this and go to note search.
    /// </summary>
    private async Task<ChatAnswerDto?> FindByTitleAsync(string question, DateOnly today, CancellationToken ct)
    {
        var q = question.ToLowerInvariant();
        if (System.Text.RegularExpressions.Regex.IsMatch(q, @"\b(notes?|wrote|written|mention\w*|journal)\b")) return null;

        var terms = System.Text.RegularExpressions.Regex.Matches(q, @"[a-z0-9]+").Select(m => m.Value)
            .Where(w => w.Length >= 3 && !TitleStopWords.Contains(w)).Distinct().ToList();
        if (terms.Count == 0) return null;

        var needed = Math.Max(1, (int)Math.Ceiling(terms.Count * 0.6));
        var hits = (await facts.GetAllTasksAsync(ct))
            .Select(t =>
            {
                var hay = (t.Title + " " + t.Category + " " + string.Join(' ', t.Tags)).ToLowerInvariant();
                return (Task: t, Score: terms.Count(term => hay.Contains(term, StringComparison.Ordinal)));
            })
            .Where(x => x.Score >= needed)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Task.Status == WorkTaskStatus.Completed).ThenBy(x => x.Task.Id)
            .Take(10).Select(x => x.Task).ToList();
        if (hits.Count == 0) return null;

        var sb = new StringBuilder(hits.Count == 1 ? "I found this task:\n\n" : $"I found **{hits.Count}** matching tasks:\n\n");
        foreach (var t in hits)
        {
            var extras = new List<string> { StatusName(t.Status).ToLowerInvariant(), $"{t.Priority} priority" };
            if (t.Category is not null) extras.Add(t.Category);
            if (t.Tags.Count > 0) extras.Add(string.Join(' ', t.Tags.Select(g => "#" + g)));
            sb.AppendLine($"- **{t.Title}** ({string.Join(", ", extras)}){DueText(t, today)} [T{t.Id}]");
        }
        return Db(sb.ToString().TrimEnd(), hits.Select(TaskSource));
    }

    private async Task<ChatAnswerDto> ByStatusAsync(WorkTaskStatus status, DateOnly today, CancellationToken ct)
    {
        var matching = (await facts.GetAllTasksAsync(ct)).Where(t => t.Status == status).ToList();
        var name = StatusName(status).ToLowerInvariant();
        if (matching.Count == 0) return Db($"You have no {name} tasks.", []);
        var sb = new StringBuilder($"You have **{matching.Count}** {name} task{(matching.Count == 1 ? "" : "s")}:\n\n");
        foreach (var t in matching.Take(30)) sb.AppendLine(ListLine(t, today));
        if (matching.Count > 30) sb.AppendLine($"- …and {matching.Count - 30} more");
        return Db(sb.ToString(), matching.Take(30).Select(TaskSource));
    }

    private async Task<ChatAnswerDto> ByPriorityAsync(TaskPriority priority, DateOnly today, CancellationToken ct)
    {
        // "High priority tasks" means high or above; open work only, since finished tasks are no longer a priority.
        var matching = (await facts.GetOpenTasksAsync(ct)).Where(t => priority >= TaskPriority.High ? t.Priority >= priority : t.Priority == priority).ToList();
        var label = (priority == TaskPriority.High ? "high or critical" : priority.ToString().ToLowerInvariant()) + " priority";
        if (matching.Count == 0) return Db($"You have no open {label} tasks.", []);
        var sb = new StringBuilder($"You have **{matching.Count}** open {label} task{(matching.Count == 1 ? "" : "s")}:\n\n");
        foreach (var t in matching.Take(30)) sb.AppendLine($"- {t.Title} ({StatusName(t.Status).ToLowerInvariant()}){DueText(t, today)} [T{t.Id}]");
        return Db(sb.ToString(), matching.Take(30).Select(TaskSource));
    }

    /// <summary>"Status wise" counts, with the tasks under each status.</summary>
    private async Task<ChatAnswerDto> StatusBreakdownAsync(DateOnly today, CancellationToken ct)
    {
        var all = await facts.GetAllTasksAsync(ct);
        if (all.Count == 0) return Db("You don't have any tasks yet.", []);
        var counts = StatusOrder.Select(s => $"{StatusName(s)}: **{all.Count(t => t.Status == s)}**");
        var header = $"You have **{all.Count}** tasks in total — {string.Join(" · ", counts)}.\n\n";
        return Db(GroupedByStatus(header, all, today), all.Take(40).Select(TaskSource));
    }

    private static string GroupedByStatus(string header, IReadOnlyList<FactTask> all, DateOnly today)
    {
        var sb = new StringBuilder(header);
        foreach (var status in StatusOrder)
        {
            var group = all.Where(t => t.Status == status).ToList();
            if (group.Count == 0) continue;
            sb.AppendLine($"**{StatusName(status)}** ({group.Count})");
            foreach (var t in group.Take(8)) sb.AppendLine(ListLine(t, today));
            if (group.Count > 8) sb.AppendLine($"- …and {group.Count - 8} more");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private async Task<ChatAnswerDto> OverdueAsync(DateOnly today, CancellationToken ct)
    {
        var overdue = (await facts.GetOpenTasksAsync(ct)).Where(t => t.Due < today).OrderBy(t => t.Due).ToList();
        if (overdue.Count == 0) return Db("You have no overdue tasks.", []);
        var sb = new StringBuilder($"You have **{overdue.Count}** overdue task{(overdue.Count == 1 ? "" : "s")}:\n\n");
        foreach (var t in overdue) sb.AppendLine($"- {TaskLine(t)} — overdue by {today.DayNumber - t.Due!.Value.DayNumber} day(s) [T{t.Id}]");
        return Db(sb.ToString(), overdue.Select(TaskSource));
    }

    private async Task<ChatAnswerDto> BlockersAsync(CancellationToken ct)
    {
        var b = await facts.GetOpenBlockersAsync(ct);
        if (b.Count == 0) return Db("You have no open blockers.", []);
        var sb = new StringBuilder($"You have **{b.Count}** open blocker{(b.Count == 1 ? "" : "s")}:\n\n");
        foreach (var x in b)
            sb.AppendLine($"- {x.Title}{(x.TaskTitle is null ? "" : $" (task: {x.TaskTitle})")} — since {x.IdentifiedOn:d MMM}{(x.Impact is null ? "" : $"; impact: {x.Impact}")} [B{x.Id}]");
        return Db(sb.ToString(), b.Select(x => new ChatSourceDto("blocker", x.Id, x.Title, x.IdentifiedOn)));
    }

    private async Task<ChatAnswerDto> DueAsync(ChatPlan plan, CancellationToken ct)
    {
        var open = (await facts.GetOpenTasksAsync(ct)).Where(t => t.Due >= plan.From && t.Due <= plan.To).OrderBy(t => t.Due).ToList();
        if (open.Count == 0) return Db($"Nothing open is due {plan.RangeLabel}.", []);
        var sb = new StringBuilder($"Due {plan.RangeLabel} ({open.Count}):\n\n");
        foreach (var t in open) sb.AppendLine($"- {TaskLine(t)} — due {t.Due:ddd d MMM} [T{t.Id}]");
        return Db(sb.ToString(), open.Select(TaskSource));
    }

    private async Task<ChatAnswerDto> WorkedOnAsync(ChatPlan plan, CancellationToken ct)
    {
        var f = await facts.GetRangeAsync(plan.From, plan.To, ct);
        if (f.Completed.Count == 0 && f.InProgress.Count == 0 && f.Notes.Count == 0 && f.Resolved.Count == 0)
            return Db($"I found nothing recorded for {plan.RangeLabel}: no completed tasks, notes or resolved blockers.", []);

        var sb = new StringBuilder($"Here is what your records show for **{plan.RangeLabel}**:\n\n");
        if (f.Completed.Count > 0) { sb.AppendLine("**Completed**"); foreach (var t in f.Completed) sb.AppendLine($"- {t.Title} [T{t.Id}]"); sb.AppendLine(); }
        if (f.InProgress.Count > 0) { sb.AppendLine("**In progress**"); foreach (var t in f.InProgress) sb.AppendLine($"- {t.Title} [T{t.Id}]"); sb.AppendLine(); }
        if (f.Resolved.Count > 0) { sb.AppendLine("**Blockers resolved**"); foreach (var b in f.Resolved) sb.AppendLine($"- {b.Title} [B{b.Id}]"); sb.AppendLine(); }
        if (f.Notes.Count > 0) { sb.AppendLine("**Notes**"); foreach (var n in f.Notes) sb.AppendLine($"- {Truncate(n.Content, 160)} [N{n.Id}]"); }
        return Db(sb.ToString().TrimEnd(), RangeSources(f));
    }

    // ----------------------------------------- narrative answers (model + records)

    /// <summary>
    /// "What should I focus on?" is answered with the computed urgency order (priority, due dates, status), because a small
    /// model asked to narrate it tended to repeat records. The AI-ranked version with reasons lives behind "Prioritise".
    /// </summary>
    private async Task<ChatAnswerDto> FocusAsync(DateOnly today, CancellationToken ct)
    {
        var open = (await facts.GetOpenTasksAsync(ct)).ToList();
        if (open.Count == 0) return Db("You have no open tasks, so there is nothing to prioritise.", []);
        var ordered = open.Select(t => (t, s: PrioritizationService.Score(new TaskFacts(t.Id, t.Title, t.Status, t.Priority,
                t.Due is { } d ? d.DayNumber - today.DayNumber : null, 0, null, null))))
            .OrderByDescending(x => x.s).ThenBy(x => x.t.Id).Select(x => x.t).Take(5).ToList();

        var sb = new StringBuilder("Based on priority, due dates and status, I'd focus on these first:\n\n");
        var rank = 1;
        foreach (var t in ordered)
        {
            var due = t.Due is { } d ? (d < today ? $" — overdue by {today.DayNumber - d.DayNumber} day(s)" : d == today ? " — due today" : $" — due {d:ddd d MMM}") : "";
            var note = t.Status == WorkTaskStatus.Blocked ? " — blocked, clear the blocker first" : "";
            sb.AppendLine($"{rank++}. {t.Title} ({t.Priority} priority){due}{note} [T{t.Id}]");
        }
        sb.AppendLine().Append("_For an AI-ranked order with reasons and risks, use **Prioritise** on the Tasks page._");
        return Db(sb.ToString(), ordered.Select(TaskSource));
    }

    private async Task<ChatAnswerDto> RangeNarrativeAsync(string question, ChatPlan plan, CancellationToken ct)
    {
        var f = await facts.GetRangeAsync(plan.From, plan.To, ct);
        if (f.IsEmpty) return Db($"I found no tasks, blockers or notes recorded for {plan.RangeLabel}.", []);

        var sb = new StringBuilder();
        foreach (var t in f.Completed) sb.AppendLine($"[T{t.Id}] Completed {t.CompletedOn:ddd d MMM}: {t.Title}");
        foreach (var t in f.InProgress) sb.AppendLine($"[T{t.Id}] In progress: {t.Title}");
        foreach (var t in f.Pending.Take(8)) sb.AppendLine($"[T{t.Id}] Pending ({t.Status}): {t.Title}");
        foreach (var b in f.BlockersEncountered) sb.AppendLine($"[B{b.Id}] Blocker ({b.Status}): {b.Title}");
        foreach (var b in f.Resolved) sb.AppendLine($"[B{b.Id}] Blocker resolved: {b.Title}{(b.ResolutionNotes is null ? "" : " — " + b.ResolutionNotes)}");
        foreach (var n in f.Notes) sb.AppendLine($"[N{n.Id}] Note {n.Date:ddd d MMM}: {Truncate(n.Content, 500)}");

        var fallbackText = (await WorkedOnAsync(plan, ct)).Answer;
        // A "finished/fixed" claim must be backed by a completed task, a resolved blocker, or a note that says so.
        var evidence = f.Completed.Select(t => t.Title)
            .Concat(f.Resolved.Select(b => b.Title + " " + b.ResolutionNotes))
            .Concat(f.Notes.SelectMany(n => n.Content.Split(['.', '!', '?', '\n'], StringSplitOptions.RemoveEmptyEntries)).Where(Grounding.ClaimsCompletion))
            .ToList();
        return await NarrateAsync("chat.range", question + "\n(Answer as short bullet points.)",
            $"Period: {plan.RangeLabel} ({plan.From:yyyy-MM-dd} to {plan.To:yyyy-MM-dd})\n" + sb,
            clock.Today, "database+ai", RangeSources(f).ToList(), fallbackText, ct, evidence);
    }

    private async Task<ChatAnswerDto> SemanticAsync(string question, DateOnly today, CancellationToken ct)
    {
        var result = await retrieval.SearchAsync(question, 5, ct);
        if (result.Hits.Count == 0)
            return new ChatAnswerDto("I couldn't find anything about that in your saved notes or summaries.", [], result.Mode, false, null);

        var tagOf = (RetrievalHit h) => h.Type switch { "note" => $"N{h.Id}", "summary" => $"S{h.Id}", _ => $"W{h.Id}" };
        var sources = result.Hits.Select(h => new ChatSourceDto(h.Type, h.Id, h.Title, h.Date)).ToList();
        var records = string.Join("\n\n", result.Hits.Select(h => $"[{tagOf(h)}] {h.Date:yyyy-MM-dd} ({h.Type}): {Truncate(h.Text, 900)}"));
        var fallback = "I found these related entries in your saved data:\n\n" + string.Join('\n', result.Hits.Select(h => $"- {h.Date:d MMM yyyy}: {Truncate(h.Text, 160)} [{tagOf(h)}]"));
        return await NarrateAsync("chat.semantic", question, records, today, result.Mode, sources, fallback, ct);
    }

    /// <summary>Asks the model to answer strictly from the given records; falls back to the plain database listing if AI is offline.</summary>
    private async Task<ChatAnswerDto> NarrateAsync(string feature, string question, string records, DateOnly today, string mode,
        IReadOnlyList<ChatSourceDto> sources, string fallback, CancellationToken ct, IReadOnlyList<string>? completionEvidence = null)
    {
        string reply;
        try
        {
            reply = await ai.CompleteAsync(new AiCompletionRequest(feature,
                [ChatTurn.System(Prompts.ChatAnswerSystem), ChatTurn.User(Prompts.ChatAnswerUser(question, records, today.ToString("yyyy-MM-dd (dddd)")))],
                0.1, options.CurrentValue.MaxOutputTokens), ct);
        }
        catch (AiUnavailableException) { return new ChatAnswerDto(fallback, sources, mode, false, OfflineNotice); }

        var text = AiJson.CleanVisibleText(reply);
        if (text.Length == 0)
            return new ChatAnswerDto(fallback, sources, mode, false, "The model returned an empty answer, so the matching records are listed instead.");

        // Verify the answer against the records before showing it. Small models sometimes invent or contradict details.
        string? verified = completionEvidence is not null
            ? Grounding.CleanBullets(text, records, 10, 0.5, completionEvidence)
            : Grounding.SupportRatio(text, records) >= 0.45 ? text : null;

        return verified is null
            ? new ChatAnswerDto(fallback, sources, mode, false, "The model's answer did not match your records closely enough, so the matching records are listed instead.")
            : new ChatAnswerDto(verified, sources, mode, true, null);
    }

    // --------------------------------------------------------------- helpers

    private static ChatAnswerDto Db(string answer, IEnumerable<ChatSourceDto> sources) =>
        new(answer, sources.ToList(), "database", false, null);

    private static ChatSourceDto TaskSource(FactTask t) => new("task", t.Id, t.Title, t.Due);

    private static IEnumerable<ChatSourceDto> RangeSources(RangeFacts f) =>
        f.Completed.Concat(f.InProgress).DistinctBy(t => t.Id).Select(t => new ChatSourceDto("task", t.Id, t.Title, t.CompletedOn ?? t.Due))
            .Concat(f.BlockersEncountered.Concat(f.Resolved).DistinctBy(b => b.Id).Select(b => new ChatSourceDto("blocker", b.Id, b.Title, b.IdentifiedOn)))
            .Concat(f.Notes.Select(n => new ChatSourceDto("note", n.Id, Truncate(n.Content, 70), n.Date)));

    private static string TaskLine(FactTask t) =>
        $"{t.Title} ({t.Status switch { WorkTaskStatus.NotStarted => "not started", WorkTaskStatus.InProgress => "in progress", WorkTaskStatus.Blocked => "blocked", _ => "completed" }}, {t.Priority} priority)";

    private static string Truncate(string s, int n)
    {
        var one = s.Replace("\r", " ").Replace('\n', ' ').Trim();
        return one.Length <= n ? one : one[..n].TrimEnd() + "…";
    }
}
