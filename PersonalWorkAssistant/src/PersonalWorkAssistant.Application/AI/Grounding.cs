using System.Text.RegularExpressions;

namespace PersonalWorkAssistant.Application.AI;

/// <summary>Cheap, deterministic checks that model-written text stays tied to the records it was given.</summary>
public static partial class Grounding
{
    public const string NoInformation = "No information recorded.";

    [GeneratedRegex(@"[a-z0-9]{4,}")]
    private static partial Regex Word();

    private static readonly HashSet<string> Filler = new(
        ["this", "that", "with", "from", "have", "been", "were", "also", "work", "task", "tasks", "week", "today", "tomorrow",
         "completed", "complete", "finished", "successfully", "progress", "pending", "still", "will", "need", "needs", "next",
         "focus", "ensure", "ensuring", "continue", "continued", "recorded", "records", "their", "they", "them", "which", "while"]);

    /// <summary>Share of a sentence's meaningful words (4+ letters, excluding filler) that occur in the source facts.</summary>
    public static double SupportRatio(string sentence, string sourceFacts)
    {
        var source = Word().Matches(sourceFacts.ToLowerInvariant()).Select(m => m.Value).ToHashSet();
        var words = Word().Matches(sentence.ToLowerInvariant()).Select(m => m.Value).Where(w => !Filler.Contains(w)).Distinct().ToList();
        if (words.Count == 0) return 1; // nothing substantive to contradict
        var hits = words.Count(w => source.Contains(w) || source.Any(s => s.StartsWith(Prefix(w)) || w.StartsWith(Prefix(s))));
        return (double)hits / words.Count;
    }

    private static string Prefix(string w) => w.Length > 5 ? w[..5] : w;

    [GeneratedRegex(@"\b(resolved|fixed|completed|finished|delivered|shipped|deployed|launched|implemented|solved|closed|released|merged|done|achieved|accomplished)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CompletionClaim();

    [GeneratedRegex(@"\[[^\]]*\]|\{[^}]*\}|<[^>]*>")]
    private static partial Regex Placeholder();

    /// <summary>True when the text asserts that something was finished, fixed or delivered.</summary>
    public static bool ClaimsCompletion(string text) => CompletionClaim().IsMatch(text);

    /// <summary>
    /// Cleans a model-written bullet list: removes reasoning tags and non-bullet chatter, and drops bullets that are not
    /// supported by the facts. Bullets that claim something was finished must be backed by <paramref name="completionEvidence"/>
    /// (completed tasks, resolved blockers, or note sentences that themselves say so). Returns null when nothing usable remains
    /// (the caller then falls back to a deterministic text).
    /// </summary>
    public static string? CleanBullets(string modelText, string sourceFacts, int maxBullets, double minSupport = 0.5,
        IReadOnlyList<string>? completionEvidence = null)
    {
        var text = AiJson.CleanVisibleText(modelText);
        if (text.Contains("No information recorded", StringComparison.OrdinalIgnoreCase) && text.Length < 60) return NoInformation;

        var bullets = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            line = Regex.Replace(line, @"^(?:[-*•]|\d+[.)])\s*", "");
            if (line.Length < 4 || line.StartsWith('#')) continue;
            if (!raw.TrimStart().StartsWith('-') && !raw.TrimStart().StartsWith('*') && !raw.TrimStart().StartsWith('•') && !Regex.IsMatch(raw.TrimStart(), @"^\d+[.)]"))
                continue; // not a bullet: intro/outro chatter
            if (Placeholder().IsMatch(line)) continue; // "[Team member]" style template leftovers
            if (SupportRatio(line, sourceFacts) < minSupport) continue;
            if (completionEvidence is not null && ClaimsCompletion(line) && !completionEvidence.Any(e => SupportRatio(line, e) >= 0.5)) continue;
            bullets.Add("- " + line.TrimEnd());
            if (bullets.Count >= maxBullets) break;
        }
        return bullets.Count == 0 ? null : string.Join('\n', bullets);
    }

    /// <summary>Cleans a short paragraph (overview). Returns null if it is empty or clearly unsupported.</summary>
    public static string? CleanParagraph(string modelText, string sourceFacts, double minSupport = 0.45)
    {
        var text = AiJson.CleanVisibleText(modelText).Replace("\r", "").Trim();
        if (text.Length == 0) return null;
        if (text.Contains("No information recorded", StringComparison.OrdinalIgnoreCase) && text.Length < 60) return NoInformation;
        text = Regex.Replace(text, @"\s*\n+\s*", " ");
        return SupportRatio(text, sourceFacts) >= minSupport ? text : null;
    }
}
