namespace CleanArchitecture.Blazor.Application.Common.Shared;

/// <summary>Checks the numbers that identify the rows of an imported file, such as a unit's serial number.</summary>
public static class ImportKeys
{
    private const int MaxErrorsShown = 10;

    /// <summary>A status cell: its number, or its name as the export writes it.</summary>
    public static T ParseEnum<T>(object? cell) where T : struct, Enum
    {
        var text = cell?.ToString()?.Trim();
        return Enum.TryParse<T>(text, ignoreCase: true, out var value) && Enum.IsDefined(value)
            ? value
            : throw new FormatException(AppText.Get("'{0}' is not a valid status.", text ?? ""));
    }

    /// <summary>The errors that refuse the whole file: rows without a number, and numbers used by several rows. Empty when it can be imported.</summary>
    public static IReadOnlyList<string> FindErrors(IReadOnlyCollection<string?> keys)
    {
        var errors = new List<string>();
        var blank = keys.Count(string.IsNullOrWhiteSpace);
        if (blank > 0) errors.Add(AppText.Get("Rows without a number: {0}.", blank));

        var repeated = keys.Where(k => !string.IsNullOrWhiteSpace(k)).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key!).ToList();
        errors.AddRange(repeated.Take(MaxErrorsShown).Select(k => AppText.Get("The number {0} is repeated in the file.", k)));
        if (repeated.Count > MaxErrorsShown)
            errors.Add(AppText.Get("{0} more numbers are repeated.", repeated.Count - MaxErrorsShown));

        if (errors.Count > 0) errors.Insert(0, AppText.Get("Nothing was imported. Correct these values in the file:"));
        return errors;
    }
}
