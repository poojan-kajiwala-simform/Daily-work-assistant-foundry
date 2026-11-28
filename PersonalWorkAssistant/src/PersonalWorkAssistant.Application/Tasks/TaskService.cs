using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Tasks;

public interface ITaskService
{
    Task<IReadOnlyList<TaskDto>> ListAsync(TaskQuery query, CancellationToken ct);
    Task<TaskDto> GetAsync(int id, CancellationToken ct);
    Task<TaskDto> CreateAsync(SaveTaskRequest request, CancellationToken ct);
    Task<TaskDto> UpdateAsync(int id, SaveTaskRequest request, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
    Task<TaskDto> SetStatusAsync(int id, WorkTaskStatus status, CancellationToken ct);
    Task<TaskDto> SetPriorityAsync(int id, TaskPriority priority, CancellationToken ct);
    Task<IReadOnlyList<TaskHistoryDto>> HistoryAsync(int id, CancellationToken ct);
}

public class TaskService(IAppDbContext db, IClientClock clock) : ITaskService
{
    private IQueryable<WorkTask> WithDetails() => db.Tasks
        .Include(t => t.Category)
        .Include(t => t.DependsOnTask)
        .Include(t => t.TaskTags).ThenInclude(x => x.Tag)
        .Include(t => t.NoteLinks);

    public async Task<IReadOnlyList<TaskDto>> ListAsync(TaskQuery q, CancellationToken ct)
    {
        var today = clock.Today;
        var query = WithDetails().AsNoTracking();

        if (q.Status is { } s) query = query.Where(t => t.Status == s);
        if (q.Priority is { } p) query = query.Where(t => t.Priority == p);
        if (!string.IsNullOrWhiteSpace(q.Category)) query = query.Where(t => t.Category!.Name == q.Category);
        if (!string.IsNullOrWhiteSpace(q.Tag)) query = query.Where(t => t.TaskTags.Any(x => x.Tag.Name == q.Tag));
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var pattern = Like.Contains(q.Q);
            query = query.Where(t => EF.Functions.Like(t.Title, pattern, Like.Escape)
                                     || (t.Description != null && EF.Functions.Like(t.Description, pattern, Like.Escape)));
        }

        query = q.View switch
        {
            TaskView.Today => query.Where(t => t.Status != WorkTaskStatus.Completed && t.DueDate == today),
            TaskView.Overdue => query.Where(t => t.Status != WorkTaskStatus.Completed && t.DueDate < today),
            TaskView.Upcoming => query.Where(t => t.Status != WorkTaskStatus.Completed && t.DueDate > today),
            _ => query
        };

        // Items without a due date always sort last for due-date sorting.
        IOrderedQueryable<WorkTask> ordered = q.Sort switch
        {
            TaskSort.DueDate => (q.Desc
                ? query.OrderBy(t => t.DueDate == null).ThenByDescending(t => t.DueDate)
                : query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate)),
            TaskSort.Created => q.Desc ? query.OrderByDescending(t => t.CreatedAt) : query.OrderBy(t => t.CreatedAt),
            _ => q.Desc ? query.OrderByDescending(t => t.Priority) : query.OrderBy(t => t.Priority),
        };
        if (q.Sort != TaskSort.DueDate) ordered = ordered.ThenBy(t => t.DueDate == null).ThenBy(t => t.DueDate);
        ordered = ordered.ThenByDescending(t => t.CreatedAt);

