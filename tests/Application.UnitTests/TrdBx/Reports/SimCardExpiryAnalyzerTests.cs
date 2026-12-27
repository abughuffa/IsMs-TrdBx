#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Export;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis.SimCardExpiryIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class SimCardExpiryAnalyzerTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static SimCardExpirySource Source(DateOnly? exDate, bool owned = true, bool hasSim = true, string sno = "862522030300001", string parent = "Parent") => new()
    {
        UnitId = 1, SNo = sno, UnitName = "Unit", UnitStatus = UStatus.InstalledActive,
        CustomerId = 11, CustomerName = "Child", ParentId = parent.Length, ParentName = parent,
        SimCardId = hasSim ? 7 : null, SimCardNo = hasSim ? "925551234" : null, ExDate = hasSim ? exDate : null, IsOwned = owned
    };

    private static SimCardExpiryRowDto Run(SimCardExpirySource s) => SimCardExpiryAnalyzer.Analyze(s, Today);

    [Test]
    public void ExpiredOwnedSim_IsFix_AndCanBeRecharged()
    {
        var row = Run(Source(new DateOnly(2026, 12, 20)));
        row.State.Should().Be(SimExpiryState.Expired);
        row.Issues.Should().Equal(Expired);
        row.Status.Should().Be(ReportStatus.Fix);
        row.DaysLeft.Should().Be(-3);
        row.CanRecharge.Should().BeTrue();
        row.Notes.Should().Contain("Expired on 2026-12-20 (3 days ago).");
        row.Recommendation.Should().Be("Recharge the SIM card.");
    }

    [Test]
    public void ExpiredSimNotOwned_CannotBeRecharged_AndIsNotAdvisedTo()
    {
        var row = Run(Source(new DateOnly(2021, 10, 5), owned: false));
        row.Issues.Should().Equal(Expired, NotOwned);
        row.CanRecharge.Should().BeFalse();
        row.Recommendation.Should().NotContain("Recharge the SIM card.").And.Contain("cannot be recharged here");
    }

    [TestCase(0)]
    [TestCase(30)]
    public void ExpiringWithin30Days_IsReview(int days)
    {
        var row = Run(Source(Today.AddDays(days)));
        row.State.Should().Be(SimExpiryState.ExpiringSoon);
        row.Status.Should().Be(ReportStatus.Review);
        row.CanRecharge.Should().BeFalse();
    }

    [Test]
    public void ExpiringAfter30Days_IsOk() =>
        Run(Source(Today.AddDays(31))).Status.Should().Be(ReportStatus.OK);

    [Test]
    public void NoExpiryDateOrNoSim_AreReview()
    {
        Run(Source(null)).Issues.Should().Equal(NoExpiryDate);
        var noSim = Run(Source(null, hasSim: false));
        noSim.Issues.Should().Equal(NoSimCard);
        noSim.State.Should().Be(SimExpiryState.NoSimCard);
    }

    [Test]
    public void Days_GroupRowsByExpiryDate_InDateOrder()
    {
        var report = new SimCardsExpiryReportDto
        {
            Today = Today,
            ExpiringWithinDays = 30,
            Rows =
            [
                Run(Source(new DateOnly(2027, 1, 5), sno: "A")),
                Run(Source(new DateOnly(2026, 12, 1), sno: "B")),
                Run(Source(new DateOnly(2027, 1, 5), sno: "C")),
                Run(Source(null, hasSim: false, sno: "D")),
            ]
        };
        report.Days.Select(d => (d.Date, d.Count)).Should().Equal((new DateOnly(2026, 12, 1), 1), (new DateOnly(2027, 1, 5), 2));
        report.Rechargeable.Should().Be(1);
    }

    [Test]
    public async Task Workbook_FormulasMatchTheReport()
    {
        var report = new SimCardsExpiryReportDto
        {
            Today = Today,
            ExpiringWithinDays = 30,
            Rows =
            [
                Run(Source(new DateOnly(2026, 12, 20), sno: "A1", parent: "Group A")),
                Run(Source(new DateOnly(2027, 1, 5), sno: "A2", parent: "Group A")),
                Run(Source(new DateOnly(2027, 1, 5), sno: "B1", parent: "Group B")),
                Run(Source(new DateOnly(2027, 6, 1), sno: "B2", parent: "Group B")),
            ]
        };
        SimCardsExpiryWorkbook.FileName(report).Should().Be("SimCardsExpiry-2026-12-23.xlsx");
        var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance)
            .RenderAsync(SimCardsExpiryWorkbook.Build(report, new DateTime(2026, 12, 23, 9, 0, 0)));
        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => SimCardsExpiryWorkbook.Build(report, new DateTime(2026, 12, 23, 9, 0, 0)));
        using var xl = new XLWorkbook(new MemoryStream(bytes));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Date", "By Parent", "SIM Cards");

        var byDate = xl.Worksheet("By Date");
        byDate.Cell(3, 2).Value.GetNumber().Should().Be(2); // 2027-01-05
        byDate.Cell(5, 1).GetString().Should().Be("Total");
        byDate.Cell(5, 2).Value.GetNumber().Should().Be(4);

        var summary = xl.Worksheet("Summary");
        double Figure(string label)
        {
            var row = Enumerable.Range(1, 60).First(r => summary.Cell(r, 1).GetString() == label);
            return summary.Cell(row, 3).Value.GetNumber();
        }
        Figure("Units").Should().Be(4);
        Figure("Expired").Should().Be(1);
        Figure("Expiring soon").Should().Be(2);
        Figure("Valid").Should().Be(1);
        Figure("Fix").Should().Be(1);
    }
}
