using System.Text.RegularExpressions;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Queries;

/// <summary>Report filters shared by the view and export queries. The period filters on the creation date.</summary>
public abstract class TicketsReportFilter : DateRangeReportFilter
{
    public ServiceTask? ServiceTask { get; set; }
    public TicketStatus? TicketStatus { get; set; }
    public TicketIssue? Issue { get; set; }
}

/// <summary>Loads tickets with their unit, finds the service log of each, and runs the analyzer.</summary>
public static partial class TicketsReportLoader
{
    /// <summary>A service log belongs to a ticket from this many days before it was created...</summary>
    private const int LogDaysBefore = 7;
    /// <summary>...to this many days after it was closed: logs are often entered later.</summary>
    private const int LogDaysAfter = 60;

    public static async Task<TicketsReportDto> LoadAsync(
        IApplicationDbContext context, TicketsReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var groups = await CustomerGroups.LoadAsync(context, ct);
        var range = filter.RangeFor(today);

        var query = context.Tickets.AsNoTracking();
        if (filter.ServiceTask is { } task) query = query.Where(t => t.ServiceTask == task);
        if (filter.TicketStatus is { } ticketStatus) query = query.Where(t => t.TicketStatus == ticketStatus);
        var tickets = await query
            .Select(t => new
            {
                t.Id, t.TicketNo, t.ServiceTask, t.TicketStatus, t.Description, t.Note, t.TcDate, t.TaDate, t.TeDate, t.CreatedAt,
                t.TrackingUnitId, t.TrackingUnit!.SNo, t.TrackingUnit.UStatus, t.TrackingUnit.CustomerId
            })
            .ToListAsync(ct);

        var logs = await LoadServiceLogsAsync(context,
            tickets.Select(t => t.ServiceTask).Distinct().ToList(),
            tickets.Select(t => t.TrackingUnitId).Distinct().ToList(), ct);

        var rows = tickets
            .Select(t =>
            {
                var isClosed = t.TicketStatus == Domain.Enums.TicketStatus.Closed;
                var created = CreatedDate(t.TcDate, t.TeDate, t.CreatedAt, isClosed);
                var closed = isClosed ? t.TeDate ?? t.TcDate : (DateOnly?)null;

                // Closest log of the same task for this unit, by link or by serial number.
                var candidates = logs.ByUnit[(t.ServiceTask, t.TrackingUnitId)]
                    .Concat(logs.BySerial[(t.ServiceTask, t.SNo.Trim())])
                    .DistinctBy(l => l.Id)
                    .OrderBy(l => Math.Abs(l.Date.DayNumber - (closed ?? created).DayNumber))
                    .ThenBy(l => l.Id)
                    .ToList();
                var log = closed is { } end
                    ? candidates.FirstOrDefault(l => l.Date >= created.AddDays(-LogDaysBefore) && l.Date <= end.AddDays(LogDaysAfter))
                    : null;

                var customerId = log?.CustomerId ?? t.CustomerId ?? 0;
                var parentId = customerId == 0 ? 0 : groups.GroupOf(customerId);
                return new TicketSource
                {
                    TicketId = t.Id,
                    TicketNo = t.TicketNo,
                    ServiceTask = t.ServiceTask,
                    TicketStatus = t.TicketStatus,
                    Description = t.Description,
                    Note = t.Note,
                    CreatedDate = created,
                    AcceptedDate = t.TaDate,
                    ClosedDate = closed,
                    UnitId = t.TrackingUnitId,
                    SNo = t.SNo,
                    UnitStatus = t.UStatus,
                    CustomerId = customerId,
                    CustomerName = customerId == 0 ? "(no customer)" : groups.NameOf(customerId),
                    ParentId = parentId,
                    ParentName = parentId == 0 ? "(no customer)" : groups.NameOf(parentId),
                    ServiceLog = log,
                    OtherServiceLog = log is null ? candidates.FirstOrDefault() : null
                };
            })
            .Where(s => range is not { } r || s.CreatedDate >= r.From && s.CreatedDate <= r.To)
            .Where(s => CustomerFilter.Matches(filter.CustomerId, s.CustomerId, s.ParentId))
            .Select(s => TicketAnalyzer.Analyze(s, today));

        if (filter.Status is { } rowStatus) rows = rows.Where(x => x.Status == rowStatus);
        if (filter.Issue is { } issue) rows = rows.Where(x => x.Issues.Contains(issue));

        return new TicketsReportDto
        {
            Today = today,
            Period = filter.Period,
            From = range?.From,
            To = range?.To,
            Rows = rows
                .OrderByDescending(x => x.CreatedDate)
                .ThenByDescending(x => x.TicketNo, StringComparer.Ordinal)
                .ToList()
        };
    }

    /// <summary>
    /// Tickets closed before 2026-12-30 have their closing date written over TcDate and no TeDate. The record's own date
    /// then tells when the ticket was created, unless it was entered later with an earlier date.
    /// </summary>
    private static DateOnly CreatedDate(DateOnly tcDate, DateOnly? teDate, DateTime? createdAt, bool isClosed)
    {
        if (!isClosed || teDate is not null || createdAt is not { } recorded) return tcDate;
        var recordedDate = DateOnly.FromDateTime(recorded);
        return recordedDate < tcDate ? recordedDate : tcDate;
    }

    private sealed record ServiceLogIndex(
        ILookup<(ServiceTask Task, int UnitId), TicketServiceLog> ByUnit,
        ILookup<(ServiceTask Task, string SNo), TicketServiceLog> BySerial);

    /// <summary>
    /// Service logs of the given tasks. A log has no unit of its own: it is linked to units through its Wialon tasks and
    /// subscriptions, and the others (checks, transfers, SIM cards) only name the serial number in the description.
    /// </summary>
    private static async Task<ServiceLogIndex> LoadServiceLogsAsync(
        IApplicationDbContext context, List<ServiceTask> tasks, List<int> unitIds, CancellationToken ct)
    {
        var logs = await context.ServiceLogs.AsNoTracking()
            .Where(l => tasks.Contains(l.ServiceTask))
            .Select(l => new { l.Id, l.ServiceNo, l.ServiceTask, l.SerDate, l.CustomerId, l.Description })
            .ToListAsync(ct);
        var links = await context.WialonTasks.AsNoTracking()
            .Where(w => unitIds.Contains(w.TrackingUnitId))
            .Select(w => new { w.ServiceLogId, w.TrackingUnitId })
            .Union(context.Subscriptions.AsNoTracking()
                .Where(s => unitIds.Contains(s.TrackingUnitId))
                .Select(s => new { s.ServiceLogId, s.TrackingUnitId }))
            .ToListAsync(ct);

        var byId = logs.ToDictionary(l => l.Id, l => (l.ServiceTask, Log: new TicketServiceLog(l.Id, l.ServiceNo, l.SerDate, l.CustomerId)));
        return new ServiceLogIndex(
            links.Where(x => byId.ContainsKey(x.ServiceLogId))
                .ToLookup(x => (byId[x.ServiceLogId].ServiceTask, x.TrackingUnitId), x => byId[x.ServiceLogId].Log),
            logs.SelectMany(l => InBrackets().Matches(l.Description).Select(m => (l.Id, SNo: m.Groups[1].Value.Trim())))
                .ToLookup(x => (byId[x.Id].ServiceTask, x.SNo), x => byId[x.Id].Log));
    }

    /// <summary>Descriptions name the unit in brackets: "... (862522030309306)".</summary>
    [GeneratedRegex(@"\(([^()]+)\)")]
    private static partial Regex InBrackets();
}
