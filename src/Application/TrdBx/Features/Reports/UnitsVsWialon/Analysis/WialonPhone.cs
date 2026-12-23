namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;

/// <summary>
/// Phone numbers: Wialon stores "+218" followed by the 9-digit number; locally the SIM card holds the 9 digits only.
/// </summary>
public static class WialonPhone
{
    public const string CountryPrefix = "+218";

    /// <summary>The phone Wialon should show for a local SIM card number, or null when there is no SIM card.</summary>
    public static string? Expected(string? simCardNo)
    {
        var digits = simCardNo?.Trim();
        return string.IsNullOrEmpty(digits) ? null : CountryPrefix + digits;
    }

    /// <summary>A Wialon phone without spaces; null when empty.</summary>
    public static string? Normalize(string? phone)
    {
        var value = phone?.Replace(" ", string.Empty).Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
