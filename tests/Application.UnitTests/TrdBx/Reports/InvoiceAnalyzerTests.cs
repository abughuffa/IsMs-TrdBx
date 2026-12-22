#nullable enable
using System;
using System.Linq;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis.InvoiceIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class InvoiceAnalyzerTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    /// <summary>A clean, fully paid invoice of 1,000 with two service logs.</summary>
    private static InvoiceSource Source(IStatus status = IStatus.Paid, decimal paid = 1000m, DateOnly? paymentDate = null,
        DateOnly? due = null, decimal total = 1000m, decimal groups = 1000m, decimal grand = 1000m, int logs = 2,
        string[]? notDeserved = null, string[]? notBilled = null) => new()
    {
        InvoiceId = 1,
        InvoiceNo = "202611-003",
        InvoiceDate = new DateOnly(2026, 11, 1),
        DueDate = due ?? new DateOnly(2026, 12, 1),
        PaymentDate = status == IStatus.Paid ? paymentDate ?? new DateOnly(2026, 11, 20) : paymentDate,
        Type = InvoiceType.Renew,
        Status = status,
        CustomerId = 10,
        CustomerName = "Child",
        ParentId = 1,
        ParentName = "Parent",
        Total = total,
        GrandTotal = grand,
        PaidAmount = paid,
        ServiceLogs = logs,
        GroupsSubTotal = groups,
        LogsNotDeserved = notDeserved ?? [],
        LogsNotBilled = notBilled ?? []
    };

    private static InvoiceRowDto Run(InvoiceSource s) => InvoiceAnalyzer.Analyze(s, Today);

    [Test]
    public void PaidInvoice_IsOk()
    {
        var row = Run(Source());
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.Outstanding.Should().Be(0m);
        row.DaysOverdue.Should().Be(0);
    }

    [Test]
    public void OpenInvoicePastDueDate_IsOverdueFix()
    {
        var row = Run(Source(IStatus.Draft, paid: 0m, due: new DateOnly(2026, 2, 23)));
        row.Issues.Should().Equal(Overdue);
        row.Status.Should().Be(ReportStatus.Fix);
        row.DaysOverdue.Should().Be(302);
        row.Outstanding.Should().Be(1000m);
        row.Notes.Should().Contain("Draft; due 2026-02-23, 302 days overdue, outstanding 1,000.000.");
    }

    [Test]
    public void OpenInvoiceDueToday_IsNotOverdue() =>
        Run(Source(IStatus.Billed, paid: 0m, due: Today)).Issues.Should().BeEmpty();

    [Test]
    public void CanceledInvoice_IsNeverOverdue_AndOwesNothing()
    {
        var row = Run(Source(IStatus.Canceled, paid: 0m, due: new DateOnly(2026, 1, 1), notBilled: ["202601-001"]));
        row.Issues.Should().BeEmpty();
        row.Outstanding.Should().Be(0m);
    }

    [Test]
    public void TotalDifferentFromItemGroups_IsFix()
    {
        var row = Run(Source(total: 1000m, groups: 900m));
        row.Issues.Should().Equal(TotalMismatch);
        row.Notes.Should().Contain("Total 1,000.000 vs item groups 900.000.");
    }

    [Test]
    public void GrandTotalNotTotalMinusDiscountPlusTax_IsFix() =>
        Run(Source(grand: 1100m, paid: 1100m)).Issues.Should().Equal(TotalMismatch);

    [TestCase(IStatus.Paid, 900, true)]          // not fully paid
    [TestCase(IStatus.PartaillyPaid, 0, true)]   // nothing paid
    [TestCase(IStatus.PartaillyPaid, 1000, true)] // everything paid
    [TestCase(IStatus.PartaillyPaid, 400, false)]
    public void PaymentAgainstStatus(IStatus status, decimal paid, bool mismatch) =>
        Run(Source(status, paid: paid, due: new DateOnly(2027, 1, 31))).Issues.Contains(PaidMismatch).Should().Be(mismatch);

    [Test]
    public void PaidWithoutPaymentDate_IsFix()
    {
        var source = Source();
        var row = Run(new InvoiceSource
        {
            InvoiceId = source.InvoiceId, InvoiceNo = source.InvoiceNo, InvoiceDate = source.InvoiceDate, DueDate = source.DueDate,
            PaymentDate = null, Type = source.Type, Status = IStatus.Paid, CustomerId = 10, CustomerName = "Child",
            ParentId = 1, ParentName = "Parent", Total = 1000m, GrandTotal = 1000m, PaidAmount = 1000m,
            ServiceLogs = 2, GroupsSubTotal = 1000m
        });
        row.Issues.Should().Equal(PaidMismatch);
        row.Notes.Should().Contain("Paid without a payment date.");
    }

    [Test]
    public void NoServiceLogs_IsReview_NotATotalMismatch()
    {
        var row = Run(Source(logs: 0, groups: 0m));
        row.Issues.Should().Equal(NoLogs);
        row.Status.Should().Be(ReportStatus.Review);
    }

    [Test]
    public void LogsNotDeservedOrNotBilled_IsReview()
    {
        var row = Run(Source(notDeserved: ["202611-010"], notBilled: ["202611-011"]));
        row.Issues.Should().Equal(LogFlags);
        row.Status.Should().Be(ReportStatus.Review);
        row.Notes.Should().Contain("Not deserved: 202611-010.").And.Contain("Not billed: 202611-011.");
    }

    [Test]
    public void StatusText_IsClean() =>
        Run(Source(IStatus.PartaillyPaid, paid: 400m, due: new DateOnly(2027, 1, 31))).InvoiceStatusText.Should().Be("Partially paid");
}
