using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;

/// <summary>The units whose last subscription ends on one date (a point on the report's impulse chart).</summary>
public sealed record LastSubscriptionDay(DateOnly Date, IReadOnlyList<LastSubscriptionRowDto> Rows)
{
    public int Count => Rows.Count;
}

/// <summary>The Last Subscriptions report: rows after filtering, with the period it was built for.</summary>
public sealed class LastSubscriptionsReportDto
{
    public required DateOnly Today { get; init; }
    public required ReportPeriod Period { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required IReadOnlyList<LastSubscriptionRowDto> Rows { get; init; }
    /// <summary>Serial numbers of in-scope units that have no subscription at all (they cannot have a row).</summary>
    public IReadOnlyList<string> UnitsWithoutSubscription { get; init; } = [];

    public int Units => Rows.Count;
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);
    public int Expired => Rows.Count(r => r.SubState == SubState.Expired);
    public int Due => Rows.Count(r => r.SubState == SubState.Due);
    public int ActiveBeyond => Rows.Count(r => r.SubState == SubState.ActiveBeyond);

    /// <summary>The rows grouped by subscription end date, earliest first.</summary>
    public IReadOnlyList<LastSubscriptionDay> Days =>
        Rows.GroupBy(r => r.SeDate)
            .OrderBy(g => g.Key)
            .Select(g => new LastSubscriptionDay(g.Key, g.ToList()))
            .ToList();

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(IssueInfo Issue, int Units)> IssueCounts =>
        LastSubscriptionIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
