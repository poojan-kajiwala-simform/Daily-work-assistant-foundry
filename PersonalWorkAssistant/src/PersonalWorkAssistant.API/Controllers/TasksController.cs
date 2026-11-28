using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Tasks;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/tasks")]
public class TasksController(ITaskService tasks) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<TaskDto>> List([FromQuery] TaskQuery query, CancellationToken ct) =>
        await tasks.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<TaskDto> Get(int id, CancellationToken ct) => tasks.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<TaskDto>> Create(SaveTaskRequest request, CancellationToken ct)
    {
        var created = await tasks.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<TaskDto> Update(int id, SaveTaskRequest request, CancellationToken ct) => tasks.UpdateAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await tasks.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    public Task<TaskDto> SetStatus(int id, SetStatusRequest request, CancellationToken ct) =>
        tasks.SetStatusAsync(id, request.Status, ct);

    [HttpPatch("{id:int}/priority")]
    public Task<TaskDto> SetPriority(int id, SetPriorityRequest request, CancellationToken ct) =>
        tasks.SetPriorityAsync(id, request.Priority, ct);

    [HttpGet("{id:int}/history")]
    public Task<IReadOnlyList<TaskHistoryDto>> History(int id, CancellationToken ct) => tasks.HistoryAsync(id, ct);
}
