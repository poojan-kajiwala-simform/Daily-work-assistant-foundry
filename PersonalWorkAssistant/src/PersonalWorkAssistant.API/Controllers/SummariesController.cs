using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.AI.Summaries;

namespace PersonalWorkAssistant.API.Controllers;

[ApiController]
[Route("api/summaries")]
public class SummariesController(ISummaryGenerationService generator, ISummaryStore store, IPdfExporter pdf) : ControllerBase
{
    // ---- daily ----
    [HttpGet("daily/{date}")]
    public async Task<ActionResult<SavedSummaryDto>> GetDaily(DateOnly date, CancellationToken ct) =>
        await store.GetDailyAsync(date, ct) is { } s ? s : NotFound();

    [HttpPost("daily/{date}/generate")]
    public Task<SummaryDraftDto> GenerateDaily(DateOnly date, CancellationToken ct) => generator.GenerateDailyAsync(date, ct);

    [HttpPut("daily/{date}")]
    public Task<SavedSummaryDto> SaveDaily(DateOnly date, SaveSummaryRequest request, CancellationToken ct) =>
        store.SaveDailyAsync(date, request, ct);

    // ---- weekly (any date inside the week; the week starts on Monday) ----
    [HttpGet("weekly/{date}")]
    public async Task<ActionResult<SavedSummaryDto>> GetWeekly(DateOnly date, CancellationToken ct) =>
        await store.GetWeeklyAsync(date, ct) is { } s ? s : NotFound();

    [HttpPost("weekly/{date}/generate")]
    public Task<SummaryDraftDto> GenerateWeekly(DateOnly date, CancellationToken ct) => generator.GenerateWeeklyAsync(date, ct);

    [HttpPut("weekly/{date}")]
    public Task<SavedSummaryDto> SaveWeekly(DateOnly date, SaveSummaryRequest request, CancellationToken ct) =>
        store.SaveWeeklyAsync(date, request, ct);

    // ---- export ----
    /// <summary>Renders the supplied Markdown (including unsaved edits) as a PDF.</summary>
    [HttpPost("export/pdf")]
    public IActionResult ExportPdf(ExportPdfRequest request)
    {
        var bytes = pdf.RenderMarkdown(request.Title, request.Markdown);
        var safe = string.Concat(request.Title.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ')).Trim().Replace(' ', '-');
        return File(bytes, "application/pdf", (safe.Length == 0 ? "report" : safe) + ".pdf");
    }
}
