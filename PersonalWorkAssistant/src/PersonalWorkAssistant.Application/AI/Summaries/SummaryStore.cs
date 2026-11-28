using Microsoft.EntityFrameworkCore;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Domain;

namespace PersonalWorkAssistant.Application.AI.Summaries;

public class SummaryStore(IAppDbContext db) : ISummaryStore
{
    public async Task<SavedSummaryDto?> GetDailyAsync(DateOnly date, CancellationToken ct)
    {
        var s = await db.DailySummaries.AsNoTracking().FirstOrDefaultAsync(x => x.Date == date, ct);
        return s is null ? null : new SavedSummaryDto(s.Date, s.Content, s.GeneratedWithModel, s.UpdatedAt);
    }

    public async Task<SavedSummaryDto> SaveDailyAsync(DateOnly date, SaveSummaryRequest r, CancellationToken ct)
    {
        var s = await db.DailySummaries.FirstOrDefaultAsync(x => x.Date == date, ct);
        if (s is null) db.DailySummaries.Add(s = new DailySummary { Date = date });
        if (s.Content != r.Content) { s.Embedding = null; s.EmbeddingModel = null; } // re-index after edits
        s.Content = r.Content.Trim();
        s.GeneratedWithModel = r.Model ?? s.GeneratedWithModel;
        await db.SaveChangesAsync(ct);
        return new SavedSummaryDto(s.Date, s.Content, s.GeneratedWithModel, s.UpdatedAt);
    }

    public async Task<SavedSummaryDto?> GetWeeklyAsync(DateOnly anyDayInWeek, CancellationToken ct)
    {
        var monday = WeekMath.MondayOf(anyDayInWeek);
        var s = await db.WeeklySummaries.AsNoTracking().FirstOrDefaultAsync(x => x.WeekStart == monday, ct);
        return s is null ? null : new SavedSummaryDto(s.WeekStart, s.Content, s.GeneratedWithModel, s.UpdatedAt);
    }

    public async Task<SavedSummaryDto> SaveWeeklyAsync(DateOnly anyDayInWeek, SaveSummaryRequest r, CancellationToken ct)
    {
        var monday = WeekMath.MondayOf(anyDayInWeek);
        var s = await db.WeeklySummaries.FirstOrDefaultAsync(x => x.WeekStart == monday, ct);
        if (s is null) db.WeeklySummaries.Add(s = new WeeklySummary { WeekStart = monday });
        if (s.Content != r.Content) { s.Embedding = null; s.EmbeddingModel = null; }
        s.Content = r.Content.Trim();
        s.GeneratedWithModel = r.Model ?? s.GeneratedWithModel;
        await db.SaveChangesAsync(ct);
        return new SavedSummaryDto(s.WeekStart, s.Content, s.GeneratedWithModel, s.UpdatedAt);
    }
}
