namespace CleanArchitecture.Blazor.Application.Common.Constants;

/// <summary>The date format of the whole application, in every language: yyyy-MM-dd.</summary>
public static class DateFormats
{
    public const string Date = "yyyy-MM-dd";
    public const string DateTimeMinutes = "yyyy-MM-dd HH:mm";
    /// <summary>The same format as an Excel number format.</summary>
    public const string ExcelDate = "yyyy-mm-dd";
    public const string ExcelDateTime = "yyyy-mm-dd hh:mm:ss";

    private const string LeftToRightMark = "\u200E";

    private static readonly string[] ImportFormats =
        [Date, "yyyy-M-d", DateTimeMinutes, "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"];

    /// <summary>A supported language with its short date replaced, so dates without an explicit format follow it too.</summary>
    public static CultureInfo Culture(string code)
    {
        var culture = new CultureInfo(code, useUserOverride: false);
        culture.DateTimeFormat.ShortDatePattern = Date;
        return CultureInfo.ReadOnly(culture);
    }

    public static IList<CultureInfo> SupportedCultures() =>
        LocalizationConstants.SupportedLanguages.Select(l => Culture(l.Code)).ToList();

    /// <summary>
    /// Marks a formatted date that stands next to Arabic text. Without the mark the parts of the date are shown in
    /// reverse order (27-12-2026). The mark is invisible and does nothing in other languages.
    /// </summary>
    public static string InText(string date) => LeftToRightMark + date;

    /// <summary>
    /// Reads a date from an imported Excel cell: a date cell, or text as yyyy-MM-dd. Other text is read in the
    /// language's own order (day first in Arabic), which <see cref="Culture"/> would otherwise change to month first.
    /// </summary>
    public static bool TryParseCell(object? cell, out DateTime date)
    {
        if (cell is DateTime value)
        {
            date = value;
            return true;
        }

        var text = cell?.ToString()?.Trim();
        return DateTime.TryParseExact(text, ImportFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            || DateTime.TryParse(text, CultureInfo.GetCultureInfo(CultureInfo.CurrentCulture.Name), out date);
    }

    /// <inheritdoc cref="TryParseCell"/>
    public static DateTime ParseCell(object? cell) => TryParseCell(cell, out var date)
        ? date
        : throw new FormatException(AppText.Get("'{0}' is not a valid date. Use yyyy-MM-dd.", cell?.ToString() ?? string.Empty));
}
