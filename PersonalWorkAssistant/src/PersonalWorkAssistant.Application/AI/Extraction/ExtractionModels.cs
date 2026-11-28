using PersonalWorkAssistant.Application.Blockers;
using PersonalWorkAssistant.Application.Tasks;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Extraction;

/// <summary>Raw JSON shape requested from the model. All strings: the model is not trusted to emit valid enums or dates.</summary>
public class RawExtraction
{
    public List<RawItem>? Tasks { get; set; }
    public List<RawItem>? Blockers { get; set; }
    public List<RawItem>? FollowUps { get; set; }
}

public class RawItem
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? DueDate { get; set; }
    public string? DependsOn { get; set; }
    public string? Evidence { get; set; }
}

/// <summary>A validated suggestion shown on the review screen. Nothing here is persisted.</summary>
public record ExtractedTaskDto(
    string Title, string? Description, WorkTaskStatus Status, TaskPriority? Priority, DateOnly? DueDate,
    string? DependsOn, string? Evidence, string Kind, int? PossibleDuplicateOfTaskId, string? PossibleDuplicateTitle);

public record ExtractedBlockerDto(string Title, string? Description, string? Evidence);

public record ExtractionDraftDto(
    int NoteId, IReadOnlyList<ExtractedTaskDto> Tasks, IReadOnlyList<ExtractedBlockerDto> Blockers,
    IReadOnlyList<string> Warnings, string Model);

/// <summary>Body of the confirmation call: the (possibly edited) items the user chose to keep.</summary>
public record ConfirmExtractionRequest(IReadOnlyList<SaveTaskRequest>? Tasks, IReadOnlyList<SaveBlockerRequest>? Blockers);

public record ConfirmExtractionResult(IReadOnlyList<TaskDto> Tasks, IReadOnlyList<BlockerDto> Blockers);
