using CleanArchitecture.Blazor.Application.TrdBx.Features.Dashboard.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Queries;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Dashboard.Queries;

/// <summary>Builds the home page summary from the local database. Not cached: the dashboard always shows live data.</summary>
public sealed class GetDashboardSummaryQuery : IRequest<Result<DashboardSummaryDto>>
{
    /// <summary>Overrides "today" (tests). Null means the server's local date.</summary>
    public DateOnly? Today { get; set; }
}

public sealed class GetDashboardSummaryQueryHandler : IRequestHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetDashboardSummaryQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<DashboardSummaryDto>> Handle(GetDashboardSummaryQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var summary = await DashboardSummaryLoader.LoadAsync(
            context, request.Today ?? DateOnly.FromDateTime(_dateTime.Now.ToLocalTime()), cancellationToken);
        return await Result<DashboardSummaryDto>.SuccessAsync(summary);
    }
}

public static class DashboardSummaryLoader
{
    public static async Task<DashboardSummaryDto> LoadAsync(IApplicationDbContext context, DateOnly today, CancellationToken ct)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var expiringBy = today.AddDays(SimCardExpiryAnalyzer.ExpiringWithinDays);
        var activeStatuses = SimCardsExpiryReportLoader.InstalledActiveStatuses.ToList();

        var accounts = await context.Customers.CountAsync(c => c.ParentId == null, ct);
        var subCustomers = await context.Customers.CountAsync(c => c.ParentId != null, ct);

        var unitsByStatus = await context.TrackingUnits
            .GroupBy(t => t.UStatus)
            .Select(g => new { Status = g.Key, Units = g.Count() })
            .ToListAsync(ct);

        // SIM cards on installed and active units, the same set the SIM Cards Expiry report checks.
        var sims = context.TrackingUnits
            .Where(t => activeStatuses.Contains(t.UStatus) && t.CustomerId != null && t.SimCard != null)
            .Select(t => t.SimCard!);
        var simCards = await sims.CountAsync(ct);
        var simCardsExpired = await sims.CountAsync(s => s.ExDate != null && s.ExDate < today, ct);
        var simCardsExpiringSoon = await sims.CountAsync(s => s.ExDate != null && s.ExDate >= today && s.ExDate <= expiringBy, ct);

        var openTickets = await context.Tickets
            .CountAsync(t => t.TicketStatus == TicketStatus.Opened || t.TicketStatus == TicketStatus.Accepted, ct);
        var pendingWialonTasks = await context.WialonTasks.CountAsync(w => !w.IsExecuted, ct);

        var unbilled = context.ServiceLogs.Where(s => s.IsDeserved && !s.IsBilled);
        var unbilledServiceLogs = await unbilled.CountAsync(ct);
        var unbilledAmount = await unbilled.SumAsync(s => s.Amount, ct);
        var serviceLogsThisMonth = await context.ServiceLogs.CountAsync(s => s.SerDate >= monthStart && s.SerDate <= today, ct);

        // Open: not paid and not canceled, same rule as the Invoices report.
        var open = context.Invoices.Where(i => i.IStatus != IStatus.Paid && i.IStatus != IStatus.Canceled);
        var openInvoices = await open.CountAsync(ct);
        var outstanding = await open.SumAsync(i => i.GrandTotal - i.PaidAmount, ct);
        var overdue = open.Where(i => i.DueDate < today);
        var overdueInvoices = await overdue.CountAsync(ct);
        var overdueAmount = await overdue.SumAsync(i => i.GrandTotal - i.PaidAmount, ct);

        var thisMonth = context.Invoices
            .Where(i => i.IStatus != IStatus.Canceled && i.InvoiceDate >= monthStart && i.InvoiceDate <= today);
        var invoicesThisMonth = await thisMonth.CountAsync(ct);
        var invoicedThisMonth = await thisMonth.SumAsync(i => i.GrandTotal, ct);

        return new DashboardSummaryDto
        {
            Today = today,
            Accounts = accounts,
            SubCustomers = subCustomers,
            TrackingUnits = unitsByStatus.Sum(u => u.Units),
            ActiveUnits = unitsByStatus.Where(u => activeStatuses.Contains(u.Status)).Sum(u => u.Units),
            UnitsByStatus = unitsByStatus
                .OrderBy(u => u.Status)
                .Select(u => new UnitStatusCount(u.Status, u.Units))
                .ToList(),
            SimCards = simCards,
            ExpiringWithinDays = SimCardExpiryAnalyzer.ExpiringWithinDays,
            SimCardsExpired = simCardsExpired,
            SimCardsExpiringSoon = simCardsExpiringSoon,
            OpenTickets = openTickets,
            PendingWialonTasks = pendingWialonTasks,
            UnbilledServiceLogs = unbilledServiceLogs,
            UnbilledAmount = unbilledAmount,
            ServiceLogsThisMonth = serviceLogsThisMonth,
            OpenInvoices = openInvoices,
            Outstanding = outstanding,
            OverdueInvoices = overdueInvoices,
            OverdueAmount = overdueAmount,
            InvoicesThisMonth = invoicesThisMonth,
            InvoicedThisMonth = invoicedThisMonth
        };
    }
}
