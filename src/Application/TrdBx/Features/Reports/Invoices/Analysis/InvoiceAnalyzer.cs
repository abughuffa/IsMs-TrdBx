using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;

/// <summary>Runs the Invoices checks on one invoice, as of today. Pure logic: no database access.</summary>
public static class InvoiceAnalyzer
{
    public static InvoiceRowDto Analyze(InvoiceSource s, DateOnly today)
    {
        var issues = new List<InvoiceIssue>();
        var notes = new List<LocalizedText>();
        var canceled = s.Status == IStatus.Canceled;
        var outstanding = canceled ? 0m : s.GrandTotal - s.PaidAmount;

        // Overdue: still open after the due date.
        var daysOverdue = 0;
        if (s.Status is not (IStatus.Paid or IStatus.Canceled) && s.DueDate < today)
        {
            daysOverdue = today.DayNumber - s.DueDate.DayNumber;
            issues.Add(InvoiceIssue.Overdue);
            notes.Add(new LocalizedText("{0}; due {1}, {2} days overdue, outstanding {3}.", new LocalizedText(InvoiceStates.From(s.Status).GetDisplayName()), Fmt(s.DueDate), daysOverdue, Money(outstanding)));
        }

        // Totals
        var expectedGrand = s.Total - s.DiscountAmount + s.TaxAmount;
        var groupsDiffer = s.ServiceLogs > 0 && s.Total != s.GroupsSubTotal; // an invoice without logs is NO-LOGS instead
        if (groupsDiffer || s.GrandTotal != expectedGrand)
        {
            issues.Add(InvoiceIssue.TotalMismatch);
            if (groupsDiffer)
                notes.Add(new LocalizedText("Total {0} vs item groups {1}.", Money(s.Total), Money(s.GroupsSubTotal)));
            if (s.GrandTotal != expectedGrand)
                notes.Add(new LocalizedText("Grand total {0} vs Total - Discount + Tax {1}.", Money(s.GrandTotal), Money(expectedGrand)));
        }

        // Payment against status
        LocalizedText? paymentProblem = s.Status switch
        {
            IStatus.Paid when s.PaidAmount != s.GrandTotal => new LocalizedText("Paid {0} of {1}.", Money(s.PaidAmount), Money(s.GrandTotal)),
            IStatus.Paid when s.PaymentDate is null => new LocalizedText("Paid without a payment date."),
            IStatus.PartaillyPaid when s.PaidAmount <= 0 => new LocalizedText("Partially paid with nothing paid."),
            IStatus.PartaillyPaid when s.PaidAmount >= s.GrandTotal => new LocalizedText("Partially paid but {0} of {1} paid.", Money(s.PaidAmount), Money(s.GrandTotal)),
            _ => null
        };
        if (paymentProblem is not null)
        {
            issues.Add(InvoiceIssue.PaidMismatch);
            notes.Add(paymentProblem);
        }

        if (s.ServiceLogs == 0)
            issues.Add(InvoiceIssue.NoLogs);

        // Service log flags; a canceled invoice's logs may rightly be unbilled.
        if (!canceled && (s.LogsNotDeserved.Count > 0 || s.LogsNotBilled.Count > 0))
        {
            issues.Add(InvoiceIssue.LogFlags);
            if (s.LogsNotDeserved.Count > 0) notes.Add(new LocalizedText("Not deserved: {0}.", string.Join(", ", s.LogsNotDeserved)));
            if (s.LogsNotBilled.Count > 0) notes.Add(new LocalizedText("Not billed: {0}.", string.Join(", ", s.LogsNotBilled)));
        }

        var infos = issues.Select(InvoiceIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);

        return new InvoiceRowDto
        {
            InvoiceId = s.InvoiceId,
            InvoiceNo = s.InvoiceNo,
            InvoiceDate = s.InvoiceDate,
            DueDate = s.DueDate,
            PaymentDate = s.PaymentDate,
            Type = s.Type,
            InvoiceStatus = s.Status,
            Parent = s.ParentName,
            ParentId = s.ParentId,
            Customer = s.CustomerName,
            CustomerId = s.CustomerId,
            CustomerName = s.CustomerOwnName ?? s.CustomerName,
            ServiceLogs = s.ServiceLogs,
            Total = s.Total,
            DiscountAmount = s.DiscountAmount,
            TaxAmount = s.TaxAmount,
            GrandTotal = s.GrandTotal,
            PaidAmount = s.PaidAmount,
            Outstanding = outstanding,
            DaysOverdue = daysOverdue,
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = infos.Select(i => i.Recommendation).Distinct().Select(r => new LocalizedText(r)).ToList()
        };
    }

    private static string Fmt(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Money(decimal value) => value.ToString("#,##0.000", CultureInfo.InvariantCulture);
}
