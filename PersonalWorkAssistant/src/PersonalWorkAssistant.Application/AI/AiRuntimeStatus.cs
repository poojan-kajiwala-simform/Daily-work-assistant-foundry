namespace PersonalWorkAssistant.Application.AI;

public enum AiState { Unavailable, Initializing, ModelLoading, Available, Error }

public record AiStatusDto(
    AiState State,
    string Message,
    string? ChatModel,
    string? EmbeddingModel,
    int? ProgressPercent = null,
    bool EmbeddingsAvailable = false);

/// <summary>Reports the state of the local AI runtime (Microsoft Foundry Local).</summary>
public interface IAiRuntimeStatus
{
    AiStatusDto GetStatus();
}
