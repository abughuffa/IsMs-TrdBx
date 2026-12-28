namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <summary>
/// The "yyyyMM-NNN" numbers of tickets, service logs, invoices and tracked assets.
/// </summary>
/// <remarks>
/// Reading the last number and inserting the next one is not atomic, so each column also has a
/// unique index, and ApplicationDbContext gives a new record another number when someone else
/// saved the same one first.
/// </remarks>
public static class SerialNumbers
{
    public static string PrefixOf(DateOnly date) => $"{date:yyyyMM}-";

    /// <summary>
    /// Splits a number into its month prefix and sequence. False for numbers of another shape,
    /// such as imported "202612-99-20581" or "2025-1001".
    /// </summary>
    public static bool TryParse(string? serial, out string prefix, out int sequence)
    {
        prefix = string.Empty;
        sequence = 0;

        if (serial is null || serial.Length < 8 || serial[6] != '-')
            return false;
        for (var i = 0; i < serial.Length; i++)
            if (i != 6 && !char.IsAsciiDigit(serial[i]))
                return false;
        if (!int.TryParse(serial.AsSpan(7), out sequence))
            return false;

        prefix = serial[..7];
        return true;
    }

    /// <summary>
    /// The number after the highest sequence used with this prefix. The sequences are compared as
    /// numbers: comparing the text or its length lets one odd number ("202612-0056",
    /// "202612-99-20581") stay "last" for the rest of the month.
    /// </summary>
    public static async Task<string> NextAsync(
        IQueryable<string> existing, string prefix, CancellationToken cancellationToken = default)
    {
        var used = await existing.Where(no => no.StartsWith(prefix)).ToListAsync(cancellationToken);
        var last = used.Max(no => TryParse(no, out _, out var sequence) ? sequence : (int?)null) ?? 0;
        return Format(prefix, last + 1);
    }

    /// <summary>The number following <paramref name="serial"/>, for commands that create several records at once.</summary>
    public static string After(string serial) =>
        TryParse(serial, out var prefix, out var sequence)
            ? Format(prefix, sequence + 1)
            : throw new ArgumentException($"'{serial}' is not a yyyyMM-NNN number.", nameof(serial));

    private static string Format(string prefix, int sequence) => $"{prefix}{sequence:D3}";
}
