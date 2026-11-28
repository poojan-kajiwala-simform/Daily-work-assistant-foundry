using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Dashboard;
using PersonalWorkAssistant.Application.Lookups;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController(IDashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public Task<DashboardDto> Get(CancellationToken ct) => dashboard.GetAsync(ct);
}

[ApiController]
[Route("api")]
public class LookupController(ILookupService lookups) : ControllerBase
{
    [HttpGet("categories")]
    public Task<IReadOnlyList<NameCount>> Categories(CancellationToken ct) => lookups.CategoriesAsync(ct);

    [HttpGet("tags")]
    public Task<IReadOnlyList<NameCount>> Tags(CancellationToken ct) => lookups.TagsAsync(ct);

    [HttpGet("search")]
    public Task<SearchResultDto> Search([FromQuery] string q, CancellationToken ct) => lookups.SearchAsync(q, ct);
}
