#nullable enable
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis.DeservedServiceLogIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class DeservedServiceLogAnalyzerTests
{
    private static InvoiceRef Invoice(IStatus status = IStatus.Paid, decimal amount = 150m, int customerId = 10) =>
        new(7, "202612-001", new System.DateOnly(2026, 12, 10), InvoiceType.Install, status, customerId, "Child", amount, amount + 30m);

    private static DeservedServiceLogSource Source(decimal amount = 150m, bool billed = true, InvoiceRef? invoice = null, bool invoiced = true) => new()
    {
        ServiceLogId = 1,
        ServiceNo = "202612-050",
        ServiceTask = ServiceTask.Install,
        SerDate = new System.DateOnly(2026, 12, 5),
        Description = "تركيب وحدة جديدة (862522030300001).",
        Amount = amount,
        IsBilled = billed,
        CustomerId = 10,
        CustomerName = "Child",
        ParentId = 1,
        ParentName = "Parent",
        Invoice = invoiced ? invoice ?? Invoice() : null
    };

    [Test]
    public void InvoicedAndBilled_IsOk()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source());
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.InvoiceState.Should().Be(InvoiceState.Paid);
        row.InvoicedAmount.Should().Be(180m); // service charge plus subscription items
    }

    [Test]
    public void NotInvoicedWithAmount_IsFix()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(billed: false, invoiced: false));
        row.Issues.Should().Equal(NotInvoiced);
        row.Status.Should().Be(ReportStatus.Fix);
        row.InvoiceState.Should().Be(InvoiceState.NotInvoiced);
        row.InvoiceStateText.Should().Be("Not invoiced");
        row.Notes.Should().Contain("Not invoiced; amount 150.000.");
    }

    [Test]
    public void NotInvoicedWithZeroAmount_IsReview()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(amount: 0m, billed: false, invoiced: false));
        row.Issues.Should().Equal(NotInvoiced);
        row.Status.Should().Be(ReportStatus.Review);
    }

    [Test]
    public void BilledWithoutInvoice_IsFix_EvenWithZeroAmount()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(amount: 0m, billed: true, invoiced: false));
        row.Issues.Should().Equal(NotInvoiced, BilledWithoutInvoice);
        row.Status.Should().Be(ReportStatus.Fix);
        row.IssueCodes.Should().Be("NOT-INVOICED, BILLED-NO-INVOICE");
    }

    [Test]
    public void OnAnInvoiceButNotBilled_IsFix()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(billed: false));
        row.Issues.Should().Equal(InvoicedNotBilled);
        row.Status.Should().Be(ReportStatus.Fix);
        row.Recommendation.Should().Be("Set IsBilled.");
    }

    [Test]
    public void CanceledInvoice_StillCountsAsInvoiced()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(invoice: Invoice(IStatus.Canceled)));
        row.Issues.Should().BeEmpty();
        row.InvoiceState.Should().Be(InvoiceState.Canceled);
        row.Notes.Should().Contain("Invoice 202612-001 is canceled.");
    }

    [Test]
    public void OtherInvoiceCustomerAndAmount_AreNotes()
    {
        var row = DeservedServiceLogAnalyzer.Analyze(Source(invoice: Invoice(amount: 120m, customerId: 11) with { CustomerName = "Sibling" }));
        row.Status.Should().Be(ReportStatus.OK);
        row.Notes.Should().Contain("Invoiced to Sibling.").And.Contain("Service charged 120.000 on the invoice, service log amount 150.000.");
    }

    [Test]
    public void PartiallyPaid_HasACleanStateName() =>
        DeservedServiceLogAnalyzer.Analyze(Source(invoice: Invoice(IStatus.PartaillyPaid))).InvoiceStateText.Should().Be("Partially paid");
}
