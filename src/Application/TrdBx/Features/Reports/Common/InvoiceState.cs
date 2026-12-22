using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>Where a service log stands: not invoiced, or the status of its invoice. Also gives invoice statuses clean display names.</summary>
public enum InvoiceState
{
    [Display(Name = "Not invoiced")] NotInvoiced = 0,
    [Display(Name = "Draft")] Draft = 1,
    [Display(Name = "Sent to tax")] SentToTax = 2,
    [Display(Name = "Ready")] Ready = 3,
    [Display(Name = "Billed")] Billed = 4,
    [Display(Name = "Partially paid")] PartiallyPaid = 5,
    [Display(Name = "Paid")] Paid = 6,
    [Display(Name = "Canceled")] Canceled = 7
}

public static class InvoiceStates
{
    /// <summary>Values match <see cref="IStatus"/>; a log without an invoice is <see cref="InvoiceState.NotInvoiced"/>.</summary>
    public static InvoiceState From(IStatus? status) => status is { } s ? (InvoiceState)(int)s : InvoiceState.NotInvoiced;

    /// <summary>Display name of an invoice status, for example "Partially paid".</summary>
    public static string Text(IStatus status) => From(status).GetDisplayName();
}
