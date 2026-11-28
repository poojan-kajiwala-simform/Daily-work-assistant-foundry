using System.Globalization;
using System.Text.RegularExpressions;
using PersonalWorkAssistant.Application.AI.Summaries;

namespace PersonalWorkAssistant.Application.AI.Chat;

public enum ChatIntent
{
    PendingTasks, OverdueTasks, OpenBlockers, DueSoon, WorkedOn, Focus, Accomplishments, SummarizeRange, Semantic,
    /// <summary>"Show my tasks", "list all tasks".</summary>
    AllTasks,
    /// <summary>"Tasks in progress", "completed tasks", "blocked tasks".</summary>
    TasksByStatus,
    /// <summary>"Status wise", "how many tasks", "task summary".</summary>
    StatusBreakdown,
    /// <summary>"High priority tasks", "critical tasks".</summary>
    TasksByPriority,
}

public record ChatPlan(ChatIntent Intent, DateOnly From, DateOnly To, string RangeLabel,
    Domain.WorkTaskStatus? Status = null, Domain.TaskPriority? Priority = null);

/// <summary>
/// Rule-based question router. Exact questions (status, dates, blockers) are answered from database queries, never by the
/// model's memory; only open-ended questions go to semantic search. Deterministic and unit tested.
/// </summary>
public static partial class ChatRouter
{
    [GeneratedRegex(@"\b(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"\b(?:on |last )?(monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b")]
    private static partial Regex Weekday();

    public static ChatPlan Plan(string question, DateOnly today)
    {
        var q = question.ToLowerInvariant().Trim();
        var (from, to, label) = ParseRange(q, today);

        var mentionsTask = Regex.IsMatch(q, @"\b(tasks?|to-?dos?|work items?)\b");
        var status = StatusWord(q);
        var priority = PriorityWord(q);

        ChatIntent intent;
        if (q.Contains("overdue") || q.Contains("past due") || q.Contains("late tasks")) intent = ChatIntent.OverdueTasks;
        else if (Regex.IsMatch(q, @"\bstatus[- ]?wise\b|\bby status\b|\b(?:task )?status(?: breakdown| summary| overview| report| counts?)?\b.*\btasks?\b|\btasks?\b.*\bstatus\b|\bstatus of (?:my |all )?tasks\b|\bhow many tasks\b|\btask (?:counts?|summary|overview|breakdown|statistics|stats)\b|\bnumber of tasks\b|\bcount (?:of )?(?:my )?tasks\b"))
            intent = ChatIntent.StatusBreakdown;
        // "blocked tasks" asks about tasks with Blocked status; "blockers" asks about blocker records.
        else if (mentionsTask && status == Domain.WorkTaskStatus.Blocked && label.Length == 0) intent = ChatIntent.TasksByStatus;
        else if (Regex.IsMatch(q, @"\bblock(?:er|ers|ed|ing)\b")) intent = ChatIntent.OpenBlockers;
        else if (mentionsTask && status is not null && label.Length == 0) intent = ChatIntent.TasksByStatus;
        else if (mentionsTask && priority is not null) intent = ChatIntent.TasksByPriority;
        else if (Regex.IsMatch(q, @"\b(pending|outstanding|unfinished|remaining|not done|still (?:to do|open|need)|open tasks|to-?do|incomplete)\b")) intent = ChatIntent.PendingTasks;
        else if (Regex.IsMatch(q, @"\b(focus|prioriti[sz]e|priorities|work on next|what next|should i (?:do|work|tackle|start))\b")) intent = ChatIntent.Focus;
        else if (Regex.IsMatch(q, @"\b(accomplish\w*|achievement\w*|achieved|highlights|wins)\b")) intent = ChatIntent.Accomplishments;
        else if (Regex.IsMatch(q, @"\bsummar(?:y|ize|ise)\b|\boverview\b|\brecap\b")) intent = ChatIntent.SummarizeRange;
        else if (Regex.IsMatch(q, @"\bdue\b|\bdeadline")) intent = ChatIntent.DueSoon;
        else if (Regex.IsMatch(q, @"\b(what did i (?:work|do|complete|finish|get done)|worked on|did i (?:complete|finish)|completed|finished|done)\b")) intent = ChatIntent.WorkedOn;
        else if (mentionsTask && label.Length == 0) intent = ChatIntent.AllTasks; // "show my tasks", "list all tasks"
        else intent = ChatIntent.Semantic;

        // Range-dependent intents default to something sensible when no date was mentioned.
        if (label.Length == 0)
        {
            (from, to, label) = intent switch
            {
                ChatIntent.SummarizeRange or ChatIntent.Accomplishments => (WeekMath.MondayOf(today), WeekMath.MondayOf(today).AddDays(6), "this week"),
                ChatIntent.WorkedOn => (today, today, "today"),
                ChatIntent.DueSoon => (today, today, "today"),
                _ => (today, today, ""),
            };
        }
        return new ChatPlan(intent, from, to, label, intent == ChatIntent.TasksByStatus ? status : null,
            intent == ChatIntent.TasksByPriority ? priority : null);
    }

    public static Domain.WorkTaskStatus? StatusWord(string q)
    {
        if (Regex.IsMatch(q, @"\b(in[- ]progress|ongoing|being worked on|working on|started)\b")) return Domain.WorkTaskStatus.InProgress;
        if (Regex.IsMatch(q, @"\bnot[- ]started\b|\bnew tasks\b|\bnot begun\b")) return Domain.WorkTaskStatus.NotStarted;
        if (Regex.IsMatch(q, @"\bblocked\b")) return Domain.WorkTaskStatus.Blocked;
        if (Regex.IsMatch(q, @"\b(completed|complete|done|finished|closed)\b")) return Domain.WorkTaskStatus.Completed;
        return null;
    }

    public static Domain.TaskPriority? PriorityWord(string q)
    {
        if (Regex.IsMatch(q, @"\b(critical|urgent|highest)\b")) return Domain.TaskPriority.Critical;
        if (Regex.IsMatch(q, @"\bhigh\b")) return Domain.TaskPriority.High;
        if (Regex.IsMatch(q, @"\bmedium\b")) return Domain.TaskPriority.Medium;
        if (Regex.IsMatch(q, @"\blow\b")) return Domain.TaskPriority.Low;
        return null;
    }

    public static (DateOnly From, DateOnly To, string Label) ParseRange(string q, DateOnly today)
    {
        if (q.Contains("day before yesterday")) { var d = today.AddDays(-2); return (d, d, "the day before yesterday"); }
        if (q.Contains("yesterday")) { var d = today.AddDays(-1); return (d, d, "yesterday"); }
        if (q.Contains("tomorrow")) { var d = today.AddDays(1); return (d, d, "tomorrow"); }
        if (q.Contains("last week") || q.Contains("previous week") || q.Contains("past week"))
        {
            var mon = WeekMath.MondayOf(today).AddDays(-7);
            return (mon, mon.AddDays(6), "last week");
        }
        if (q.Contains("this week") || q.Contains("current week") || q.Contains("so far this week"))
        {
            var mon = WeekMath.MondayOf(today);
            return (mon, mon.AddDays(6), "this week");
        }
        if (q.Contains("last month") || q.Contains("previous month"))
        {
            var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
            return (first, first.AddMonths(1).AddDays(-1), "last month");
        }
        if (q.Contains("this month"))
        {
            var first = new DateOnly(today.Year, today.Month, 1);
            return (first, first.AddMonths(1).AddDays(-1), "this month");
        }
        var iso = IsoDate().Match(q);
        if (iso.Success && DateOnly.TryParseExact(iso.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return (exact, exact, exact.ToString("yyyy-MM-dd"));
        var wd = Weekday().Match(q);
        if (wd.Success)
        {
            var target = Enum.Parse<DayOfWeek>(wd.Groups[1].Value, ignoreCase: true);
            var d = today;
            do d = d.AddDays(-1); while (d.DayOfWeek != target); // most recent past occurrence
            return (d, d, d.ToString("dddd d MMM", CultureInfo.InvariantCulture));
        }
        if (Regex.IsMatch(q, @"\btoday\b")) return (today, today, "today");
        return (today, today, "");
    }
}
