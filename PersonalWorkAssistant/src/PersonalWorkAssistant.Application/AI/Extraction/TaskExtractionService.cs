using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.Blockers;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Application.Notes;
using PersonalWorkAssistant.Application.Tasks;

namespace PersonalWorkAssistant.Application.AI.Extraction;

public interface ITaskExtractionService
{
    /// <summary>Asks the local model to propose tasks/blockers from a saved note. Persists nothing.</summary>
    Task<ExtractionDraftDto> ExtractAsync(int noteId, CancellationToken ct);

    /// <summary>Creates the items the user approved on the review screen and links the created tasks to the note.</summary>
    Task<ConfirmExtractionResult> ConfirmAsync(int noteId, ConfirmExtractionRequest request, CancellationToken ct);
}

public class TaskExtractionService(
    IAppDbContext db, ILocalAIService ai, ITaskService tasks, IBlockerService blockers, INoteService notes,
    IValidator<SaveTaskRequest> taskValidator, IValidator<SaveBlockerRequest> blockerValidator,
    IOptionsMonitor<AiOptions> options) : ITaskExtractionService
{
    public async Task<ExtractionDraftDto> ExtractAsync(int noteId, CancellationToken ct)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == noteId, ct) ?? throw new NotFoundException("Note", noteId);

        var existing = await db.Tasks.AsNoTracking()
            .Where(t => t.Status != Domain.WorkTaskStatus.Completed)
            .Select(t => new { t.Id, t.Title }).ToListAsync(ct);

        var raw = await StructuredCompletion.RunAsync<RawExtraction>(
            ai, "extract-tasks", Prompts.TaskExtractionSystem,
            Prompts.TaskExtractionUser(note.NoteDate, note.Content), ct, options.CurrentValue.MaxOutputTokens, ExtractionParser.Parse);

        var (items, found, warnings) = ExtractionNormalizer.Normalize(
            raw, note.Content, note.NoteDate, existing.Select(e => (e.Id, e.Title)).ToList());
        if (items.Count == 0 && found.Count == 0 && warnings.Count == 0)
            warnings.Add("No actionable items were found in this note.");

        return new ExtractionDraftDto(noteId, items, found, warnings, options.CurrentValue.ChatModel);
    }

    public async Task<ConfirmExtractionResult> ConfirmAsync(int noteId, ConfirmExtractionRequest request, CancellationToken ct)
    {
        var note = await notes.GetAsync(noteId, ct); // 404 if missing

        // Validate everything first so a bad item cannot leave a half-applied batch.
        foreach (var t in request.Tasks ?? []) await taskValidator.ValidateAndThrowAsync(t, ct);
        foreach (var b in request.Blockers ?? []) await blockerValidator.ValidateAndThrowAsync(b, ct);
        if ((request.Tasks?.Count ?? 0) > ExtractionNormalizer.MaxTasks || (request.Blockers?.Count ?? 0) > ExtractionNormalizer.MaxBlockers)
            throw new BusinessRuleException("Too many items in one confirmation.");

        var createdTasks = new List<TaskDto>();
        foreach (var t in request.Tasks ?? []) createdTasks.Add(await tasks.CreateAsync(t, ct));

        var createdBlockers = new List<BlockerDto>();
        foreach (var b in request.Blockers ?? []) createdBlockers.Add(await blockers.CreateAsync(b, ct));

        if (createdTasks.Count > 0)
        {
            var ids = note.Tasks.Select(t => t.Id).Concat(createdTasks.Select(t => t.Id)).Distinct().ToList();
            await notes.UpdateAsync(noteId, new SaveNoteRequest(note.Content, note.NoteDate, ids), ct);
        }
        return new ConfirmExtractionResult(createdTasks, createdBlockers);
    }
}
