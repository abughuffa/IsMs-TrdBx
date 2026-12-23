using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;

public enum SimCardExpiryIssue
{
    Expired,
    ExpiringSoon,
    NoExpiryDate,
    NoSimCard,
    NotOwned
}

/// <summary>Catalogue of the SIM Cards Expiry checks.</summary>
public static class SimCardExpiryIssues
{
    public static IReadOnlyList<ReportIssueInfo<SimCardExpiryIssue>> All { get; } =
    [
        new(SimCardExpiryIssue.Expired, "EXPIRED", IssueSeverity.Fix,
            "The SIM card's expiry date has passed while the unit is installed and active",
            "Recharge the SIM card."),
        new(SimCardExpiryIssue.ExpiringSoon, "EXPIRING", IssueSeverity.Review,
            "The SIM card expires within the next 30 days",
            "Plan the recharge."),
        new(SimCardExpiryIssue.NoExpiryDate, "NO-EXPIRY", IssueSeverity.Review,
            "The SIM card has no expiry date",
            "Enter the SIM card's expiry date."),
        new(SimCardExpiryIssue.NoSimCard, "NO-SIM", IssueSeverity.Review,
            "The installed unit has no SIM card",
            "Install or link the unit's SIM card."),
        new(SimCardExpiryIssue.NotOwned, "NOT-OWNED", IssueSeverity.Note,
            "The SIM card is not owned by the company",
            "Recharging is up to its owner; it cannot be recharged here."),
    ];

    private static readonly Dictionary<SimCardExpiryIssue, ReportIssueInfo<SimCardExpiryIssue>> ByIssue = All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<SimCardExpiryIssue> Get(SimCardExpiryIssue issue) => ByIssue[issue];
}
