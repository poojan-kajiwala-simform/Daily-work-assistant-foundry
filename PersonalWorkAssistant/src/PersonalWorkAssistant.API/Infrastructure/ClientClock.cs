using PersonalWorkAssistant.Application.Common;

namespace PersonalWorkAssistant.API.Infrastructure;

/// <summary>
/// Resolves the user's local calendar from the X-Time-Zone request header (IANA id sent by the Angular app).
/// Falls back to the server's time zone when the header is missing or unknown.
/// </summary>
public class ClientClock(IHttpContextAccessor accessor) : IClientClock
{
    private TimeZoneInfo? _zone;

    private TimeZoneInfo Zone => _zone ??= Resolve();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone));

    public DateOnly ToLocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone));

    public DateTime StartOfDayUtc(DateOnly localDate)
    {
        var local = DateTime.SpecifyKind(localDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        // Midnight can be skipped by DST in some zones; step forward until valid.
        while (Zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }

    private TimeZoneInfo Resolve()
    {
        var id = accessor.HttpContext?.Request.Headers["X-Time-Zone"].ToString();
        if (!string.IsNullOrWhiteSpace(id))
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Local;
    }
}
