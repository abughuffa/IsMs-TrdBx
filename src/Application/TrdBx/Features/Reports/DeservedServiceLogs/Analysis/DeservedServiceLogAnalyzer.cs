using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;

/// <summary>Runs the Deserved Service Logs checks on one log. Pure logic: no database access.</summary>
public static class DeservedServiceLogAnalyzer
{
    public static DeservedServiceLogRowDto Analyze(DeservedServiceLogSource s)
    {
        var issues = new List<DeservedServiceLogIssue>();
        var notes = new List<string>();
        var severity = IssueSeverity.Note;
        var invoice = s.Invoice;

        // A log on a Canceled invoice still counts as invoiced.
        if (invoice is null)
        {
            issues.Add(DeservedServiceLogIssue.NotInvoiced);
            severity = Max(severity, s.Amount > 0 ? IssueSeverity.Fix : IssueSeverity.Review);
            notes.Add(s.Amount > 0 ? $"Not invoiced; amount {Money(s.Amount)}." : "Not invoiced; amount 0.");
            if (s.IsBilled)
            {
                issues.Add(DeservedServiceLogIssue.BilledWithoutInvoice);
                severity = IssueSeverity.Fix;
            }
        }
        else
        {
            if (!s.IsBilled)
            {
                issues.Add(DeservedServiceLogIssue.InvoicedNotBilled);
                severity = IssueSeverity.Fix;
                notes.Add($"On invoice {invoice.InvoiceNo} but IsBilled is not set.");
            }
            if (invoice.Status == Domain.Enums.IStatus.Canceled)
                notes.Add($"Invoice {invoice.InvoiceNo} is canceled.");
            if (invoice.CustomerId != s.CustomerId)
                notes.Add($"Invoiced to {invoice.CustomerName}.");
            if (invoice.GroupAmount != s.Amount)
                notes.Add($"Service charged {Money(invoice.GroupAmount)} on the invoice, service log amount {Money(s.Amount)}.");
        }

        var recommendations = issues.Select(i => DeservedServiceLogIssues.Get(i).Recommendation).Distinct().ToList();

        return new DeservedServiceLogRowDto
        {
            Parent = s.ParentName,
            ParentId = s.ParentId,
            Customer = s.CustomerName,
            CustomerId = s.CustomerId,
            ServiceLogId = s.ServiceLogId,
            ServiceNo = s.ServiceNo,
            ServiceTask = s.ServiceTask,
            SerDate = s.SerDate,
            Description = s.Description,
            Amount = s.Amount,
            IsBilled = s.IsBilled,
            InvoiceId = invoice?.Id,
            InvoiceNo = invoice?.InvoiceNo,
            InvoiceDate = invoice?.InvoiceDate,
            InvoiceType = invoice?.Type,
            InvoiceCustomer = invoice?.CustomerName,
            InvoicedAmount = invoice?.GroupSubTotal ?? 0m,
            InvoiceState = InvoiceStates.From(invoice?.Status),
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            Notes = string.Join(" ", notes),
            Recommendation = string.Join(" ", recommendations)
        };
    }

    private static IssueSeverity Max(IssueSeverity a, IssueSeverity b) => a > b ? a : b;
    private static string Money(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);
}
