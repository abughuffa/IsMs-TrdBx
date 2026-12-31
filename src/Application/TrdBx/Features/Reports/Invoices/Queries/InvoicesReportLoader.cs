using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Queries;

/// <summary>Report filters shared by the view and export queries. The period filters on the invoice date.</summary>
public abstract class InvoicesReportFilter : DateRangeReportFilter
{
    public InvoiceType? InvoiceType { get; set; }
    public IStatus? InvoiceStatus { get; set; }
    public InvoiceIssue? Issue { get; set; }
}

/// <summary>Loads invoices with their service log totals and flags, and runs the analyzer on each.</summary>
public static class InvoicesReportLoader
{
    public static async Task<InvoicesReportDto> LoadAsync(
        IApplicationDbContext context, InvoicesReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var groups = await CustomerGroups.LoadAsync(context, ct);
        var range = filter.RangeFor(today);

        var query = context.Invoices.AsNoTracking();
        if (range is { } r) query = query.Where(i => i.InvoiceDate >= r.From && i.InvoiceDate <= r.To);
        if (filter.InvoiceType is { } type) query = query.Where(i => i.InvoiceType == type);
        if (filter.InvoiceStatus is { } status) query = query.Where(i => i.IStatus == status);

        var invoices = await query
            .Select(i => new
            {
                i.Id, i.InvoiceNo, i.InvoiceDate, i.DueDate, i.PaymentDate, i.InvoiceType, i.IStatus, i.CustomerId,
                i.DisplayCusName, i.Total, i.DiscountAmount, i.TaxAmount, i.GrandTotal, i.PaidAmount
            })
            .ToListAsync(ct);

        var invoiceIds = invoices.Select(i => i.Id).ToList();
        var logsByInvoice = (await context.InvoiceItemGroups.AsNoTracking()
                .Where(g => invoiceIds.Contains(g.InvoiceId))
                .Select(g => new { g.InvoiceId, g.SubTotal, g.ServiceLog!.ServiceNo, g.ServiceLog.IsDeserved, g.ServiceLog.IsBilled })
                .ToListAsync(ct))
            .ToLookup(g => g.InvoiceId);

        var rows = invoices
            .Where(i => CustomerFilter.Matches(filter.CustomerId, i.CustomerId, groups.GroupOf(i.CustomerId)))
            .Select(i =>
            {
                var parentId = groups.GroupOf(i.CustomerId);
                var logs = logsByInvoice[i.Id].ToList();
                return InvoiceAnalyzer.Analyze(new InvoiceSource
                {
                    InvoiceId = i.Id,
                    InvoiceNo = i.InvoiceNo,
                    InvoiceDate = i.InvoiceDate,
                    DueDate = i.DueDate,
                    PaymentDate = i.PaymentDate,
                    Type = i.InvoiceType,
                    Status = i.IStatus,
                    CustomerId = i.CustomerId,
                    CustomerName = string.IsNullOrWhiteSpace(i.DisplayCusName) ? groups.NameOf(i.CustomerId) : i.DisplayCusName,
                    CustomerOwnName = groups.NameOf(i.CustomerId),
                    ParentId = parentId,
                    ParentName = groups.NameOf(parentId),
                    Total = i.Total,
                    DiscountAmount = i.DiscountAmount,
                    TaxAmount = i.TaxAmount,
                    GrandTotal = i.GrandTotal,
                    PaidAmount = i.PaidAmount,
                    ServiceLogs = logs.Count,
                    GroupsSubTotal = logs.Sum(g => g.SubTotal),
                    LogsNotDeserved = logs.Where(g => !g.IsDeserved).Select(g => g.ServiceNo).ToList(),
                    LogsNotBilled = logs.Where(g => !g.IsBilled).Select(g => g.ServiceNo).ToList()
                }, today);
            });

        if (filter.Status is { } rowStatus) rows = rows.Where(x => x.Status == rowStatus);
        if (filter.Issue is { } issue) rows = rows.Where(x => x.Issues.Contains(issue));

        return new InvoicesReportDto
        {
            Today = today,
            Period = filter.Period,
            From = range?.From,
            To = range?.To,
            Rows = rows
                .OrderByDescending(x => x.InvoiceDate)
                .ThenByDescending(x => x.InvoiceNo, StringComparer.Ordinal)
                .ToList()
        };
    }
}
