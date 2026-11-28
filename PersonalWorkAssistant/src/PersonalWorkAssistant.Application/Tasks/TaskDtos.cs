using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Tasks;

public record TaskDto(
    int Id, string Title, string? Description, WorkTaskStatus Status, TaskPriority Priority,
    DateOnly? StartDate, DateOnly? DueDate, DateTime? CompletedAt,
    int? CategoryId, string? CategoryName, IReadOnlyList<string> Tags,
    string? BlockerDescription, string? Comments,
    int? DependsOnTaskId, string? DependsOnTaskTitle, IReadOnlyList<int> NoteIds,
    bool IsOverdue, DateTime CreatedAt, DateTime UpdatedAt);

public record SaveTaskRequest(
    string Title, string? Description, WorkTaskStatus Status, TaskPriority Priority,
    DateOnly? StartDate, DateOnly? DueDate, string? CategoryName, IReadOnlyList<string>? Tags,
    string? BlockerDescription, string? Comments, int? DependsOnTaskId);

public record SetStatusRequest(WorkTaskStatus Status);
public record SetPriorityRequest(TaskPriority Priority);

public record TaskHistoryDto(int Id, string Field, string? OldValue, string? NewValue, DateTime ChangedAt);

public enum TaskView { All, Today, Overdue, Upcoming }
public enum TaskSort { Priority, DueDate, Created }

public class TaskQuery
{
    public WorkTaskStatus? Status { get; init; }
    public TaskPriority? Priority { get; init; }
    public string? Category { get; init; }
    public string? Tag { get; init; }
    public string? Q { get; init; }
    public TaskView View { get; init; } = TaskView.All;
    public TaskSort Sort { get; init; } = TaskSort.Priority;
    public bool Desc { get; init; } = true;
}
