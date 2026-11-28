namespace PersonalWorkAssistant.Application.AI;

/// <summary>Bound from the "AI" configuration section. Model identifiers are never hardcoded elsewhere.</summary>
public class AiOptions
{
    public const string Section = "AI";

    /// <summary>Foundry Local model alias used for text generation.</summary>
    public string ChatModel { get; set; } = "qwen2.5-1.5b";

    /// <summary>Foundry Local model alias used for embeddings. Empty disables semantic search (keyword fallback is used).</summary>
    public string? EmbeddingModel { get; set; } = "qwen3-embedding-0.6b";

    public double Temperature { get; set; } = 0.2;
    public int MaxOutputTokens { get; set; } = 700;
    public int RequestTimeoutSeconds { get; set; } = 240;

    /// <summary>Start the runtime (and download/load the models) in the background when the API starts.</summary>
    public bool AutoInitialize { get; set; } = true;

    /// <summary>Optional override for where Foundry Local caches models.</summary>
    public string? ModelCacheDir { get; set; }

    /// <summary>Days to keep AI call metadata (never prompts or responses).</summary>
    public int InteractionRetentionDays { get; set; } = 30;
}

public record ChatTurn(string Role, string Content)
{
    public static ChatTurn System(string content) => new("system", content);
    public static ChatTurn User(string content) => new("user", content);
}

public record AiCompletionRequest(
    string Feature,
    IReadOnlyList<ChatTurn> Messages,
    double? Temperature = null,
    int? MaxTokens = null);

/// <summary>Text generation through the local model. Throws <see cref="Common.AiUnavailableException"/> when the model is not ready.</summary>
public interface ILocalAIService
{
    Task<string> CompleteAsync(AiCompletionRequest request, CancellationToken ct);
}

public interface IEmbeddingService
{
    bool IsAvailable { get; }
    string? ModelName { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct);
}

public record AiModelDto(string Alias, string Id, string Task, long? SizeMb, long? ContextLength, bool Cached);

public interface IAiRuntimeController
{
    /// <summary>Starts (or retries) initialization: runtime, model download, model load. Returns once the attempt has begun.</summary>
    Task InitializeAsync(CancellationToken ct);

    Task<IReadOnlyList<AiModelDto>> ListModelsAsync(CancellationToken ct);

    /// <summary>Persists the selected models to configuration and re-initializes the runtime with them.</summary>
    Task SelectModelsAsync(string chatModel, string? embeddingModel, CancellationToken ct);
}

/// <summary>The model replied, but not in a usable form (after a repair retry).</summary>
public class AiResponseException(string message) : Exception(message);
