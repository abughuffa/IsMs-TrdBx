using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Queries;

/// <summary>Report filters shared by the view and export queries.</summary>
public abstract class SimCardsExpiryReportFilter
{
    /// <summary>Parent customer group; matches the parent itself and its children.</summary>
    public int? ParentCustomerId { get; set; }
    public SimExpiryState? State { get; set; }
    public ReportStatus? Status { get; set; }
    public SimCardExpiryIssue? Issue { get; set; }
    /// <summary>Overrides "today" (tests). Null means the server's local date.</summary>
    public DateOnly? Today { get; set; }

    public DateOnly ResolveToday(IDateTime dateTime) => Today ?? DateOnly.FromDateTime(dateTime.Now.ToLocalTime());
}

/// <summary>Loads the installed and active tracking units with their SIM cards and runs the analyzer on each.</summary>
public static class SimCardsExpiryReportLoader
{
    public static readonly IReadOnlyList<UStatus> InstalledActiveStatuses =
        [UStatus.InstalledActiveGprs, UStatus.InstalledActiveHosting, UStatus.InstalledActive];

    public static async Task<SimCardsExpiryReportDto> LoadAsync(
        IApplicationDbContext context, SimCardsExpiryReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var groups = await CustomerGroups.LoadAsync(context, ct);
        var statuses = InstalledActiveStatuses.ToList();

        var units = await context.TrackingUnits.AsNoTracking()
            .Where(t => statuses.Contains(t.UStatus) && t.CustomerId != null)
            .Select(t => new
            {
                t.Id, t.SNo, t.UnitName, t.UStatus, CustomerId = t.CustomerId!.Value, t.SimCardId,
                SimCardNo = t.SimCard != null ? t.SimCard.SimCardNo : null,
                ExDate = t.SimCard != null ? t.SimCard.ExDate : null,
                IsOwned = t.SimCard == null || t.SimCard.IsOwned
            })
            .ToListAsync(ct);

        IEnumerable<SimCardExpiryRowDto> rows = units
            .Where(u => filter.ParentCustomerId is not int parent || groups.GroupOf(u.CustomerId) == parent)
            .Select(u =>
            {
                var parentId = groups.GroupOf(u.CustomerId);
                return SimCardExpiryAnalyzer.Analyze(new SimCardExpirySource
                {
                    UnitId = u.Id,
                    SNo = u.SNo,
                    UnitName = u.UnitName,
                    UnitStatus = u.UStatus,
                    CustomerId = u.CustomerId,
                    CustomerName = groups.NameOf(u.CustomerId),
                    ParentId = parentId,
                    ParentName = groups.NameOf(parentId),
                    SimCardId = u.SimCardId,
                    SimCardNo = u.SimCardNo,
                    ExDate = u.ExDate,
                    IsOwned = u.IsOwned
                }, today);
            });

        if (filter.State is { } state) rows = rows.Where(r => r.State == state);
        if (filter.Status is { } status) rows = rows.Where(r => r.Status == status);
        if (filter.Issue is { } issue) rows = rows.Where(r => r.Issues.Contains(issue));

        return new SimCardsExpiryReportDto
        {
            Today = today,
            ExpiringWithinDays = SimCardExpiryAnalyzer.ExpiringWithinDays,
            Rows = rows
                .OrderBy(r => r.ExDate ?? DateOnly.MaxValue)
                .ThenBy(r => r.Parent, StringComparer.Ordinal)
                .ThenBy(r => r.SNo, StringComparer.Ordinal)
                .ToList()
        };
    }
}
