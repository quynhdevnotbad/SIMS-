// SIMS.Web/Services/TimeFormatHelper.cs
// Formats UTC timestamps consistently into Vietnam time (GMT+7) for end-user pages.

namespace SIMS.Web.Services;

public static class TimeFormatHelper
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static DateTime ToVietnamTime(DateTime dt)
    {
        var utc = dt.Kind == DateTimeKind.Utc
            ? dt
            : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        return utc.Add(VietnamOffset);
    }

    public static string FormatDateTime(DateTime utc) =>
        ToVietnamTime(utc).ToString("dd/MM/yyyy HH:mm");

    public static string FormatDateTimeWithSeconds(DateTime utc) =>
        ToVietnamTime(utc).ToString("dd/MM/yyyy HH:mm:ss");

    public static string FormatTimeOnly(DateTime utc) =>
        ToVietnamTime(utc).ToString("HH:mm:ss");

    public static string FormatDate(DateTime utc) =>
        ToVietnamTime(utc).ToString("dd/MM/yyyy");
}
