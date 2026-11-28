using System.Globalization;
using System.Text.RegularExpressions;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Extraction;

/// <summary>
/// Turns untrusted model output into safe, grounded suggestions. Pure and deterministic so it can be unit tested.
/// Core rules: nothing is kept unless the note supports it; a priority is kept only if the supporting sentence states one;
/// a due date is never taken from the model but derived from the supporting sentence ("tomorrow", "friday", an explicit date).
/// </summary>
public static partial class ExtractionNormalizer
{
    public const int MaxTasks = 20, MaxBlockers = 10, MaxTitle = 200;

    [GeneratedRegex(@"\b(urgent|asap|critical|top priority|high priority|highest priority|important|immediately|must|crucial|p0|p1|blocker|low priority|minor|nice to have|when (?:i|we) (?:can|get time)|medium priority|normal priority|p2|p3)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PriorityCue();

    [GeneratedRegex(@"\b(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"\b(next\s+)?(monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    [GeneratedRegex(@"\b(today|tonight|eod|end of (?:the )?day)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TodayCue();

    [GeneratedRegex(@"\btomorrow\b", RegexOptions.IgnoreCase)]
    private static partial Regex TomorrowCue();

    [GeneratedRegex(@"[a-z0-9]{4,}")]
    private static partial Regex Word();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n+")]
    private static partial Regex SentenceSplit();

    public static (IReadOnlyList<ExtractedTaskDto> Tasks, IReadOnlyList<ExtractedBlockerDto> Blockers, List<string> Warnings) Normalize(
        RawExtraction raw, string note, DateOnly noteDate, IReadOnlyList<(int Id, string Title)> existingTasks)
    {
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tasks = new List<ExtractedTaskDto>();
        var dropped = 0;

        void AddTasks(IEnumerable<RawItem>? items, string kind)
        {
            foreach (var item in items ?? [])
            {
                var title = Clean(item.Title, MaxTitle);
                if (title is null || !seen.Add(Key(title))) { dropped++; continue; }
                if (!IsSupportedByNote(note, title, item.Evidence)) { dropped++; continue; }

                var sentence = BestSentence(note, title, item.Evidence);

                var priority = ParsePriority(item.Priority);
                if (priority is not null && !PriorityCue().IsMatch(sentence)) priority = null;

                // The model only signals that a deadline exists; the date itself is computed from the note's own words.
                var due = Clean(item.DueDate, 40) is null ? null : DeriveDate(sentence, noteDate);

                var dup = FindDuplicate(title, existingTasks);
                tasks.Add(new ExtractedTaskDto(
                    title, Clean(item.Description, 4000), ParseStatus(item.Status), priority, due,
                    Clean(item.DependsOn, 200), Clean(sentence, 400), kind, dup?.Id, dup?.Title)); // evidence is always a real sentence from the note
                if (tasks.Count >= MaxTasks) return;
            }
        }
        AddTasks(raw.Tasks, "action");
        if (tasks.Count < MaxTasks) AddTasks(raw.FollowUps, "followUp");

        var blockers = new List<ExtractedBlockerDto>();
        foreach (var b in raw.Blockers ?? [])
        {
            var title = Clean(b.Title, MaxTitle);
            if (title is null || !seen.Add("b:" + Key(title))) { dropped++; continue; }
            if (!IsSupportedByNote(note, title, b.Evidence)) { dropped++; continue; }
            blockers.Add(new ExtractedBlockerDto(title, Clean(b.Description, 4000), Clean(b.Evidence, 400)));
            if (blockers.Count >= MaxBlockers) break;
        }

        if (dropped > 0)
            warnings.Add($"{dropped} suggestion{(dropped == 1 ? " was" : "s were")} discarded because the note did not clearly support {(dropped == 1 ? "it" : "them")}.");
        return (tasks, blockers, warnings);
    }

    /// <summary>
    /// The sentence in the note that supports an item: the model's evidence if it really occurs in the note, otherwise the
    /// sentence sharing the most words with the title/evidence. Falls back to the whole note for very short notes.
    /// </summary>
    public static string BestSentence(string note, string title, string? evidence)
    {
        var sentences = SentenceSplit().Split(note).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        if (sentences.Count == 0) return note;

        if (!string.IsNullOrWhiteSpace(evidence))
        {
            var ev = Collapse(evidence);
            var exact = sentences.FirstOrDefault(s => Collapse(s).Contains(ev) || ev.Contains(Collapse(s)));
            if (exact is not null) return exact;
        }

        var wanted = Words(title + " " + evidence);
        return sentences.OrderByDescending(s => Words(s).Intersect(wanted).Count()).First();
    }

    /// <summary>Resolves a date from the sentence's own wording. Null when it contains nothing we can compute.</summary>
    public static DateOnly? DeriveDate(string sentence, DateOnly noteDate)
    {
        var iso = IsoDate().Match(sentence);
        if (iso.Success && ParseDate(iso.Groups[1].Value, noteDate) is { } explicitDate) return explicitDate;
        if (TomorrowCue().IsMatch(sentence)) return noteDate.AddDays(1);
        if (TodayCue().IsMatch(sentence)) return noteDate;

        var wd = Weekday().Match(sentence);
        if (wd.Success)
        {
            var target = Enum.Parse<DayOfWeek>(wd.Groups[2].Value, ignoreCase: true);
            var days = ((int)target - (int)noteDate.DayOfWeek + 7) % 7;
            if (days == 0 && wd.Groups[1].Success) days = 7; // "next friday" said on a friday
            return noteDate.AddDays(days);
        }
        return null;
    }

    /// <summary>A title is supported if most of its meaningful words occur in the note.</summary>
    public static bool IsSupportedByNote(string note, string title, string? evidence)
    {
        var noteWords = Words(note);
        var titleWords = Words(title).ToList();
        if (titleWords.Count == 0) return false;
        var hits = titleWords.Count(w => noteWords.Contains(w) || noteWords.Any(n => n.StartsWith(Stem(w)) || w.StartsWith(Stem(n))));
        var titleRatio = (double)hits / titleWords.Count;

        var evidenceOk = !string.IsNullOrWhiteSpace(evidence) && Collapse(note).Contains(Collapse(evidence));
        return titleRatio >= 0.5 || (evidenceOk && titleRatio >= 0.3);
    }

    private static HashSet<string> Words(string? s) => Word().Matches((s ?? "").ToLowerInvariant()).Select(m => m.Value).ToHashSet();
    private static string Stem(string w) => w.Length > 5 ? w[..5] : w;
    private static string Collapse(string s) => Regex.Replace(s.ToLowerInvariant(), @"\s+", " ").Trim().TrimEnd('.');

    public static WorkTaskStatus ParseStatus(string? s) => AiJson.Normalize(s) switch
    {
        "completed" or "complete" or "done" or "finished" => WorkTaskStatus.Completed,
        "inprogress" or "doing" or "started" or "ongoing" or "wip" => WorkTaskStatus.InProgress,
        "blocked" => WorkTaskStatus.Blocked,
        _ => WorkTaskStatus.NotStarted,
    };

    public static TaskPriority? ParsePriority(string? s) => AiJson.Normalize(s) switch
    {
        "low" => TaskPriority.Low,
        "medium" or "normal" => TaskPriority.Medium,
        "high" => TaskPriority.High,
        "critical" or "urgent" => TaskPriority.Critical,
        _ => null, // "null", "none", "unknown", "" all mean "not specified"
    };

    public static DateOnly? ParseDate(string? s, DateOnly noteDate)
    {
        if (!DateOnly.TryParseExact(s?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return null;
        return d >= noteDate.AddDays(-30) && d <= noteDate.AddDays(366) ? d : null;
    }

    private static (int Id, string Title)? FindDuplicate(string title, IReadOnlyList<(int Id, string Title)> existing)
    {
        var key = Key(title);
        foreach (var e in existing)
            if (Key(e.Title) == key || Jaccard(title, e.Title) >= 0.8) return e;
        return null;
    }

    private static double Jaccard(string a, string b)
    {
        var x = Words(a);
        var y = Words(b);
        if (x.Count == 0 || y.Count == 0) return 0;
        return (double)x.Intersect(y).Count() / x.Union(y).Count();
    }

    private static string Key(string s) => AiJson.Normalize(s);

    private static string? Clean(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (AiJson.Normalize(t) is "null" or "none" or "na" or "unknown") return null;
        return t.Length > max ? t[..max].TrimEnd() : t;
    }
}
