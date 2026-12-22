using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;

public enum LastSubscriptionIssue
{
    Expired,
    Overlap,
    DescriptionDate,
    CustomerOtherGroup,
    NotBilled,
    SameDay,
    CustomerUnavailable,
    NoUnitName
}

public sealed record IssueInfo(
    LastSubscriptionIssue Issue,
    string Code,
    IssueSeverity Severity,
    string Meaning,
    string Recommendation);

/// <summary>Catalogue of the checks: code, severity, meaning and recommended action.</summary>
public static class LastSubscriptionIssues
{
    public static IReadOnlyList<IssueInfo> All { get; } =
    [
        new(LastSubscriptionIssue.Expired, "EXPIRED", IssueSeverity.Fix,
            "Subscription expired before today while the unit is active",
            "Renew the subscription, or deactivate the unit."),
        new(LastSubscriptionIssue.Overlap, "OVERLAP", IssueSeverity.Fix,
            "Last subscription overlaps another subscription of the same unit",
            "Move the start date to the end of the previous period."),
        new(LastSubscriptionIssue.DescriptionDate, "DESC-DATE", IssueSeverity.Fix,
            "Dates in the subscription description differ from SsDate/SeDate",
            "Rewrite the description with the real start and end dates."),
        new(LastSubscriptionIssue.CustomerOtherGroup, "CUST-OTHER", IssueSeverity.Fix,
            "Service log belongs to a customer of another group",
            "Move the service log to the unit's customer."),
        new(LastSubscriptionIssue.NotBilled, "NOT-BILLED", IssueSeverity.Review,
            "Fee-bearing subscription not billed and not invoiced",
            "Include it in the next invoice."),
        new(LastSubscriptionIssue.SameDay, "SAME-DAY", IssueSeverity.Note,
            "Starts on the day the previous period ends (older uploads start the next day)",
            "Agree one start-date convention."),
        new(LastSubscriptionIssue.CustomerUnavailable, "CUST-UNAVAIL", IssueSeverity.Note,
            "Customer is marked not available",
            "Confirm the unit should stay active under this customer."),
        new(LastSubscriptionIssue.NoUnitName, "NO-NAME", IssueSeverity.Note,
            "Unit name is empty",
            "Fill in the unit name."),
    ];

    private static readonly Dictionary<LastSubscriptionIssue, IssueInfo> ByIssue = All.ToDictionary(i => i.Issue);

    public static IssueInfo Get(LastSubscriptionIssue issue) => ByIssue[issue];
}
