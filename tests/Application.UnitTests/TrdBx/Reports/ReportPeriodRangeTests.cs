#nullable enable
using System;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class ReportPeriodRangeTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    // 2026-12-19 is a Saturday, 2026-12-25 a Friday.
    [TestCase(19)]
    [TestCase(22)]
    [TestCase(25)]
    public void ThisWeek_RunsSaturdayToFriday(int day)
    {
        var today = D(2026, 12, day);
        ReportPeriods.StartOf(ReportPeriod.ThisWeek, today).Should().Be(D(2026, 12, 19));
        ReportPeriods.EndOf(ReportPeriod.ThisWeek, today).Should().Be(D(2026, 12, 25));
    }

    [Test]
    public void TodayMonthAndYear_Ranges()
    {
        var today = D(2026, 2, 10);
        ReportPeriods.StartOf(ReportPeriod.Today, today).Should().Be(today);
        ReportPeriods.StartOf(ReportPeriod.ThisMonth, today).Should().Be(D(2026, 2, 1));
        ReportPeriods.EndOf(ReportPeriod.ThisMonth, today).Should().Be(D(2026, 2, 28));
        ReportPeriods.StartOf(ReportPeriod.ThisYear, today).Should().Be(D(2026, 1, 1));
    }

    [Test]
    public void NoPeriod_MeansAllDates()
    {
        ReportPeriods.Phrase((ReportPeriod?)null).Should().Be("all dates");
        ReportPeriods.FileToken((ReportPeriod?)null).Should().Be("AllDates");
        ReportPeriods.FileToken((ReportPeriod?)ReportPeriod.ThisMonth).Should().Be("ThisMonth");
    }
}
