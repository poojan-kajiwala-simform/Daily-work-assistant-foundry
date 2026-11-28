using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.AI.Chat;
using PersonalWorkAssistant.Application.AI.Extraction;
using PersonalWorkAssistant.Application.AI.Prioritization;
using PersonalWorkAssistant.Application.AI.Retrieval;
using PersonalWorkAssistant.Application.Tasks;

namespace PersonalWorkAssistant.API.Controllers;

public record SelectModelsRequest(string ChatModel, string? EmbeddingModel);

public class SelectModelsRequestValidator : AbstractValidator<SelectModelsRequest>
{
    public SelectModelsRequestValidator()
    {
        RuleFor(x => x.ChatModel).NotEmpty().MaximumLength(120);
        RuleFor(x => x.EmbeddingModel).MaximumLength(120);
    }
}

/// <summary>Runtime control, models, indexing and the AI features that are not tied to a single record.</summary>
[ApiController]
[Route("api/ai")]
public class AiController(
    IAiRuntimeStatus status, IAiRuntimeController runtime, IEmbeddingIndexer indexer,
    ITaskPrioritizationService prioritization) : ControllerBase
{
    [HttpGet("status")]
    public ActionResult<AiStatusDto> Status() => Ok(status.GetStatus());

    /// <summary>Starts (or retries) the local runtime. Returns immediately; poll /status for progress.</summary>
    [HttpPost("initialize")]
    public async Task<ActionResult<AiStatusDto>> Initialize(CancellationToken ct)
    {
        await runtime.InitializeAsync(ct);
        return Accepted(status.GetStatus());
    }

    [HttpGet("models")]
    public Task<IReadOnlyList<AiModelDto>> Models(CancellationToken ct) => runtime.ListModelsAsync(ct);

    [HttpPut("config")]
    public async Task<ActionResult<AiStatusDto>> SelectModels(SelectModelsRequest request, CancellationToken ct)
    {
        await runtime.SelectModelsAsync(request.ChatModel, request.EmbeddingModel, ct);
        return Accepted(status.GetStatus());
    }

    [HttpGet("index")]
    public Task<IndexStatusDto> IndexStatus(CancellationToken ct) => indexer.GetStatusAsync(ct);

    [HttpPost("reindex")]
    public async Task<IndexStatusDto> Reindex(CancellationToken ct)
    {
        await indexer.IndexPendingAsync(200, ct);
        return await indexer.GetStatusAsync(ct);
    }

    [HttpPost("prioritize")]
    public Task<PrioritizationResultDto> Prioritize(CancellationToken ct) => prioritization.RecommendAsync(ct);

    [HttpPost("prioritize/apply")]
    public Task<IReadOnlyList<TaskDto>> ApplyPriorities(ApplyPrioritiesRequest request, CancellationToken ct) =>
        prioritization.ApplyAsync(request, ct);
}

[ApiController]
[Route("api/chat")]
public class ChatController(IChatAssistantService chat) : ControllerBase
{
    [HttpPost]
    public Task<ChatAnswerDto> Ask(ChatRequest request, CancellationToken ct) => chat.AskAsync(request.Question, ct);
}

/// <summary>AI extraction for a saved note: a draft for review, then an explicit confirmation.</summary>
[ApiController]
[Route("api/notes/{noteId:int}")]
public class NoteExtractionController(ITaskExtractionService extraction) : ControllerBase
{
    [HttpPost("extract")]
    public Task<ExtractionDraftDto> Extract(int noteId, CancellationToken ct) => extraction.ExtractAsync(noteId, ct);

    [HttpPost("extract/confirm")]
    public Task<ConfirmExtractionResult> Confirm(int noteId, ConfirmExtractionRequest request, CancellationToken ct) =>
        extraction.ConfirmAsync(noteId, request, ct);
}
