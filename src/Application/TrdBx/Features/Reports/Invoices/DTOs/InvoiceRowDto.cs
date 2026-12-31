using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;

/// <summary>One report row: an invoice, its amounts, and the result of the checks.</summary>
public sealed class InvoiceRowDto : ICustomerRow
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
    /// <summary>The customer's own name; <see cref="Customer"/> is the name printed on the invoice.</summary>
    public required string CustomerName { get; init; }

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
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    public string InvoiceStatusText => InvoiceStates.From(InvoiceStatus).GetLocalizedName();
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => InvoiceIssues.Get(i).Code));
}
