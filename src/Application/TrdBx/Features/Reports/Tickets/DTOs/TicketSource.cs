using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;

/// <summary>The service log that records a ticket's work.</summary>
public sealed record TicketServiceLog(int Id, string ServiceNo, DateOnly Date, int CustomerId);

/// <summary>Everything the analyzer needs about one ticket.</summary>
public sealed class TicketSource
{
    public required int TicketId { get; init; }
    public required string TicketNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required TicketStatus TicketStatus { get; init; }
    public required string Description { get; init; }
    public string? Note { get; init; }
    public required DateOnly CreatedDate { get; init; }
    public DateOnly? AcceptedDate { get; init; }
    public DateOnly? ClosedDate { get; init; }

    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public UStatus UnitStatus { get; init; }

    /// <summary>Customer of the service log, else the unit's current customer. 0 and "(no customer)" when there is none.</summary>
    public required int CustomerId { get; init; }
    public required string CustomerName { get; init; }
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }

    /// <summary>Service log of the same task for the same unit around the ticket's dates.</summary>
    public TicketServiceLog? ServiceLog { get; init; }
    /// <summary>When <see cref="ServiceLog"/> is null: the closest log of the same task and unit outside those dates.</summary>
    public TicketServiceLog? OtherServiceLog { get; init; }
}
