using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// InvoiceMapperUtils
/// </summary>
public static class InvoiceMapperUtils
{
    /// <summary>
    /// GetXmlPeriod
    /// </summary>
    /// <param name="startDate"></param>
    /// <param name="endDate"></param>
    /// <returns></returns>
    public static XmlPeriod? GetXmlPeriod(DateTime? startDate, DateTime? endDate)
    {
        if (startDate is null && endDate is null)
        {
            return null;
        }
        return new()
        {
            StartDate = startDate.HasValue ? DateOnly.FromDateTime(startDate.Value) : null,
            EndDate = endDate.HasValue ? DateOnly.FromDateTime(endDate.Value) : null,
        };
    }

    /// <summary>
    /// GetDateTime
    /// </summary>
    /// <param name="dateOnly"></param>
    /// <param name="timeOnly"></param>
    /// <returns></returns>
    public static DateTime GetDateTime(DateOnly? dateOnly, TimeOnly? timeOnly = null)
    {
        if (dateOnly is null)
            return DateTime.MinValue;

        return timeOnly is null
            ? new DateTime(dateOnly.Value.Year, dateOnly.Value.Month, dateOnly.Value.Day)
            : new DateTime(dateOnly.Value.Year, dateOnly.Value.Month, dateOnly.Value.Day,
                           timeOnly.Value.Hour, timeOnly.Value.Minute, timeOnly.Value.Second);
    }

    /// <summary>
    /// RoundAmount
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static decimal RoundAmount(double value) =>
        Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// RoundAmount
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static decimal RoundAmount(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Set empty strings to null -> remove property from xml
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static string? GetNullableString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        return value;
    }
}
