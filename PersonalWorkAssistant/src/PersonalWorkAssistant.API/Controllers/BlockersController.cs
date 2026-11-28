using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Blockers;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/blockers")]
public class BlockersController(IBlockerService blockers) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<BlockerDto>> List([FromQuery] BlockerQuery query, CancellationToken ct) =>
        await blockers.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<BlockerDto> Get(int id, CancellationToken ct) => blockers.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<BlockerDto>> Create(SaveBlockerRequest request, CancellationToken ct)
    {
        var created = await blockers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<BlockerDto> Update(int id, SaveBlockerRequest request, CancellationToken ct) => blockers.UpdateAsync(id, request, ct);

    [HttpPatch("{id:int}/resolve")]
    public Task<BlockerDto> Resolve(int id, ResolveBlockerRequest request, CancellationToken ct) => blockers.ResolveAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await blockers.DeleteAsync(id, ct);
        return NoContent();
    }
}