        var items = await ordered.ToListAsync(ct);
        return items.Select(t => ToDto(t, today)).ToList();
    }

    public async Task<TaskDto> GetAsync(int id, CancellationToken ct) =>
        ToDto(await LoadAsync(id, ct, track: false), clock.Today);

    public async Task<TaskDto> CreateAsync(SaveTaskRequest r, CancellationToken ct)
    {
        var task = new WorkTask();
        await EnsureValidDependencyAsync(null, r.DependsOnTaskId, ct);
        Apply(task, r);
        if (task.Status == WorkTaskStatus.Completed) task.CompletedAt = DateTime.UtcNow;
        await ApplyCategoryAndTagsAsync(task, r, ct);
        task.History.Add(new TaskHistory { Field = "Created", NewValue = Trunc(task.Title) });
        // Record the initial status so reports can reconstruct what a task looked like at any point in time.
        if (task.Status != WorkTaskStatus.NotStarted)
            task.History.Add(new TaskHistory { Field = "Status", OldValue = WorkTaskStatus.NotStarted.ToString(), NewValue = task.Status.ToString() });
        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);
        return await GetAsync(task.Id, ct);
    }

    public async Task<TaskDto> UpdateAsync(int id, SaveTaskRequest r, CancellationToken ct)
    {
        var task = await LoadAsync(id, ct, track: true);
        await EnsureValidDependencyAsync(id, r.DependsOnTaskId, ct);

        var before = Snapshot(task);
        var oldStatus = task.Status;
        Apply(task, r);
        ApplyStatusSideEffects(task, oldStatus);
        await ApplyCategoryAndTagsAsync(task, r, ct);
        RecordChanges(task, before, task.Category?.Name);

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Task", id);
        db.Tasks.Remove(task); // soft delete (see AppDbContext)
        await db.SaveChangesAsync(ct);
    }

    public async Task<TaskDto> SetStatusAsync(int id, WorkTaskStatus status, CancellationToken ct)
    {
        var task = await LoadAsync(id, ct, track: true);
        if (task.Status != status)
        {
            var old = task.Status;
            task.History.Add(new TaskHistory { Field = "Status", OldValue = old.ToString(), NewValue = status.ToString() });
            task.Status = status;
            ApplyStatusSideEffects(task, old);
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(id, ct);
    }

    public async Task<TaskDto> SetPriorityAsync(int id, TaskPriority priority, CancellationToken ct)
    {
        var task = await LoadAsync(id, ct, track: true);
        if (task.Priority != priority)
        {
            task.History.Add(new TaskHistory { Field = "Priority", OldValue = task.Priority.ToString(), NewValue = priority.ToString() });
            task.Priority = priority;
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<TaskHistoryDto>> HistoryAsync(int id, CancellationToken ct)
    {
        if (!await db.Tasks.AnyAsync(t => t.Id == id, ct)) throw new NotFoundException("Task", id);
        return await db.TaskHistory.AsNoTracking()
            .Where(h => h.TaskId == id)
            .OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.Id)
            .Select(h => new TaskHistoryDto(h.Id, h.Field, h.OldValue, h.NewValue, h.CreatedAt))
            .ToListAsync(ct);
    }

    // ---- helpers ----

    private async Task<WorkTask> LoadAsync(int id, CancellationToken ct, bool track)
    {
        var q = track ? WithDetails() : WithDetails().AsNoTracking();
        return await q.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Task", id);
    }

    private static void Apply(WorkTask t, SaveTaskRequest r)
    {
        t.Title = r.Title.Trim();
        t.Description = Clean(r.Description);
        t.Status = r.Status;
        t.Priority = r.Priority;
        t.StartDate = r.StartDate;
        t.DueDate = r.DueDate;
        t.BlockerDescription = Clean(r.BlockerDescription);
        t.Comments = Clean(r.Comments);
        t.DependsOnTaskId = r.DependsOnTaskId;
    }

    /// <summary>CompletedAt is set when a task becomes Completed and cleared when it is reopened.</summary>
    private static void ApplyStatusSideEffects(WorkTask t, WorkTaskStatus old)
    {
        if (t.Status == WorkTaskStatus.Completed && old != WorkTaskStatus.Completed) t.CompletedAt = DateTime.UtcNow;
        else if (t.Status != WorkTaskStatus.Completed) t.CompletedAt = null;
    }

    private async Task ApplyCategoryAndTagsAsync(WorkTask task, SaveTaskRequest r, CancellationToken ct)
    {
        var catName = Clean(r.CategoryName);
        if (catName is null) { task.CategoryId = null; task.Category = null; }
        else
        {
            var cat = await db.Categories.FirstOrDefaultAsync(c => c.Name == catName, ct);
            if (cat is null) { cat = new Category { Name = catName }; db.Categories.Add(cat); }
            task.Category = cat;
        }

        var names = (r.Tags ?? []).Select(t => t.Trim()).Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        task.TaskTags.RemoveAll(x => !names.Contains(x.Tag.Name, StringComparer.OrdinalIgnoreCase));
        foreach (var name in names.Where(n => !task.TaskTags.Any(x => x.Tag.Name.Equals(n, StringComparison.OrdinalIgnoreCase))))
        {
            var tag = await db.Tags.FirstOrDefaultAsync(t => t.Name == name, ct);
            if (tag is null) { tag = new Tag { Name = name }; db.Tags.Add(tag); }
            task.TaskTags.Add(new WorkTaskTag { Tag = tag });
        }
    }

    private async Task EnsureValidDependencyAsync(int? taskId, int? dependsOnId, CancellationToken ct)
    {
        if (dependsOnId is null) return;
        if (dependsOnId == taskId) throw new BusinessRuleException("A task cannot depend on itself.");
        var current = dependsOnId;
        for (var depth = 0; current is not null && depth < 50; depth++)
        {
            var next = await db.Tasks.AsNoTracking().Where(t => t.Id == current)
                .Select(t => new { t.Id, t.DependsOnTaskId }).FirstOrDefaultAsync(ct);
            if (next is null) throw new BusinessRuleException("The task this depends on does not exist.");
            if (taskId is not null && next.DependsOnTaskId == taskId) throw new BusinessRuleException("This dependency would create a cycle.");
            current = next.DependsOnTaskId;
        }
    }

    private record Snap(string Title, string? Description, WorkTaskStatus Status, TaskPriority Priority,
        DateOnly? Start, DateOnly? Due, string? Category, string? Blocker, int? DependsOn);

    private static Snap Snapshot(WorkTask t) =>
        new(t.Title, t.Description, t.Status, t.Priority, t.StartDate, t.DueDate, t.Category?.Name, t.BlockerDescription, t.DependsOnTaskId);

    private static void RecordChanges(WorkTask t, Snap b, string? newCategory)
    {
        void Track(string field, string? o, string? n)
        {
            if (o != n) t.History.Add(new TaskHistory { Field = field, OldValue = Trunc(o), NewValue = Trunc(n) });
        }
        Track("Title", b.Title, t.Title);
        Track("Description", b.Description, t.Description);
        Track("Status", b.Status.ToString(), t.Status.ToString());
        Track("Priority", b.Priority.ToString(), t.Priority.ToString());
        Track("StartDate", b.Start?.ToString("yyyy-MM-dd"), t.StartDate?.ToString("yyyy-MM-dd"));
        Track("DueDate", b.Due?.ToString("yyyy-MM-dd"), t.DueDate?.ToString("yyyy-MM-dd"));
        Track("Category", b.Category, newCategory);
        Track("Blocker", b.Blocker, t.BlockerDescription);
        Track("DependsOn", b.DependsOn?.ToString(), t.DependsOnTaskId?.ToString());
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Trunc(string? s) => s is { Length: > 200 } ? s[..200] + "…" : s;

    public static TaskDto ToDto(WorkTask t, DateOnly today) => new(
        t.Id, t.Title, t.Description, t.Status, t.Priority, t.StartDate, t.DueDate, t.CompletedAt,
        t.CategoryId, t.Category?.Name, t.TaskTags.Select(x => x.Tag.Name).OrderBy(n => n).ToList(),
        t.BlockerDescription, t.Comments, t.DependsOnTaskId, t.DependsOnTask?.Title,
        t.NoteLinks.Select(l => l.NoteId).ToList(),
        t.Status != WorkTaskStatus.Completed && t.DueDate < today,
        t.CreatedAt, t.UpdatedAt);
}
