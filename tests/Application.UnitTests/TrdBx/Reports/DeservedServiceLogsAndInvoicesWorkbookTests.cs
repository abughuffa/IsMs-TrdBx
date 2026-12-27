#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Export;
using System.Collections.Generic;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class DeservedServiceLogsAndInvoicesWorkbookTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    private static async Task<XLWorkbook> Render(ReportWorkbook workbook)
    {
        var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(workbook);
        return new XLWorkbook(new MemoryStream(bytes));
    }

    /// <summary>Value in column C of the Summary row whose column A holds <paramref name="label"/>; asserts it is a formula.</summary>
    private static double Figure(IXLWorksheet summary, string label)
    {
        var row = Enumerable.Range(1, 80).First(r => summary.Cell(r, 1).GetString() == label);
        summary.Cell(row, 3).HasFormula.Should().BeTrue();
        return summary.Cell(row, 3).Value.GetNumber();
    }

    private static DeservedServiceLogRowDto Log(string parent, int id, decimal amount, IStatus? status, bool billed = true) =>
        DeservedServiceLogAnalyzer.Analyze(new DeservedServiceLogSource
        {
            ServiceLogId = id, ServiceNo = $"202612-{id:000}", ServiceTask = ServiceTask.Install, SerDate = new DateOnly(2026, 12, id),
            Description = "desc", Amount = amount, IsBilled = billed, CustomerId = 10, CustomerName = parent + " child",
            ParentId = parent.Length, ParentName = parent,
            Invoice = status is { } s ? new InvoiceRef(id, $"202612-1{id:00}", Today, InvoiceType.Install, s, 10, "c", amount, amount) : null
        });

    [Test]
    public async Task DeservedServiceLogs_WorkbookFormulasMatchTheReport()
    {
        var report = new DeservedServiceLogsReportDto
        {
            Today = Today,
            Rows =
            [
                Log("Group A", 1, 150m, IStatus.Paid),
                Log("Group A", 2, 50m, null, billed: false),     // NOT-INVOICED, Fix
                Log("Group B", 3, 0m, null, billed: false),      // NOT-INVOICED, Review
                Log("Group B", 4, 200m, IStatus.Draft),
            ]
        };
        DeservedServiceLogsWorkbook.FileName(report).Should().Be("DeservedServiceLogs-AllDates-2026-12-22.xlsx");

        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => DeservedServiceLogsWorkbook.Build(report, new DateTime(2026, 12, 22, 9, 0, 0)));
        using var xl = await Render(DeservedServiceLogsWorkbook.Build(report, new DateTime(2026, 12, 22, 9, 0, 0)));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Service Logs");
        xl.Worksheet("Service Logs").Cell(2, 3).GetString().Should().Be("202612-001");

        var summary = xl.Worksheet("Summary");
        Figure(summary, "Service logs").Should().Be(4);
        Figure(summary, "Amount").Should().Be(400);
        Figure(summary, "Invoiced amount").Should().Be(350);
        Figure(summary, "Paid amount").Should().Be(150);
        Figure(summary, "Not invoiced").Should().Be(2);
        Figure(summary, "Not invoiced amount").Should().Be(50);
        Figure(summary, "Fix").Should().Be(1);
        Figure(summary, "Review").Should().Be(1);

        var byParent = xl.Worksheet("By Parent");
        byParent.Cell(2, 1).GetString().Should().Be("Group A");
        byParent.Cell(2, 4).Value.GetNumber().Should().Be(1); // not invoiced
        byParent.Cell(4, 1).GetString().Should().Be("Total");
        byParent.Cell(4, 3).Value.GetNumber().Should().Be(400);
    }

    private static InvoiceRowDto Invoice(string no, IStatus status, decimal grand, decimal paid, DateOnly due) =>
        InvoiceAnalyzer.Analyze(new InvoiceSource
        {
            InvoiceId = 1, InvoiceNo = no, InvoiceDate = new DateOnly(2026, 1, 24), DueDate = due,
            PaymentDate = status == IStatus.Paid ? new DateOnly(2026, 2, 1) : null, Type = InvoiceType.Renew, Status = status,
            CustomerId = 10, CustomerName = "Child", ParentId = 1, ParentName = "Group A",
            Total = grand, GrandTotal = grand, PaidAmount = paid, ServiceLogs = 1, GroupsSubTotal = grand
        }, Today);

    [Test]
    public async Task Invoices_WorkbookFormulasMatchTheReport()
    {
        var report = new InvoicesReportDto
        {
            Today = Today,
            Period = ReportPeriod.ThisYear,
            From = new DateOnly(2026, 1, 1),
            To = new DateOnly(2026, 12, 31),
            Rows =
            [
                Invoice("202601-001", IStatus.Draft, 5300.634m, 0m, new DateOnly(2026, 2, 23)),   // OVERDUE
                Invoice("202601-010", IStatus.Paid, 1000m, 1000m, new DateOnly(2026, 2, 23)),
                Invoice("202601-011", IStatus.Canceled, 700m, 0m, new DateOnly(2026, 2, 23)),
            ]
        };
        InvoicesWorkbook.FileName(report).Should().Be("Invoices-ThisYear-2026-12-22.xlsx");

        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => InvoicesWorkbook.Build(report, new DateTime(2026, 12, 22, 9, 0, 0)));
        using var xl = await Render(InvoicesWorkbook.Build(report, new DateTime(2026, 12, 22, 9, 0, 0)));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Invoices");

        var summary = xl.Worksheet("Summary");
        Figure(summary, "Invoices").Should().Be(3);
        Figure(summary, "Grand total").Should().BeApproximately(7000.634, 0.0005);
        Figure(summary, "Paid").Should().Be(1000);
        Figure(summary, "Outstanding").Should().BeApproximately(5300.634, 0.0005);
        Figure(summary, "Overdue").Should().Be(1);
        Figure(summary, "Overdue amount").Should().BeApproximately(5300.634, 0.0005);
        Figure(summary, "Invoice status: Partially paid").Should().Be(0);
        Figure(summary, "Invoice status: Canceled").Should().Be(1);

        var byParent = xl.Worksheet("By Parent");
        byParent.Cell(2, 6).Value.GetNumber().Should().Be(1); // overdue
        byParent.Cell(3, 1).GetString().Should().Be("Total");
    }

    [Test]
    public async Task UnitsVsWialon_WorkbookFormulasMatchTheReport()
    {
        LocalUnitSide Local(string sno) => new()
        {
            UnitId = sno.Length, SNo = sno, UnitName = "Unit " + sno, ExpectedName = "Unit " + sno, Status = UStatus.InstalledActive,
            WUnitId = 1, SimCardNo = "925551234", CustomerId = 11, CustomerName = "Child", ParentId = 10, ParentName = "Group A",
            RootWUserId = 33, ExpectedAccountId = 77
        };
        WialonUnitSide Wialon(string uid, string phone) => new()
        {
            Id = 1, Name = "Unit " + uid, UniqueId = uid, Phone = phone, IsActive = true, AccountId = 77, GroupIds = new HashSet<long>()
        };
        var report = new UnitsVsWialonReportDto
        {
            Today = Today,
            ReadAt = new DateTime(2026, 12, 23, 10, 5, 0),
            WialonUnitsRead = 3,
            Rows =
            [
                UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Local = Local("A1"), Wialon = Wialon("A1", "+218925551234"), Match = UnitMatch.WialonId }),
                UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Local = Local("A2"), Wialon = Wialon("A2", "925551234"), Match = UnitMatch.WialonId }), // PHONE
                UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Local = Local("A3") }),                                                                // NOT-ON-WIALON
                UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Wialon = Wialon("W9", "+218945550000") }),                                              // NOT-LOCAL
            ]
        };
        UnitsVsWialonWorkbook.FileName(report).Should().Be("UnitsVsWialon-2026-12-23-1005.xlsx");

        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => UnitsVsWialonWorkbook.Build(report));
        using var xl = await Render(UnitsVsWialonWorkbook.Build(report));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Units");
        xl.Worksheet("Units").Cell(3, 9).GetString().Should().Be("925551234"); // Wialon phone kept as text

        var summary = xl.Worksheet("Summary");
        Figure(summary, "Units").Should().Be(4);
        Figure(summary, "On both").Should().Be(2);
        Figure(summary, "Local only").Should().Be(1);
        Figure(summary, "Wialon only").Should().Be(1);
        Figure(summary, "Fix").Should().Be(2);
        Figure(summary, "Review").Should().Be(1);
        Figure(summary, "OK").Should().Be(1);
    }
}
