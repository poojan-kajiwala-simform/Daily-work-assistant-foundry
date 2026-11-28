using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Infrastructure.Persistence;

internal class CategoryConfig : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.Property(x => x.Name).HasMaxLength(80).IsRequired().UseCollation("NOCASE");
        b.Property(x => x.Color).HasMaxLength(16);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal class TagConfig : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.Property(x => x.Name).HasMaxLength(40).IsRequired().UseCollation("NOCASE");
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal class WorkTaskConfig : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> b)
    {
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.BlockerDescription).HasMaxLength(2000);
        b.Property(x => x.Comments).HasMaxLength(4000);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.DependsOnTask).WithMany().HasForeignKey(x => x.DependsOnTaskId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.Status);
        b.HasIndex(x => x.Priority);
        b.HasIndex(x => x.DueDate);
        b.HasIndex(x => x.CompletedAt);
    }
}

internal class WorkNoteConfig : IEntityTypeConfiguration<WorkNote>
{
    public void Configure(EntityTypeBuilder<WorkNote> b)
    {
        b.Property(x => x.Content).HasMaxLength(20000).IsRequired();
        b.Property(x => x.EmbeddingModel).HasMaxLength(120);
        b.HasIndex(x => x.NoteDate);
    }
}

internal class WorkBlockerConfig : IEntityTypeConfiguration<WorkBlocker>
{
    public void Configure(EntityTypeBuilder<WorkBlocker> b)
    {
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.Impact).HasMaxLength(2000);
        b.Property(x => x.ResolutionNotes).HasMaxLength(4000);
        b.HasOne(x => x.Task).WithMany(t => t.Blockers).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.Status);
        b.HasIndex(x => x.TaskId);
    }
}

internal class DailySummaryConfig : IEntityTypeConfiguration<DailySummary>
{
    public void Configure(EntityTypeBuilder<DailySummary> b)
    {
        b.Property(x => x.Content).HasMaxLength(60000).IsRequired();
        b.Property(x => x.GeneratedWithModel).HasMaxLength(120);
        b.Property(x => x.EmbeddingModel).HasMaxLength(120);
        b.HasIndex(x => x.Date).IsUnique();
    }
}

internal class WeeklySummaryConfig : IEntityTypeConfiguration<WeeklySummary>
{
    public void Configure(EntityTypeBuilder<WeeklySummary> b)
    {
        b.Property(x => x.Content).HasMaxLength(100000).IsRequired();
        b.Property(x => x.GeneratedWithModel).HasMaxLength(120);
        b.Property(x => x.EmbeddingModel).HasMaxLength(120);
        b.HasIndex(x => x.WeekStart).IsUnique();
    }
}

internal class AIInteractionConfig : IEntityTypeConfiguration<AIInteraction>
{
    public void Configure(EntityTypeBuilder<AIInteraction> b)
    {
        b.Property(x => x.Feature).HasMaxLength(60).IsRequired();
        b.Property(x => x.Model).HasMaxLength(120);
        b.Property(x => x.ErrorCode).HasMaxLength(60);
        b.HasIndex(x => x.CreatedAt);
    }
}

internal class TaskHistoryConfig : IEntityTypeConfiguration<TaskHistory>
{
    public void Configure(EntityTypeBuilder<TaskHistory> b)
    {
        b.Property(x => x.Field).HasMaxLength(60).IsRequired();
        b.Property(x => x.OldValue).HasMaxLength(500);
        b.Property(x => x.NewValue).HasMaxLength(500);
        b.HasOne(x => x.Task).WithMany(t => t.History).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TaskId, x.CreatedAt });
        // Hide history of soft-deleted tasks (matches the task's own filter).
        b.HasQueryFilter(x => !x.Task.IsDeleted);
    }
}

internal class WorkTaskTagConfig : IEntityTypeConfiguration<WorkTaskTag>
{
    public void Configure(EntityTypeBuilder<WorkTaskTag> b)
    {
        b.HasKey(x => new { x.TaskId, x.TagId });
        b.HasOne(x => x.Task).WithMany(t => t.TaskTags).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
        b.HasQueryFilter(x => !x.Task.IsDeleted);
    }
}

internal class NoteTaskLinkConfig : IEntityTypeConfiguration<NoteTaskLink>
{
    public void Configure(EntityTypeBuilder<NoteTaskLink> b)
    {
        b.HasKey(x => new { x.NoteId, x.TaskId });
        b.HasOne(x => x.Note).WithMany(n => n.TaskLinks).HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Task).WithMany(t => t.NoteLinks).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.TaskId);
        b.HasQueryFilter(x => !x.Task.IsDeleted && !x.Note.IsDeleted);
    }
}
