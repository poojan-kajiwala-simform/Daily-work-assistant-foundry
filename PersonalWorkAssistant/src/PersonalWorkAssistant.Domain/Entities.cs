using PersonalWorkAssistant.Domain.Common;

namespace PersonalWorkAssistant.Domain;

public class Category : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Color { get; set; }
}

public class Tag : BaseEntity
{
    public string Name { get; set; } = "";
}

public class WorkTask : BaseEntity, ISoftDeletable
{
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public WorkTaskStatus Status { get; set; } = WorkTaskStatus.NotStarted;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    // Calendar dates (no time zone). Timestamps such as CompletedAt are UTC.
    public DateOnly? StartDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTime? CompletedAt { get; set; }

    public int? CategoryId { get; set; }
    public Category? Category { get; set; }

    public string? BlockerDescription { get; set; }
    public string? Comments { get; set; }

    public int? DependsOnTaskId { get; set; }
    public WorkTask? DependsOnTask { get; set; }

    public List<WorkTaskTag> TaskTags { get; set; } = [];
    public List<NoteTaskLink> NoteLinks { get; set; } = [];
    public List<TaskHistory> History { get; set; } = [];
    public List<WorkBlocker> Blockers { get; set; } = [];

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public class WorkNote : BaseEntity, ISoftDeletable
{
    public string Content { get; set; } = "";
    public DateOnly NoteDate { get; set; }
    public List<NoteTaskLink> TaskLinks { get; set; } = [];

    /// <summary>Semantic-search vector (little-endian float32). Null until indexed or after the content changes.</summary>
    public byte[]? Embedding { get; set; }
    public string? EmbeddingModel { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public class WorkBlocker : BaseEntity, ISoftDeletable
{
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int? TaskId { get; set; }
    public WorkTask? Task { get; set; }
    public DateOnly IdentifiedOn { get; set; }
    public BlockerStatus Status { get; set; } = BlockerStatus.Open;
    public string? Impact { get; set; }
    public string? ResolutionNotes { get; set; }
    public DateTime? ResolvedAt { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// <summary>One saved end-of-day summary per local calendar date.</summary>
public class DailySummary : BaseEntity
{
    public DateOnly Date { get; set; }
    public string Content { get; set; } = "";
    /// <summary>Chat model that produced the original draft (null if written by hand).</summary>
    public string? GeneratedWithModel { get; set; }
    public byte[]? Embedding { get; set; }
    public string? EmbeddingModel { get; set; }
}

/// <summary>One saved weekly report per week, identified by the Monday that starts it.</summary>
public class WeeklySummary : BaseEntity
{
    public DateOnly WeekStart { get; set; }
    public string Content { get; set; } = "";
    public string? GeneratedWithModel { get; set; }
    public byte[]? Embedding { get; set; }
    public string? EmbeddingModel { get; set; }
}

/// <summary>Metadata about a local-AI call. Never stores prompts or responses; pruned after a retention period.</summary>
public class AIInteraction : BaseEntity
{
    public string Feature { get; set; } = "";
    public string? Model { get; set; }
    public int DurationMs { get; set; }
    public bool Success { get; set; }
    public string? ErrorCode { get; set; }
}

public class TaskHistory : BaseEntity
{
    public int TaskId { get; set; }
    public WorkTask Task { get; set; } = null!;
    /// <summary>"Created" for the creation entry, otherwise the changed field name.</summary>
    public string Field { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}

public class WorkTaskTag
{
    public int TaskId { get; set; }
    public WorkTask Task { get; set; } = null!;
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}

public class NoteTaskLink
{
    public int NoteId { get; set; }
    public WorkNote Note { get; set; } = null!;
    public int TaskId { get; set; }
    public WorkTask Task { get; set; } = null!;
}
