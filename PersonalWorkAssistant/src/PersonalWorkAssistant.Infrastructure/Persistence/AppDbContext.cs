using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;
using PersonalWorkAssistant.Domain.Common;

namespace PersonalWorkAssistant.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<WorkTask> Tasks => Set<WorkTask>();
    public DbSet<WorkNote> Notes => Set<WorkNote>();
    public DbSet<WorkBlocker> Blockers => Set<WorkBlocker>();
    public DbSet<TaskHistory> TaskHistory => Set<TaskHistory>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<WorkTaskTag> TaskTags => Set<WorkTaskTag>();
    public DbSet<NoteTaskLink> NoteTaskLinks => Set<NoteTaskLink>();
    public DbSet<DailySummary> DailySummaries => Set<DailySummary>();
    public DbSet<WeeklySummary> WeeklySummaries => Set<WeeklySummary>();
    public DbSet<AIInteraction> AIInteractions => Set<AIInteraction>();

    // SQLite drops DateTime.Kind; make every timestamp round-trip as UTC.
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? v.Value.ToUniversalTime() : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Global soft-delete filter for every ISoftDeletable entity.
        foreach (var type in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ISoftDeletable).IsAssignableFrom(t.ClrType)))
        {
            var p = Expression.Parameter(type.ClrType, "e");
            var body = Expression.Equal(
                Expression.Property(p, nameof(ISoftDeletable.IsDeleted)),
                Expression.Constant(false));
            type.SetQueryFilter(Expression.Lambda(body, p));
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        // Convert deletes of soft-deletable entities into soft deletes.
        foreach (var entry in ChangeTracker.Entries<ISoftDeletable>().Where(e => e.State == EntityState.Deleted))
        {
            entry.State = EntityState.Modified;
            entry.Entity.IsDeleted = true;
            entry.Entity.DeletedAt = now;
            if (entry.Entity is BaseEntity b) b.UpdatedAt = now;
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
