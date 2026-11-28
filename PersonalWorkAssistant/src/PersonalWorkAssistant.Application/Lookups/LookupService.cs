using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Lookups;

public record NameCount(string Name, int Count);

public record SearchTaskHit(int Id, string Title, WorkTaskStatus Status);
public record SearchNoteHit(int Id, DateOnly NoteDate, string Excerpt);
public record SearchBlockerHit(int Id, string Title, BlockerStatus Status);
public record SearchResultDto(IReadOnlyList<SearchTaskHit> Tasks, IReadOnlyList<SearchNoteHit> Notes, IReadOnlyList<SearchBlockerHit> Blockers);

public interface ILookupService
{
    Task<IReadOnlyList<NameCount>> CategoriesAsync(CancellationToken ct);
    Task<IReadOnlyList<NameCount>> TagsAsync(CancellationToken ct);
    Task<SearchResultDto> SearchAsync(string q, CancellationToken ct);
}

public class LookupService(IAppDbContext db) : ILookupService
{
    private const int PerType = 5;

    public async Task<IReadOnlyList<NameCount>> CategoriesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new NameCount(c.Name, db.Tasks.Count(t => t.CategoryId == c.Id))).ToListAsync(ct);

    public async Task<IReadOnlyList<NameCount>> TagsAsync(CancellationToken ct) =>
        await db.Tags.AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new NameCount(t.Name, db.TaskTags.Count(x => x.TagId == t.Id))).ToListAsync(ct);

    public async Task<SearchResultDto> SearchAsync(string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q)) return new SearchResultDto([], [], []);
        var p = Like.Contains(q);

        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => EF.Functions.Like(t.Title, p, Like.Escape) || (t.Description != null && EF.Functions.Like(t.Description, p, Like.Escape)))
            .OrderByDescending(t => t.UpdatedAt).Take(PerType)
            .Select(t => new SearchTaskHit(t.Id, t.Title, t.Status)).ToListAsync(ct);

        var notes = await db.Notes.AsNoTracking()
            .Where(n => EF.Functions.Like(n.Content, p, Like.Escape))
            .OrderByDescending(n => n.NoteDate).Take(PerType)
            .Select(n => new { n.Id, n.NoteDate, n.Content }).ToListAsync(ct);

        var blockers = await db.Blockers.AsNoTracking()
            .Where(b => EF.Functions.Like(b.Title, p, Like.Escape) || (b.Description != null && EF.Functions.Like(b.Description, p, Like.Escape)))
            .OrderByDescending(b => b.IdentifiedOn).Take(PerType)
            .Select(b => new SearchBlockerHit(b.Id, b.Title, b.Status)).ToListAsync(ct);

        return new SearchResultDto(tasks,
            notes.Select(n => new SearchNoteHit(n.Id, n.NoteDate, n.Content.Length <= 120 ? n.Content : n.Content[..120] + "…")).ToList(),
            blockers);
    }
}
