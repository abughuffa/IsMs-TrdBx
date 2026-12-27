#nullable enable
using System;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class ReportPeriodsTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Test]
    public void Today_EndsToday() =>
        ReportPeriods.EndOf(ReportPeriod.Today, D(2026, 12, 22)).Should().Be(D(2026, 12, 22));

    // The week runs Saturday to Friday. 2026-12-19 is a Saturday, 2026-12-25 a Friday.
    [TestCase(19, 25)] // Saturday -> the coming Friday
    [TestCase(22, 25)] // Tuesday
    [TestCase(24, 25)] // Thursday
    [TestCase(25, 25)] // Friday -> the same day
    [TestCase(26, 1)]  // Saturday -> next Friday, 2027-01-01
    public void ThisWeek_EndsOnFriday(int day, int expectedDay)
    {
        var today = D(2026, 12, day);
        var end = ReportPeriods.EndOf(ReportPeriod.ThisWeek, today);
        end.DayOfWeek.Should().Be(DayOfWeek.Friday);
        end.Day.Should().Be(expectedDay);
        end.DayNumber.Should().BeInRange(today.DayNumber, today.DayNumber + 6);
    }

    [TestCase(2026, 2, 10, 28)]
    [TestCase(2028, 2, 10, 29)]
    [TestCase(2026, 12, 22, 31)]
    public void ThisMonth_EndsOnTheLastDayOfTheMonth(int y, int m, int d, int lastDay) =>
        ReportPeriods.EndOf(ReportPeriod.ThisMonth, D(y, m, d)).Should().Be(D(y, m, lastDay));

    [Test]
    public void ThisYear_EndsOn31December() =>
        ReportPeriods.EndOf(ReportPeriod.ThisYear, D(2026, 3, 5)).Should().Be(D(2026, 12, 31));
}

public class DescriptionDatesTests
{
    [Test]
    public void ReadsDayMonthYearInBrackets()
    {
        var (start, end) = DescriptionDates.Parse("رفع بيانات – تجديد الأشتراك للوحدة من (09-02-2026) حتى (31-12-2026).");
        start.Should().Be(new DateOnly(2026, 2, 9));
        end.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Test]
    public void ReadsMonthDayYearWithTheWordDate()
    {
        var (start, end) = DescriptionDates.Parse("دورة اشتراك كامل جديدة من التاريخ 2/10/2026 حتى التاريخ 12/31/2026.");
        start.Should().Be(new DateOnly(2026, 2, 10));
        end.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Test]
    public void ReadsMonthDayYearWithoutTheWordDate()
    {
        var (start, end) = DescriptionDates.Parse("دورة اشتراك كامل من تاريخ العملية حتى آخر يوم بالسنة الحالية للفترة من 2/25/2026 حتى 12/31/2026.");
        start.Should().Be(new DateOnly(2026, 2, 25));
        end.Should().Be(new DateOnly(2026, 12, 31));
    }

    [TestCase("رفع بيانات – تجديد الأشتراك للوحدة من (\u200E2026-02-09) حتى (\u200E2026-12-31).")]
    [TestCase("رفع دورة اشتراك كامل جديدة من التاريخ \u200E2026-02-09 حتى التاريخ \u200E2026-12-31.")]
    public void ReadsUploadedTextWithRewrittenDates(string description)
    {
        DescriptionDates.Parse(description).Should().Be((new DateOnly(2026, 2, 9), new DateOnly(2026, 12, 31)));
    }

    [Test]
    public void ReadsTemplateTextSavedWithTheOldDateOrder()
    {
        DescriptionDates.Parse("تجديد اشتراك ف1 بدءًا بـ (09-02-2026) وانتهاءً بـ (31-12-2026).")
            .Should().Be((new DateOnly(2026, 2, 9), new DateOnly(2026, 12, 31)));
    }

    [Test]
    public void ReadsEverySubscriptionDescriptionTemplate()
    {
        foreach (var key in SubscriptionDescriptions.Keys)
        {
            var text = SubscriptionDescriptions.Render(key, new DateOnly(2026, 2, 9), new DateOnly(2026, 12, 31));
            DescriptionDates.Parse(text).Should().Be((new DateOnly(2026, 2, 9), new DateOnly(2026, 12, 31)), key);
        }
    }

    [TestCase("قيمة اشتراك ف3 مستحق حتى تاريخ التنفيذ.")]
    [TestCase("")]
    [TestCase("من (31-02-2026) حتى (40-13-2026)")]
    public void ReturnsNothing_ForOtherFormatsAndInvalidDates(string description)
    {
        var (start, end) = DescriptionDates.Parse(description);
        start.Should().BeNull();
        end.Should().BeNull();
    }
}
