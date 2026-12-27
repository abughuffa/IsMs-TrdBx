using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;

/// <summary>Runs the Deserved Service Logs checks on one log. Pure logic: no database access.</summary>
public static class DeservedServiceLogAnalyzer
{
    public static DeservedServiceLogRowDto Analyze(DeservedServiceLogSource s)
    {
        var issues = new List<DeservedServiceLogIssue>();
        var notes = new List<LocalizedText>();
        var severity = IssueSeverity.Note;
        var invoice = s.Invoice;

        // A log on a Canceled invoice still counts as invoiced.
        if (invoice is null)
        {
            issues.Add(DeservedServiceLogIssue.NotInvoiced);
            severity = Max(severity, s.Amount > 0 ? IssueSeverity.Fix : IssueSeverity.Review);
            notes.Add(s.Amount > 0 ? new LocalizedText("Not invoiced; amount {0}.", Money(s.Amount)) : new LocalizedText("Not invoiced; amount 0."));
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
                notes.Add(new LocalizedText("On invoice {0} but IsBilled is not set.", invoice.InvoiceNo));
            }
            if (invoice.Status == Domain.Enums.IStatus.Canceled)
                notes.Add(new LocalizedText("Invoice {0} is canceled.", invoice.InvoiceNo));
            if (invoice.CustomerId != s.CustomerId)
                notes.Add(new LocalizedText("Invoiced to {0}.", invoice.CustomerName));
            if (invoice.GroupAmount != s.Amount)
                notes.Add(new LocalizedText("Service charged {0} on the invoice, service log amount {1}.", Money(invoice.GroupAmount), Money(s.Amount)));
        }

        var recommendations = issues.Select(i => DeservedServiceLogIssues.Get(i).Recommendation).Distinct()
            .Select(r => new LocalizedText(r)).ToList();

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
            NoteItems = notes,
            Recommendations = recommendations
        };
    }

    private static IssueSeverity Max(IssueSeverity a, IssueSeverity b) => a > b ? a : b;
    private static string Money(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);
}
