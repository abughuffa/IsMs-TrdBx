using CleanArchitecture.Blazor.Application.Features.Invoices.Helper;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

/// <summary>One report row: a deserved service log, its invoice, and the result of the checks.</summary>
public sealed class DeservedServiceLogRowDto : ICustomerRow
{
    public required string Parent { get; init; }
    public required int ParentId { get; init; }
    public required string Customer { get; init; }
    public required int CustomerId { get; init; }
    string ICustomerRow.CustomerName => Customer;

    public required int ServiceLogId { get; init; }
    public required string ServiceNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required DateOnly SerDate { get; init; }
    public required string Description { get; init; }
    public required decimal Amount { get; init; }
    public required bool IsBilled { get; init; }

    public int? InvoiceId { get; init; }
    public string? InvoiceNo { get; init; }
    public DateOnly? InvoiceDate { get; init; }
    public InvoiceType? InvoiceType { get; init; }
    public string? InvoiceCustomer { get; init; }
    /// <summary>The log's item group subtotal on its invoice (service charge plus subscription items); 0 when not invoiced.</summary>
    public required decimal InvoicedAmount { get; init; }
    public required InvoiceState InvoiceState { get; init; }

    /// <summary>Not on an invoice yet, and its task belongs to an invoice type.</summary>
    public bool CanInvoice => InvoiceState == InvoiceState.NotInvoiced && InvoiceLogic.TypeOf(ServiceTask) is not null;

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<DeservedServiceLogIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    public string InvoiceStateText => InvoiceState.GetLocalizedName();
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => DeservedServiceLogIssues.Get(i).Code));
}
