using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;

namespace PersonalWorkAssistant.Infrastructure.AI;

/// <summary>Persists model selection to the git-ignored appsettings.Local.json so it survives restarts.</summary>
public class AiConfigWriter(IHostEnvironment env)
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public void SaveModels(string chatModel, string? embeddingModel)
    {
        var path = Path.Combine(env.ContentRootPath, "appsettings.Local.json");
        JsonObject root;
        try { root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? new JsonObject() : new JsonObject(); }
        catch (JsonException) { root = new JsonObject(); }

        var ai = root["AI"] as JsonObject ?? new JsonObject();
        ai["ChatModel"] = chatModel;
        ai["EmbeddingModel"] = embeddingModel ?? "";
        root["AI"] = ai;

        File.WriteAllText(path, root.ToJsonString(Pretty));
    }
}
