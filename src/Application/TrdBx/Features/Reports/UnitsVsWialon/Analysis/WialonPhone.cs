namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;

/// <summary>
/// Phone numbers: Wialon stores "+218" followed by the 9-digit number; locally the SIM card holds the 9 digits only.
/// </summary>
public static class WialonPhone
{
    public const string CountryPrefix = "+218";

    private const int NationalLength = 9;

    /// <summary>
    /// The phone Wialon should show for a local SIM card number, or null when there is no SIM card.
    /// A number longer than 9 digits (0921234567, 218921234567, +218...) is cut to its 9 digits first.
    /// </summary>
    public static string? Expected(string? simCardNo)
    {
        var number = Normalize(simCardNo);
        if (number is null) return null;

        if (number.Length > NationalLength)
        {
            var national = number.TrimStart('+', '0');
            if (national.StartsWith("218", StringComparison.Ordinal) && national.Length > NationalLength)
                national = national[3..].TrimStart('0');
            if (national.Length == NationalLength) number = national;
        }

        return CountryPrefix + number;
    }

    /// <summary>A Wialon phone without spaces; null when empty.</summary>
    public static string? Normalize(string? phone)
    {
        var value = phone?.Replace(" ", string.Empty).Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
