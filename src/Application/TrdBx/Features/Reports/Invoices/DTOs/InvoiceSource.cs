using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;

/// <summary>Everything the analyzer needs about one invoice.</summary>
public sealed class InvoiceSource
{
    public required int InvoiceId { get; init; }
    public required string InvoiceNo { get; init; }
    public required DateOnly InvoiceDate { get; init; }
    public required DateOnly DueDate { get; init; }
    public DateOnly? PaymentDate { get; init; }
    public required InvoiceType Type { get; init; }
    public required IStatus Status { get; init; }

    public required int CustomerId { get; init; }
    /// <summary>The invoice's display customer name, or the customer's name when that is empty.</summary>
    public required string CustomerName { get; init; }
    /// <summary>The customer's own name; <see cref="CustomerName"/> is the name printed on the invoice, often with the parent.</summary>
    public string? CustomerOwnName { get; init; }
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }

    public decimal Total { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal TaxAmount { get; init; }
    public decimal GrandTotal { get; init; }
    public decimal PaidAmount { get; init; }

    /// <summary>Number of invoice item groups, one per service log.</summary>
    public int ServiceLogs { get; init; }
    /// <summary>Sum of the item groups' SubTotal.</summary>
    public decimal GroupsSubTotal { get; init; }
    /// <summary>Service numbers of the invoice's logs that are not deserved.</summary>
    public IReadOnlyList<string> LogsNotDeserved { get; init; } = [];
    /// <summary>Service numbers of the invoice's logs whose IsBilled is not set.</summary>
    public IReadOnlyList<string> LogsNotBilled { get; init; } = [];
}
