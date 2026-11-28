using System.Text.Json;
using PersonalWorkAssistant.Application.AI;

namespace PersonalWorkAssistant.Application.AI.Extraction;

/// <summary>
/// Reads the model's reply for the extraction prompt. Small local models often ignore the requested envelope, so this
/// accepts the shapes they actually produce: the full object, a bare array of items, or a single item.
/// </summary>
public static class ExtractionParser
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    public static RawExtraction? Parse(string reply)
    {
        var json = AiJson.ExtractJson(reply);
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
                return new RawExtraction { Tasks = Items(root) };

            if (root.ValueKind != JsonValueKind.Object) return null;

            var result = new RawExtraction
            {
                Tasks = root.TryGetProperty("tasks", out var t) ? Items(t) : null,
                Blockers = root.TryGetProperty("blockers", out var b) ? Items(b) : null,
                FollowUps = Find(root, "followUps", "follow_ups", "followups") is { } f ? Items(f) : null,
            };
            if (result.Tasks is null && result.Blockers is null && result.FollowUps is null && root.TryGetProperty("title", out _))
                result.Tasks = [root.Deserialize<RawItem>(Options)!]; // the model returned just one item
            if (result.Tasks is null && result.Blockers is null && result.FollowUps is null)
                return root.EnumerateObject().Any() ? null : new RawExtraction(); // unknown shape => retry; "{}" => nothing found
            return result;
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement? Find(JsonElement obj, params string[] names)
    {
        foreach (var n in names) if (obj.TryGetProperty(n, out var v)) return v;
        return null;
    }

    private static List<RawItem>? Items(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var list = new List<RawItem>();
        foreach (var e in element.EnumerateArray())
        {
            if (e.ValueKind == JsonValueKind.String) { list.Add(new RawItem { Title = e.GetString() }); continue; } // ["do X", "do Y"]
            if (e.ValueKind != JsonValueKind.Object) continue;
            try { if (e.Deserialize<RawItem>(Options) is { } item) list.Add(item); } catch (JsonException) { /* skip malformed item */ }
        }
        return list;
    }
}
