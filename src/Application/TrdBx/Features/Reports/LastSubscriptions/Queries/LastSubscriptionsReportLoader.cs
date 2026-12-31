using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Queries;

/// <summary>Report filters shared by the view and export queries.</summary>
public abstract class LastSubscriptionsReportFilter
{
    public static readonly IReadOnlyList<UStatus> ActiveUnitStatuses =
        [UStatus.InstalledActiveGprs, UStatus.InstalledActiveHosting, UStatus.InstalledActive];

    public ReportPeriod Period { get; set; } = ReportPeriod.ThisMonth;
    public IReadOnlyCollection<UStatus> UnitStatuses { get; set; } = ActiveUnitStatuses;
    /// <summary>A parent matches itself and its children; a child matches only itself.</summary>
    public int? CustomerId { get; set; }
    public ReportStatus? Status { get; set; }
    public LastSubscriptionIssue? Issue { get; set; }
    /// <summary>Overrides "today" (tests and comparisons). Null means the server's local date.</summary>
    public DateOnly? Today { get; set; }
}

/// <summary>Loads the data for the Last Subscriptions report and runs the analyzer on each unit.</summary>
public static class LastSubscriptionsReportLoader
{
    public static DateOnly ResolveToday(LastSubscriptionsReportFilter filter, IDateTime dateTime) =>
        filter.Today ?? DateOnly.FromDateTime(dateTime.Now.ToLocalTime());

    public static async Task<LastSubscriptionsReportDto> LoadAsync(
        IApplicationDbContext context, LastSubscriptionsReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var statuses = (filter.UnitStatuses.Count > 0 ? filter.UnitStatuses : LastSubscriptionsReportFilter.ActiveUnitStatuses).ToList();

        var customers = await context.Customers.AsNoTracking()
            .Select(c => new { c.Id, c.ParentId, c.Name, c.IsAvailable })
            .ToDictionaryAsync(c => c.Id, ct);
        int GroupOf(int customerId) =>
            customers.TryGetValue(customerId, out var c) && c.ParentId is int parent ? parent : customerId;
        string NameOf(int customerId) => customers.TryGetValue(customerId, out var c) ? c.Name : $"#{customerId}";

        var units = await context.TrackingUnits.AsNoTracking()
            .Where(t => statuses.Contains(t.UStatus) && t.CustomerId != null)
            .Select(t => new { t.Id, t.SNo, t.UnitName, t.UStatus, CustomerId = t.CustomerId!.Value })
            .ToListAsync(ct);
        if (filter.CustomerId is not null)
            units = units.Where(u => CustomerFilter.Matches(filter.CustomerId, u.CustomerId, GroupOf(u.CustomerId))).ToList();

        var unitIds = units.Select(u => u.Id).ToList();
        var subscriptions = await context.Subscriptions.AsNoTracking()
            .Where(s => unitIds.Contains(s.TrackingUnitId))
            .Select(s => new
            {
                s.Id, s.TrackingUnitId, s.ServiceLogId, s.CaseCode, s.Description, s.SsDate, s.SeDate, s.DailyFees,
                Invoiced = context.InvoiceItems.Any(i => i.SubscriptionId == s.Id)
            })
            .ToListAsync(ct);
        var subscriptionsByUnit = subscriptions.ToLookup(s => s.TrackingUnitId);

        var lastByUnit = subscriptionsByUnit.ToDictionary(
            g => g.Key,
            g => g.OrderByDescending(s => s.SeDate).ThenByDescending(s => s.SsDate).ThenByDescending(s => s.Id).First());

        var lastLogIds = lastByUnit.Values.Select(s => s.ServiceLogId).Distinct().ToList();
        var logs = await context.ServiceLogs.AsNoTracking()
            .Where(l => lastLogIds.Contains(l.Id))
            .Select(l => new { l.Id, l.ServiceNo, l.ServiceTask, l.CustomerId, l.Description, l.SerDate, l.IsBilled })
            .ToDictionaryAsync(l => l.Id, ct);
        var subscriptionsPerLog = await context.Subscriptions.AsNoTracking()
            .Where(s => lastLogIds.Contains(s.ServiceLogId))
            .GroupBy(s => s.ServiceLogId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var rows = new List<LastSubscriptionRowDto>(units.Count);
        var withoutSubscription = new List<string>();
        foreach (var unit in units)
        {
            if (!lastByUnit.TryGetValue(unit.Id, out var last) || !logs.TryGetValue(last.ServiceLogId, out var log))
            {
                withoutSubscription.Add(unit.SNo);
                continue;
            }

            var parentId = GroupOf(unit.CustomerId);
            var source = new LastSubscriptionSource
            {
                UnitId = unit.Id,
                SNo = unit.SNo,
                UnitName = unit.UnitName,
                UnitStatus = unit.UStatus,
                CustomerId = unit.CustomerId,
                CustomerName = NameOf(unit.CustomerId),
                CustomerIsAvailable = !customers.TryGetValue(unit.CustomerId, out var customer) || customer.IsAvailable,
                ParentId = parentId,
                ParentName = NameOf(parentId),
                SubscriptionId = last.Id,
                SubscriptionDescription = last.Description,
                SsDate = last.SsDate,
                SeDate = last.SeDate,
                DailyFees = last.DailyFees,
                CaseCode = last.CaseCode,
                Invoiced = last.Invoiced,
                ServiceLogId = log.Id,
                ServiceNo = log.ServiceNo,
                ServiceTask = log.ServiceTask,
                ServiceLogDescription = log.Description,
                SerDate = log.SerDate,
                IsBilled = log.IsBilled,
                ServiceLogCustomerId = log.CustomerId,
                ServiceLogParentId = GroupOf(log.CustomerId),
                SubscriptionsOnServiceLog = subscriptionsPerLog.GetValueOrDefault(log.Id, 1),
                OtherSubscriptions = subscriptionsByUnit[unit.Id]
                    .Where(s => s.Id != last.Id)
                    .Select(s => new SubscriptionPeriod(s.Id, s.SsDate, s.SeDate))
                    .ToList()
            };
            rows.Add(LastSubscriptionAnalyzer.Analyze(source, today, filter.Period));
        }

        IEnumerable<LastSubscriptionRowDto> filtered = rows;
        if (filter.Status is { } status) filtered = filtered.Where(r => r.Status == status);
        if (filter.Issue is { } issue) filtered = filtered.Where(r => r.Issues.Contains(issue));

        return new LastSubscriptionsReportDto
        {
            Today = today,
            Period = filter.Period,
            PeriodEnd = ReportPeriods.EndOf(filter.Period, today),
            Rows = filtered
                .OrderBy(r => r.Parent, StringComparer.Ordinal)
                .ThenBy(r => r.Child, StringComparer.Ordinal)
                .ThenByDescending(r => r.Status)
                .ThenBy(r => r.SNo, StringComparer.Ordinal)
                .ToList(),
            UnitsWithoutSubscription = withoutSubscription
        };
    }
}
