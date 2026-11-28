using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Notes;

public record LinkedTaskDto(int Id, string Title, WorkTaskStatus Status);

public record NoteDto(int Id, string Content, DateOnly NoteDate, IReadOnlyList<LinkedTaskDto> Tasks,
    DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>NoteDate defaults to the user's today when omitted. Saving never triggers AI processing.</summary>
public record SaveNoteRequest(string Content, DateOnly? NoteDate, IReadOnlyList<int>? TaskIds);

public class NoteQuery
{
    public DateOnly? Date { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? Q { get; init; }
    public int? TaskId { get; init; }
}

public class SaveNoteRequestValidator : AbstractValidator<SaveNoteRequest>
{
    public SaveNoteRequestValidator()
    {
        RuleFor(x => x.Content).NotEmpty().MaximumLength(20000);
        RuleFor(x => x.TaskIds).Must(t => t is null || t.Count <= 50).WithMessage("At most 50 linked tasks.");
    }
}

public interface INoteService
{
    Task<IReadOnlyList<NoteDto>> ListAsync(NoteQuery query, CancellationToken ct);
    Task<NoteDto> GetAsync(int id, CancellationToken ct);
    Task<NoteDto> CreateAsync(SaveNoteRequest request, CancellationToken ct);
    Task<NoteDto> UpdateAsync(int id, SaveNoteRequest request, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}

public class NoteService(IAppDbContext db, IClientClock clock) : INoteService
{
    private IQueryable<WorkNote> WithTasks() => db.Notes.Include(n => n.TaskLinks).ThenInclude(l => l.Task);

    public async Task<IReadOnlyList<NoteDto>> ListAsync(NoteQuery q, CancellationToken ct)
    {
        var query = WithTasks().AsNoTracking();
        if (q.Date is { } d) query = query.Where(n => n.NoteDate == d);
        if (q.From is { } f) query = query.Where(n => n.NoteDate >= f);
        if (q.To is { } t) query = query.Where(n => n.NoteDate <= t);
        if (q.TaskId is { } tid) query = query.Where(n => n.TaskLinks.Any(l => l.TaskId == tid));
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var pattern = Like.Contains(q.Q);
            query = query.Where(n => EF.Functions.Like(n.Content, pattern, Like.Escape));
        }
        var items = await query.OrderByDescending(n => n.NoteDate).ThenByDescending(n => n.CreatedAt).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<NoteDto> GetAsync(int id, CancellationToken ct) =>
        ToDto(await WithTasks().AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new NotFoundException("Note", id));

    public async Task<NoteDto> CreateAsync(SaveNoteRequest r, CancellationToken ct)
    {
        var note = new WorkNote { Content = r.Content.Trim(), NoteDate = r.NoteDate ?? clock.Today };
        db.Notes.Add(note);
        await SetLinksAsync(note, r.TaskIds, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(note.Id, ct);
    }

    public async Task<NoteDto> UpdateAsync(int id, SaveNoteRequest r, CancellationToken ct)
    {
        var note = await WithTasks().FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new NotFoundException("Note", id);
        var content = r.Content.Trim();
        if (content != note.Content) { note.Embedding = null; note.EmbeddingModel = null; } // re-index after edits
        note.Content = content;
        if (r.NoteDate is { } d) note.NoteDate = d;
        await SetLinksAsync(note, r.TaskIds, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new NotFoundException("Note", id);
        db.Notes.Remove(note); // soft delete
        await db.SaveChangesAsync(ct);
    }

    private async Task SetLinksAsync(WorkNote note, IReadOnlyList<int>? taskIds, CancellationToken ct)
    {
        var wanted = (taskIds ?? []).Distinct().ToList();
        if (wanted.Count > 0)
        {
            var existing = await db.Tasks.Where(t => wanted.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
            var missing = wanted.Except(existing).ToList();
            if (missing.Count > 0) throw new BusinessRuleException($"Unknown task id(s): {string.Join(", ", missing)}.");
        }
        note.TaskLinks.RemoveAll(l => !wanted.Contains(l.TaskId));
        foreach (var tid in wanted.Where(t => note.TaskLinks.All(l => l.TaskId != t)))
            note.TaskLinks.Add(new NoteTaskLink { TaskId = tid });
    }

    public static NoteDto ToDto(WorkNote n) => new(n.Id, n.Content, n.NoteDate,
        n.TaskLinks.Select(l => new LinkedTaskDto(l.TaskId, l.Task.Title, l.Task.Status)).OrderBy(t => t.Title).ToList(),
        n.CreatedAt, n.UpdatedAt);
}
