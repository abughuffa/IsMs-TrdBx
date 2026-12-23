using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;

/// <summary>One report row: an invoice, its amounts, and the result of the checks.</summary>
public sealed class InvoiceRowDto
{
    

    public required int InvoiceId { get; init; }
    public required string InvoiceNo { get; init; }
    public required DateOnly InvoiceDate { get; init; }
    public required DateOnly DueDate { get; init; }
    public DateOnly? PaymentDate { get; init; }
    public required InvoiceType Type { get; init; }
    public required IStatus InvoiceStatus { get; init; }

    public required string Parent { get; init; }
    public required int ParentId { get; init; }
    public required string Customer { get; init; }
    public required int CustomerId { get; init; }

    public required int ServiceLogs { get; init; }
    public required decimal Total { get; init; }
    public required decimal DiscountAmount { get; init; }
    public required decimal TaxAmount { get; init; }
    public required decimal GrandTotal { get; init; }
    public required decimal PaidAmount { get; init; }
    /// <summary>Grand total minus paid amount; 0 for a canceled invoice.</summary>
    public required decimal Outstanding { get; init; }
    /// <summary>Days past the due date for an unpaid invoice; 0 otherwise.</summary>
    public required int DaysOverdue { get; init; }

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<InvoiceIssue> Issues { get; init; }
    public required string Notes { get; init; }
    public required string Recommendation { get; init; }

    public string InvoiceStatusText => InvoiceStates.Text(InvoiceStatus);
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => InvoiceIssues.Get(i).Code));
}
