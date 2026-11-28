using FluentValidation;

namespace PersonalWorkAssistant.Application.AI.Summaries;

public record SummarySourceDto(string Type, int Id, string Title, DateOnly? Date);

/// <summary>An unsaved, editable draft. Generating never writes to the database.</summary>
public record SummaryDraftDto(string Markdown, IReadOnlyList<SummarySourceDto> Sources, string Model,
    DateTime GeneratedAt, DateOnly From, DateOnly To);

/// <summary>A saved summary. <c>Date</c> is the day (daily) or the Monday of the week (weekly).</summary>
public record SavedSummaryDto(DateOnly Date, string Content, string? Model, DateTime UpdatedAt);

public record SaveSummaryRequest(string Content, string? Model);

public class SaveSummaryRequestValidator : AbstractValidator<SaveSummaryRequest>
{
    public SaveSummaryRequestValidator()
    {
        RuleFor(x => x.Content).NotEmpty().MaximumLength(60000);
        RuleFor(x => x.Model).MaximumLength(120);
    }
}

public record ExportPdfRequest(string Title, string Markdown);

public class ExportPdfRequestValidator : AbstractValidator<ExportPdfRequest>
{
    public ExportPdfRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Markdown).NotEmpty().MaximumLength(100000);
    }
}

public interface ISummaryGenerationService
{
    Task<SummaryDraftDto> GenerateDailyAsync(DateOnly date, CancellationToken ct);
    Task<SummaryDraftDto> GenerateWeeklyAsync(DateOnly anyDayInWeek, CancellationToken ct);
}

public interface ISummaryStore
{
    Task<SavedSummaryDto?> GetDailyAsync(DateOnly date, CancellationToken ct);
    Task<SavedSummaryDto> SaveDailyAsync(DateOnly date, SaveSummaryRequest request, CancellationToken ct);
    Task<SavedSummaryDto?> GetWeeklyAsync(DateOnly anyDayInWeek, CancellationToken ct);
    Task<SavedSummaryDto> SaveWeeklyAsync(DateOnly anyDayInWeek, SaveSummaryRequest request, CancellationToken ct);
}

public interface IPdfExporter
{
    byte[] RenderMarkdown(string title, string markdown);
}

public static class WeekMath
{
    /// <summary>Monday of the week containing the date (weeks run Monday to Sunday).</summary>
    public static DateOnly MondayOf(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
}
