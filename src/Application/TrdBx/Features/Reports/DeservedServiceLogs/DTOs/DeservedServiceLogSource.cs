using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

/// <summary>Everything the analyzer needs about one deserved service log and its invoice, if any.</summary>
public sealed class DeservedServiceLogSource
{
    public required int ServiceLogId { get; init; }
    public required string ServiceNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required DateOnly SerDate { get; init; }
    public required string Description { get; init; }
    public decimal Amount { get; init; }
    public bool IsBilled { get; init; }

    public required int CustomerId { get; init; }
    public required string CustomerName { get; init; }
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }

    /// <summary>The invoice holding this log (through an invoice item group); null when not invoiced.</summary>
    public InvoiceRef? Invoice { get; init; }
}

/// <summary>
/// The invoice a service log is on. <c>GroupAmount</c> is the service charge on the invoice; <c>GroupSubTotal</c> adds the
/// subscription items of the same service log.
/// </summary>
public sealed record InvoiceRef(
    int Id,
    string InvoiceNo,
    DateOnly InvoiceDate,
    InvoiceType Type,
    IStatus Status,
    int CustomerId,
    string CustomerName,
    decimal GroupAmount,
    decimal GroupSubTotal);
