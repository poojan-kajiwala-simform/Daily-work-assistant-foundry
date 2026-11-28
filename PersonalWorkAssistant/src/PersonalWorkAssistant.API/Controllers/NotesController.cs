using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Notes;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/notes")]
public class NotesController(INoteService notes) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<NoteDto>> List([FromQuery] NoteQuery query, CancellationToken ct) =>
        await notes.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<NoteDto> Get(int id, CancellationToken ct) => notes.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<NoteDto>> Create(SaveNoteRequest request, CancellationToken ct)
    {
        var created = await notes.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<NoteDto> Update(int id, SaveNoteRequest request, CancellationToken ct) => notes.UpdateAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await notes.DeleteAsync(id, ct);
        return NoContent();
    }
}
