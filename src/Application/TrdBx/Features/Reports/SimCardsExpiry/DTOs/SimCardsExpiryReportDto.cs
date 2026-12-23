using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;

/// <summary>SIM cards expiring on one date: one impulse on the timeline.</summary>
public sealed record SimExpiryDay(DateOnly Date, IReadOnlyList<SimCardExpiryRowDto> Rows)
{
    public int Count => Rows.Count;
}

/// <summary>The SIM Cards Expiry report: rows after filtering, as of <see cref="Today"/>.</summary>
public sealed class SimCardsExpiryReportDto
{
    public required DateOnly Today { get; init; }
    /// <summary>A SIM card expiring within this many days from today is "expiring soon".</summary>
    public required int ExpiringWithinDays { get; init; }
    public required IReadOnlyList<SimCardExpiryRowDto> Rows { get; init; }

    public int Units => Rows.Count;
    public int Expired => Rows.Count(r => r.State == DTOs.SimExpiryState.Expired);
    public int ExpiringSoon => Rows.Count(r => r.State == DTOs.SimExpiryState.ExpiringSoon);
    public int Valid => Rows.Count(r => r.State == DTOs.SimExpiryState.Valid);
    public int NoExpiryDate => Rows.Count(r => r.State == DTOs.SimExpiryState.NoExpiryDate);
    public int NoSimCard => Rows.Count(r => r.State == DTOs.SimExpiryState.NoSimCard);
    public int Rechargeable => Rows.Count(r => r.CanRecharge);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>The rows with an expiry date, grouped by date in date order: the impulses of the chart.</summary>
    public IReadOnlyList<SimExpiryDay> Days =>
        Rows.Where(r => r.ExDate is not null)
            .GroupBy(r => r.ExDate!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new SimExpiryDay(g.Key, g.ToList()))
            .ToList();

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<SimCardExpiryIssue> Issue, int Rows)> IssueCounts =>
        SimCardExpiryIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
