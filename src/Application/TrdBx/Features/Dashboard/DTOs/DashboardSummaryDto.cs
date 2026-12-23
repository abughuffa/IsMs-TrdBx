using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Dashboard.DTOs;

/// <summary>Counts and totals for the home page, read from the local database only (no Wialon calls).</summary>
public sealed class DashboardSummaryDto
{
    public required DateOnly Today { get; init; }

    // Customers
    /// <summary>Customers without a parent: the accounts.</summary>
    public int Accounts { get; init; }
    /// <summary>Customers under a parent account.</summary>
    public int SubCustomers { get; init; }

    // Tracking units
    public int TrackingUnits { get; init; }
    /// <summary>Units installed and active (Gprs, Hosting or full).</summary>
    public int ActiveUnits { get; init; }
    /// <summary>Units per status, in enum order, statuses without units left out.</summary>
    public IReadOnlyList<UnitStatusCount> UnitsByStatus { get; init; } = [];

    // SIM cards of installed and active units, as in the SIM Cards Expiry report
    public int SimCards { get; init; }
    public int ExpiringWithinDays { get; init; }
    public int SimCardsExpired { get; init; }
    public int SimCardsExpiringSoon { get; init; }

    // Work
    /// <summary>Tickets opened or accepted, not yet closed or rejected.</summary>
    public int OpenTickets { get; init; }
    public int PendingWialonTasks { get; init; }
    /// <summary>Deserved service logs not billed yet.</summary>
    public int UnbilledServiceLogs { get; init; }
    public decimal UnbilledAmount { get; init; }
    public int ServiceLogsThisMonth { get; init; }

    // Invoices (canceled invoices are left out)
    public int OpenInvoices { get; init; }
    public decimal Outstanding { get; init; }
    public int OverdueInvoices { get; init; }
    public decimal OverdueAmount { get; init; }
    public int InvoicesThisMonth { get; init; }
    public decimal InvoicedThisMonth { get; init; }
}

public sealed record UnitStatusCount(UStatus Status, int Units);
