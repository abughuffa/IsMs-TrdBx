using System.Globalization;
using System.Resources;

namespace CleanArchitecture.Blazor.Application.Common.Constants;

/// <summary>
/// Translates user-facing text that is produced outside a component: command results, validation messages,
/// enum names and report text. The key is the English text itself, so text without a translation stays in English.
/// Translations live in Resources/Constants/AppText.{culture}.resx.
/// </summary>
public static class AppText
{
    private static readonly ResourceManager Resources =
        new("CleanArchitecture.Blazor.Application.Resources.Constants.AppText", typeof(AppText).Assembly)
        {
            // A resx file cannot hold two keys that differ only by case ("Grand total", "Grand Total").
            IgnoreCase = true
        };

    /// <summary>The text in the current UI culture.</summary>
    public static string Get(string text) => In(text, CultureInfo.CurrentUICulture);

    /// <summary>Translates the format, then fills in its arguments.</summary>
    public static string Get(string format, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(format), Array.ConvertAll(args, Argument));

    /// <summary>An enum argument is shown by its translated display name; other arguments are unchanged.</summary>
    private static object? Argument(object? value)
    {
        if (value is not Enum e) return value;
        var name = e.GetDisplayName();
        var translated = Get(name);
        return translated == name ? value : translated;
    }

    /// <summary>The text in a given culture; the English text when it has no translation.</summary>
    public static string In(string text, CultureInfo culture)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var translated = Resources.GetString(text, culture);
        return string.IsNullOrEmpty(translated) ? text : translated;
    }
}

/// <summary>
/// Text translated when it is read, not when it is created. Use it for text kept in results that users with
/// different languages share, such as cached reports. An argument may itself be a <see cref="LocalizedText"/>.
/// </summary>
public sealed record LocalizedText(string Format, params object?[] Args)
{
    public override string ToString() => Args.Length == 0 ? AppText.Get(Format) : AppText.Get(Format, Args);

    /// <summary>Joins the parts with a space, in the current UI culture.</summary>
    public static string Join(IEnumerable<LocalizedText> parts) => string.Join(" ", parts);
}
