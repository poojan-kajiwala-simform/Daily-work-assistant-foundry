using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.Blockers;

public record BlockerDto(int Id, string Title, string? Description, int? TaskId, string? TaskTitle,
    DateOnly IdentifiedOn, BlockerStatus Status, string? Impact, string? ResolutionNotes,
    DateTime? ResolvedAt, DateTime CreatedAt, DateTime UpdatedAt);

public record SaveBlockerRequest(string Title, string? Description, int? TaskId, DateOnly? IdentifiedOn,
    BlockerStatus Status, string? Impact, string? ResolutionNotes);

public record ResolveBlockerRequest(string? ResolutionNotes);

public class BlockerQuery
{
    public BlockerStatus? Status { get; init; }
    /// <summary>When true, returns Open and In Progress blockers only.</summary>
    public bool OpenOnly { get; init; }
    public int? TaskId { get; init; }
    public string? Q { get; init; }
}

public class SaveBlockerRequestValidator : AbstractValidator<SaveBlockerRequest>
{
    public SaveBlockerRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(4000);
        RuleFor(x => x.Impact).MaximumLength(2000);
        RuleFor(x => x.ResolutionNotes).MaximumLength(4000);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public class ResolveBlockerRequestValidator : AbstractValidator<ResolveBlockerRequest>
{
    public ResolveBlockerRequestValidator() => RuleFor(x => x.ResolutionNotes).MaximumLength(4000);
}

public interface IBlockerService
{
    Task<IReadOnlyList<BlockerDto>> ListAsync(BlockerQuery query, CancellationToken ct);
    Task<BlockerDto> GetAsync(int id, CancellationToken ct);
    Task<BlockerDto> CreateAsync(SaveBlockerRequest request, CancellationToken ct);
    Task<BlockerDto> UpdateAsync(int id, SaveBlockerRequest request, CancellationToken ct);
    Task<BlockerDto> ResolveAsync(int id, ResolveBlockerRequest request, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}

public class BlockerService(IAppDbContext db, IClientClock clock) : IBlockerService
{
    public async Task<IReadOnlyList<BlockerDto>> ListAsync(BlockerQuery q, CancellationToken ct)
    {
        var query = db.Blockers.AsNoTracking().Include(b => b.Task).AsQueryable();
        if (q.Status is { } s) query = query.Where(b => b.Status == s);
        if (q.OpenOnly) query = query.Where(b => b.Status != BlockerStatus.Resolved);
        if (q.TaskId is { } t) query = query.Where(b => b.TaskId == t);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var p = Like.Contains(q.Q);
            query = query.Where(b => EF.Functions.Like(b.Title, p, Like.Escape)
                                     || (b.Description != null && EF.Functions.Like(b.Description, p, Like.Escape)));
        }
        var items = await query.OrderBy(b => b.Status == BlockerStatus.Resolved)
            .ThenByDescending(b => b.IdentifiedOn).ThenByDescending(b => b.Id).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<BlockerDto> GetAsync(int id, CancellationToken ct) =>
        ToDto(await db.Blockers.AsNoTracking().Include(b => b.Task).FirstOrDefaultAsync(b => b.Id == id, ct)
              ?? throw new NotFoundException("Blocker", id));

    public async Task<BlockerDto> CreateAsync(SaveBlockerRequest r, CancellationToken ct)
    {
        await EnsureTaskAsync(r.TaskId, ct);
        var b = new WorkBlocker { IdentifiedOn = r.IdentifiedOn ?? clock.Today };
        Apply(b, r);
        db.Blockers.Add(b);
        await db.SaveChangesAsync(ct);
        return await GetAsync(b.Id, ct);
    }

    public async Task<BlockerDto> UpdateAsync(int id, SaveBlockerRequest r, CancellationToken ct)
    {
        var b = await db.Blockers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Blocker", id);
        await EnsureTaskAsync(r.TaskId, ct);
        if (r.IdentifiedOn is { } d) b.IdentifiedOn = d;
        Apply(b, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<BlockerDto> ResolveAsync(int id, ResolveBlockerRequest r, CancellationToken ct)
    {
        var b = await db.Blockers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Blocker", id);
        b.Status = BlockerStatus.Resolved;
        b.ResolvedAt ??= DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(r.ResolutionNotes)) b.ResolutionNotes = r.ResolutionNotes.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var b = await db.Blockers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Blocker", id);
        db.Blockers.Remove(b); // soft delete
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureTaskAsync(int? taskId, CancellationToken ct)
    {
        if (taskId is not null && !await db.Tasks.AnyAsync(t => t.Id == taskId, ct))
            throw new BusinessRuleException("The linked task does not exist.");
    }

    private static void Apply(WorkBlocker b, SaveBlockerRequest r)
    {
        b.Title = r.Title.Trim();
        b.Description = Clean(r.Description);
        b.TaskId = r.TaskId;
        b.Impact = Clean(r.Impact);
        b.ResolutionNotes = Clean(r.ResolutionNotes);
        if (r.Status == BlockerStatus.Resolved) b.ResolvedAt ??= DateTime.UtcNow;
        else b.ResolvedAt = null; // reopened
        b.Status = r.Status;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static BlockerDto ToDto(WorkBlocker b) => new(b.Id, b.Title, b.Description, b.TaskId, b.Task?.Title,
        b.IdentifiedOn, b.Status, b.Impact, b.ResolutionNotes, b.ResolvedAt, b.CreatedAt, b.UpdatedAt);
}
