#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Export;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class LastSubscriptionsWorkbookTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    private static LastSubscriptionRowDto Row(string parent, string sno, DateOnly se, decimal fees, bool billed,
        ServiceTask task = ServiceTask.TrdbxDataUpload, int logCustomerId = 10)
    {
        var source = new LastSubscriptionSource
        {
            UnitId = int.Parse(sno[^4..]), SNo = sno, UnitName = "Unit " + sno[^4..], UnitStatus = UStatus.InstalledActive,
            CustomerId = 10, CustomerName = parent + " child", ParentId = 1, ParentName = parent,
            SubscriptionId = 1, SubscriptionDescription = "رفع بيانات – تجديد الأشتراك للوحدة",
            SsDate = new DateOnly(2026, 1, 1), SeDate = se, DailyFees = fees,
            ServiceLogId = 2, ServiceNo = "202612-001", ServiceTask = task, ServiceLogDescription = $"({sno})",
            SerDate = new DateOnly(2026, 1, 1), IsBilled = billed, ServiceLogCustomerId = logCustomerId, ServiceLogParentId = logCustomerId == 10 ? 1 : 2
        };
        return LastSubscriptionAnalyzer.Analyze(source, Today, ReportPeriod.ThisMonth);
    }

    private static LastSubscriptionsReportDto Report() => new()
    {
        Today = Today,
        Period = ReportPeriod.ThisMonth,
        PeriodEnd = new DateOnly(2026, 12, 31),
        Rows =
        [
            Row("Group A", "862522030300001", new DateOnly(2026, 12, 31), 0m, true),            // OK, due
            Row("Group A", "862522030300002", new DateOnly(2026, 6, 30), 0m, true),             // expired -> Fix
            Row("Group B", "862522030300003", new DateOnly(2027, 3, 1), 0.534m, false, ServiceTask.ActivateUnit, logCustomerId: 99), // CUST-OTHER + NOT-BILLED -> Fix
        ]
    };

    [Test]
    public void FileName_HasPeriodAndDate() =>
        LastSubscriptionsWorkbook.FileName(Report()).Should().Be("LastSubscriptions-ThisMonth-2026-12-22.xlsx");

    [Test]
    public void Build_HasThreeSheets_DetailHeadersAndOneRowPerUnit()
    {
        var workbook = LastSubscriptionsWorkbook.Build(Report(), new DateTime(2026, 12, 22, 10, 0, 0));
        workbook.Sheets.Select(s => s.Name).Should().Equal("Summary", "By Parent", "Last Subscriptions");

        var detail = workbook.Sheets[2];
        var headers = detail.Cells.Where(c => c.Row == 1).OrderBy(c => c.Column).Select(c => (string)c.Value!).ToList();
        headers.Should().StartWith(["Parent", "Child", "SNo", "UnitName", "Unit Status", "ServiceLog Id",
            "ServiceLog Description", "Sub Id", "Subscription Description", "Sub SsDate", "Sub SeDate", "IsBilled"]);
        headers.Should().EndWith(["Sub State", "Status", "Issues", "Notes", "Recommendation"]);
        detail.Cells.Select(c => c.Row).Max().Should().Be(4);
        detail.Table!.LastRow.Should().Be(4);
    }

    [Test]
    public Task Arabic_CalculatesLikeEnglish() =>
        ArabicWorkbook.ShouldCalculateLikeEnglish(() => LastSubscriptionsWorkbook.Build(Report(), new DateTime(2026, 12, 22, 10, 0, 0)));

    [Test]
    public async Task Render_WritesFormulasWithCalculatedCounts()
    {
        var workbook = LastSubscriptionsWorkbook.Build(Report(), new DateTime(2026, 12, 22, 10, 0, 0));
        var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(workbook);

        using var xl = new XLWorkbook(new MemoryStream(bytes));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Last Subscriptions");

        var detail = xl.Worksheet("Last Subscriptions");
        detail.Cell(2, 3).GetString().Should().Be("862522030300001");
        detail.Cell(2, 3).Style.NumberFormat.Format.Should().Be("@");
        detail.Cell(2, 1).Style.Font.FontName.Should().Be("Arial");
        detail.Tables.Should().ContainSingle();

        var summary = xl.Worksheet("Summary");
        string Label(int row) => summary.Cell(row, 1).GetString();
        int Count(string label)
        {
            var row = Enumerable.Range(1, 60).First(r => Label(r) == label);
            summary.Cell(row, 3).HasFormula.Should().BeTrue();
            return (int)summary.Cell(row, 3).Value.GetNumber();
        }
        Count("Units").Should().Be(3);
        Count("Fix").Should().Be(2);
        Count("OK").Should().Be(1);
        Count("Expired").Should().Be(1);
        Count("Due this month").Should().Be(1);
        Count("Active beyond this month").Should().Be(1);

        var byParent = xl.Worksheet("By Parent");
        byParent.Cell(2, 1).GetString().Should().Be("Group A");
        byParent.Cell(2, 2).Value.GetNumber().Should().Be(2);
        byParent.Cell(4, 1).GetString().Should().Be("Total");
        byParent.Cell(4, 2).Value.GetNumber().Should().Be(3);
    }
}
