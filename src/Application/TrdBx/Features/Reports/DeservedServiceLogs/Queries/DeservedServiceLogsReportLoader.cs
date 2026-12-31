using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Queries;

/// <summary>Report filters shared by the view and export queries. The period filters on the service date.</summary>
public abstract class DeservedServiceLogsReportFilter : DateRangeReportFilter
{
    public ServiceTask? ServiceTask { get; set; }
    public InvoiceState? InvoiceState { get; set; }
    public DeservedServiceLogIssue? Issue { get; set; }
}

/// <summary>Loads deserved service logs with their invoices and runs the analyzer on each.</summary>
public static class DeservedServiceLogsReportLoader
{
    public static async Task<DeservedServiceLogsReportDto> LoadAsync(
        IApplicationDbContext context, DeservedServiceLogsReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var groups = await CustomerGroups.LoadAsync(context, ct);
        var range = filter.RangeFor(today);

        var query = context.ServiceLogs.AsNoTracking().Where(l => l.IsDeserved);
        if (range is { } r) query = query.Where(l => l.SerDate >= r.From && l.SerDate <= r.To);
        if (filter.ServiceTask is { } task) query = query.Where(l => l.ServiceTask == task);

        var logs = await query
            .Select(l => new
            {
                l.Id, l.ServiceNo, l.ServiceTask, l.SerDate, l.Description, l.Amount, l.IsBilled, l.CustomerId,
                Invoice = context.InvoiceItemGroups
                    .Where(g => g.ServiceLogId == l.Id)
                    .OrderByDescending(g => g.InvoiceId)
                    .Select(g => new
                    {
                        g.InvoiceId, g.Amount, g.SubTotal, g.Invoice!.InvoiceNo, g.Invoice.InvoiceDate, g.Invoice.InvoiceType,
                        g.Invoice.IStatus, g.Invoice.CustomerId
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var rows = logs
            .Where(l => CustomerFilter.Matches(filter.CustomerId, l.CustomerId, groups.GroupOf(l.CustomerId)))
            .Select(l =>
            {
                var parentId = groups.GroupOf(l.CustomerId);
                return DeservedServiceLogAnalyzer.Analyze(new DeservedServiceLogSource
                {
                    ServiceLogId = l.Id,
                    ServiceNo = l.ServiceNo,
                    ServiceTask = l.ServiceTask,
                    SerDate = l.SerDate,
                    Description = l.Description,
                    Amount = l.Amount,
                    IsBilled = l.IsBilled,
                    CustomerId = l.CustomerId,
                    CustomerName = groups.NameOf(l.CustomerId),
                    ParentId = parentId,
                    ParentName = groups.NameOf(parentId),
                    Invoice = l.Invoice is { } i
                        ? new InvoiceRef(i.InvoiceId, i.InvoiceNo, i.InvoiceDate, i.InvoiceType, i.IStatus, i.CustomerId,
                            groups.NameOf(i.CustomerId), i.Amount, i.SubTotal)
                        : null
                });
            });

        if (filter.InvoiceState is { } state) rows = rows.Where(x => x.InvoiceState == state);
        if (filter.Status is { } status) rows = rows.Where(x => x.Status == status);
        if (filter.Issue is { } issue) rows = rows.Where(x => x.Issues.Contains(issue));

        return new DeservedServiceLogsReportDto
        {
            Today = today,
            Period = filter.Period,
            From = range?.From,
            To = range?.To,
            Rows = rows
                .OrderBy(x => x.Parent, StringComparer.Ordinal)
                .ThenBy(x => x.Customer, StringComparer.Ordinal)
                .ThenByDescending(x => x.SerDate)
                .ThenByDescending(x => x.ServiceLogId)
                .ToList()
        };
    }
}
