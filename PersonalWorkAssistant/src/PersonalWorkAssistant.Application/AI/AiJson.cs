using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PersonalWorkAssistant.Application.AI;

/// <summary>Defensive parsing for model output. Models wrap JSON in prose, code fences or reasoning tags.</summary>
public static partial class AiJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ThinkBlock();

    /// <summary>Removes reasoning blocks and code fences, leaving the visible answer.</summary>
    public static string CleanVisibleText(string text)
    {
        var t = ThinkBlock().Replace(text, "");
        var open = t.IndexOf("<think>", StringComparison.OrdinalIgnoreCase); // unterminated reasoning block
        if (open >= 0) t = t[..open];
        return t.Replace("```json", "```").Replace("```", "").Trim();
    }

    /// <summary>Returns the first balanced top-level JSON object in the text, or null.</summary>
    public static string? ExtractObject(string text)
    {
        var t = CleanVisibleText(text);
        var start = t.IndexOf('{');
        if (start < 0) return null;

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var i = start; i < t.Length; i++)
        {
            var c = t[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return t[start..(i + 1)];
        }
        return null;
    }

    /// <summary>Returns the first balanced top-level JSON object or array, whichever starts first, or null.</summary>
    public static string? ExtractJson(string text)
    {
        var t = CleanVisibleText(text);
        var start = t.IndexOfAny(['{', '[']);
        if (start < 0) return null;
        var (open, close) = t[start] == '{' ? ('{', '}') : ('[', ']');

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var i = start; i < t.Length; i++)
        {
            var c = t[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == open) depth++;
            else if (c == close && --depth == 0) return t[start..(i + 1)];
        }
        return null;
    }

    public static bool TryParse<T>(string text, out T? value) where T : class
    {
        value = null;
        var json = ExtractObject(text);
        if (json is null) return false;
        try
        {
            value = JsonSerializer.Deserialize<T>(json, Options);
            return value is not null;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Case/space/underscore-insensitive enum parsing with a few natural-language aliases handled by callers.</summary>
    public static string Normalize(string? s) =>
        string.Concat((s ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();
}

/// <summary>Runs a prompt that must return JSON; retries once with a repair instruction if the first reply is unusable.</summary>
public static class StructuredCompletion
{
    public static async Task<T> RunAsync<T>(ILocalAIService ai, string feature, string system, string user,
        CancellationToken ct, int? maxTokens = null, Func<string, T?>? parser = null) where T : class
    {
        T? Parse(string text)
        {
            if (parser is not null) return parser(text);
            return AiJson.TryParse<T>(text, out var v) ? v : null;
        }

        var messages = new List<ChatTurn> { ChatTurn.System(system), ChatTurn.User(user) };
        var reply = await ai.CompleteAsync(new AiCompletionRequest(feature, messages, 0.1, maxTokens), ct);
        if (Parse(reply) is { } value) return value;

        // One repair attempt: show the model its own output and ask for JSON only.
        messages.Add(new ChatTurn("assistant", string.IsNullOrWhiteSpace(reply) ? "(no reply)" : reply.Length > 3000 ? reply[..3000] : reply));
        messages.Add(ChatTurn.User("That was not valid JSON. Reply again with ONLY the JSON object described above, nothing else."));
        reply = await ai.CompleteAsync(new AiCompletionRequest(feature + ".repair", messages, 0.0, maxTokens), ct);
        if (Parse(reply) is { } repaired) return repaired;

        throw new AiResponseException("The local model did not return valid structured data. Try again, or choose a larger model in Settings.");
    }
}
