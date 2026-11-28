namespace PersonalWorkAssistant.Domain.Common;

/// <summary>Base for all persisted entities. Timestamps are always UTC.</summary>
public abstract class BaseEntity
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Entities that are hidden rather than physically removed.</summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAt { get; set; }
}
