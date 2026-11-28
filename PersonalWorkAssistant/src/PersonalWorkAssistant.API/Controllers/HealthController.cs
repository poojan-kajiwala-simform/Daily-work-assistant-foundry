using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Health;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/health")]
public class HealthController(IHealthService health) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<HealthDto>(200)]
    [ProducesResponseType<HealthDto>(503)]
    public async Task<ActionResult<HealthDto>> Get(CancellationToken ct)
    {
        var result = await health.GetAsync(ct);
        return result.DatabaseAvailable ? Ok(result) : StatusCode(503, result);
    }
}
