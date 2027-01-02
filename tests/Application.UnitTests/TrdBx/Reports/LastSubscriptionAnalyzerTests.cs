#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis.LastSubscriptionIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class LastSubscriptionAnalyzerTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>A clean unit: billed zero-fee data upload for 2026, following a 2025 period, no issues.</summary>
    private static LastSubscriptionSource Source(
        DateOnly? ss = null, DateOnly? se = null, string? subDesc = null, decimal fees = 0m, bool billed = true,
        bool invoiced = false, ServiceTask task = ServiceTask.TrdbxDataUpload, int customerId = 10, int parentId = 1,
        int logCustomerId = 10, int logParentId = 1, bool customerAvailable = true, string? unitName = "Unit A",
        IReadOnlyList<SubscriptionPeriod>? others = null,
        int subsOnLog = 1)
    {
        var start = ss ?? D(2026, 1, 1);
        var end = se ?? D(2026, 12, 31);
        return new LastSubscriptionSource
        {
            UnitId = 100,
            SNo = "862522030300001",
            UnitName = unitName,
            UnitStatus = UStatus.InstalledActive,
            CustomerId = customerId,
            CustomerName = "Child",
            CustomerIsAvailable = customerAvailable,
            ParentId = parentId,
            ParentName = "Parent",
            SubscriptionId = 500,
            SubscriptionDescription = subDesc ?? $"رفع بيانات – تجديد الأشتراك للوحدة من ({start:dd-MM-yyyy}) حتى ({end:dd-MM-yyyy}).",
            SsDate = start,
            SeDate = end,
            DailyFees = fees,
            Invoiced = invoiced,
            ServiceLogId = 900,
            ServiceNo = "202612-001",
            ServiceTask = task,
            ServiceLogDescription = "رفع بيانات – تجديد اشتراك الوحدة (862522030300001).",
            SerDate = start,
            IsBilled = billed,
            ServiceLogCustomerId = logCustomerId,
            ServiceLogParentId = logParentId,
            SubscriptionsOnServiceLog = subsOnLog,
            OtherSubscriptions = others ?? [new SubscriptionPeriod(1, D(2025, 1, 1), D(2025, 12, 31))]
        };
    }

    private static LastSubscriptionRowDto Run(LastSubscriptionSource s, ReportPeriod period = ReportPeriod.ThisMonth) =>
        LastSubscriptionAnalyzer.Analyze(s, Today, period);

    [Test]
    public void CleanUnit_IsOk_AndDueThisMonth()
    {
        var row = Run(Source());
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.SubState.Should().Be(SubState.Due);
        row.SubStateText.Should().Be("Due this month");
        row.Recommendation.Should().Be("Renew from 2027-01-01.");
        row.Notes.Should().Be("Data upload with zero fees; nothing to invoice for this period.");
    }

    // ---- State and period ----

    [Test]
    public void EndedBeforeToday_IsExpired_AndFix()
    {
        var row = Run(Source(ss: D(2025, 1, 1), se: D(2025, 12, 31), others: []));
        row.Issues.Should().Contain(Expired);
        row.SubState.Should().Be(SubState.Expired);
        row.Status.Should().Be(ReportStatus.Fix);
        row.Recommendation.Should().StartWith("Renew the subscription, or deactivate the unit.");
    }

    [TestCase(2025, 12, 31, true)]
    [TestCase(2026, 12, 30, true)]
    [TestCase(2026, 12, 31, false)]
    [TestCase(2027, 3, 1, false)]
    public void CanRenew_WhenItEndsBeforeTheLastDayOfTheYear(int year, int month, int day, bool expected) =>
        Run(Source(ss: D(2025, 1, 1), se: D(year, month, day), others: []), ReportPeriod.Today).CanRenew.Should().Be(expected);

    [TestCase(2025, 12, 21, false)] // a year more is already over
    [TestCase(2025, 12, 22, true)]
    [TestCase(2026, 12, 21, true)]
    [TestCase(2026, 12, 22, false)] // not expired yet
    public void CanRenewAnnually_WhenExpired_AndTheNewYearIsNotOver(int year, int month, int day, bool expected) =>
        Run(Source(ss: D(2025, 1, 1), se: D(year, month, day), others: [])).CanRenewAnnually.Should().Be(expected);

    [Test]
    public void EndingToday_IsDueNotExpired()
    {
        var row = Run(Source(se: Today), ReportPeriod.Today);
        row.Issues.Should().NotContain(Expired);
        row.SubState.Should().Be(SubState.Due);
        row.SubStateText.Should().Be("Due today");
    }

    [TestCase(ReportPeriod.Today, SubState.ActiveBeyond)]
    [TestCase(ReportPeriod.ThisWeek, SubState.ActiveBeyond)] // week ends Friday 2026-12-25
    [TestCase(ReportPeriod.ThisMonth, SubState.Due)]
    [TestCase(ReportPeriod.ThisYear, SubState.Due)]
    public void EndingOnTheLastDayOfTheMonth_DependsOnThePeriod(ReportPeriod period, SubState expected) =>
        Run(Source(se: D(2026, 12, 31)), period).SubState.Should().Be(expected);

    [Test]
    public void EndingOnThePeriodEnd_IsDue() =>
        Run(Source(se: D(2026, 12, 25)), ReportPeriod.ThisWeek).SubState.Should().Be(SubState.Due);

    [Test]
    public void EndingAfterThePeriod_IsActiveBeyond_WithNextRenewalDate()
    {
        var row = Run(Source(ss: D(2026, 10, 20), se: D(2027, 10, 20), others: []), ReportPeriod.ThisYear);
        row.SubState.Should().Be(SubState.ActiveBeyond);
        row.SubStateText.Should().Be("Active beyond this year");
        row.Recommendation.Should().Be("Next renewal due 2027-10-20.");
    }

    // ---- Overlap, same day, gap ----

    [Test]
    public void OverlapWithPreviousPeriod_IsFix_WithDays()
    {
        var row = Run(Source(ss: D(2026, 7, 8), others: [new SubscriptionPeriod(1, D(2025, 7, 16), D(2026, 7, 16))]));
        row.Issues.Should().Contain(Overlap).And.NotContain(SameDay);
        row.Status.Should().Be(ReportStatus.Fix);
        row.Notes.Should().Contain("Overlaps another subscription by 8 days (previous ends 2026-07-16).");
    }

    [Test]
    public void StartingOnThePreviousEndDay_IsOnlyANote()
    {
        var row = Run(Source(ss: D(2026, 7, 16), others: [new SubscriptionPeriod(1, D(2025, 7, 16), D(2026, 7, 16))]));
        row.Issues.Should().Equal(SameDay);
        row.Status.Should().Be(ReportStatus.OK);
    }

    [Test]
    public void StartingTheDayAfterThePreviousEnd_HasNoGap()
    {
        var row = Run(Source(ss: D(2026, 7, 17), others: [new SubscriptionPeriod(1, D(2025, 7, 16), D(2026, 7, 16))]));
        row.Issues.Should().BeEmpty();
    }

    [Test]
    public void GapAfterThePreviousEnd_IsNotReported()
    {
        // Units can stay inactive for a while and be activated later.
        var row = Run(Source(ss: D(2026, 2, 25), others: [new SubscriptionPeriod(1, D(2023, 1, 1), D(2023, 12, 31))]));
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.Notes.Should().NotContain("No subscription");
    }

    [Test]
    public void UnitWithNoOtherSubscription_HasNoGapOrOverlap() =>
        Run(Source(others: [])).Issues.Should().BeEmpty();

    // ---- Description dates ----

    [Test]
    public void DescriptionStartDifferentFromSsDate_IsFix()
    {
        var row = Run(Source(ss: D(2026, 2, 9), subDesc: "رفع بيانات – تجديد الأشتراك للوحدة من (01-01-2026) حتى (31-12-2026).",
            others: [new SubscriptionPeriod(1, D(2025, 2, 9), D(2026, 2, 8))]));
        row.Issues.Should().Equal(DescriptionDate);
        row.Notes.Should().Contain("Description start 2026-01-01 vs SsDate 2026-02-09.");
    }

    [Test]
    public void DescriptionInMonthDayFormat_MatchingTheDates_IsFine() =>
        Run(Source(ss: D(2026, 1, 1), subDesc: "دورة اشتراك كامل جديدة من التاريخ 1/1/2026 حتى التاريخ 12/31/2026."))
            .Issues.Should().NotContain(DescriptionDate);

    [Test]
    public void DescriptionEndDifferentFromSeDate_IsFix() =>
        Run(Source(subDesc: "دورة اشتراك كامل جديدة من التاريخ 1/1/2026 حتى التاريخ 12/30/2026."))
            .Issues.Should().Contain(DescriptionDate);

    // ---- Not reported: some service logs are created without a subscription ----

    [Test]
    public void DataUploadSubscriptionOnAnActivationLog_IsNotReported()
    {
        var row = Run(Source(task: ServiceTask.ActivateUnit));
        row.Issues.Should().BeEmpty();
        row.Notes.Should().NotContain("Linked to");
    }

    // ---- Customers ----

    [Test]
    public void ServiceLogUnderAnotherChildOfTheSameGroup_IsNotReported()
    {
        // Service logs are created under the current customer; the unit may later move within the group.
        var row = Run(Source(logCustomerId: 11, logParentId: 1));
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.Notes.Should().NotContain("Service log under customer");
    }

    [Test]
    public void ServiceLogUnderAnotherGroup_IsFix()
    {
        var row = Run(Source(logCustomerId: 20, logParentId: 2));
        row.Issues.Should().Equal(CustomerOtherGroup);
        row.Status.Should().Be(ReportStatus.Fix);
    }

    [Test]
    public void UnavailableCustomerAndEmptyName_AreNotes()
    {
        var row = Run(Source(customerAvailable: false, unitName: "  "));
        row.Issues.Should().BeEquivalentTo([CustomerUnavailable, NoUnitName]);
        row.Status.Should().Be(ReportStatus.OK);
    }

    // ---- Billing ----

    [Test]
    public void FeeBearingUnbilledSubscription_IsReview()
    {
        var row = Run(Source(task: ServiceTask.ActivateUnit, fees: 0.534m, billed: false,
            subDesc: "دورة اشتراك كامل من تاريخ العملية حتى آخر يوم بالسنة الحالية للفترة من 1/1/2026 حتى 12/31/2026."));
        row.Issues.Should().Equal(NotBilled);
        row.Notes.Should().Contain("0.534/day, not billed.");
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    public void BilledOrInvoiced_IsNotFlagged(bool billed, bool invoiced) =>
        Run(Source(fees: 0.534m, billed: billed, invoiced: invoiced)).Issues.Should().NotContain(NotBilled);

    [Test]
    public void ZeroFeeUnbilled_IsNotFlagged() =>
        Run(Source(fees: 0m, billed: false)).Issues.Should().NotContain(NotBilled);

    // ---- Status priority and notes ----

    [Test]
    public void StatusIsTheHighestSeverity_AndOnlyFixAndReviewRecommendationsAreListed()
    {
        var row = Run(Source(logCustomerId: 20, logParentId: 2, fees: 0.534m, billed: false, unitName: null));
        row.Issues.Should().Equal(CustomerOtherGroup, NotBilled, NoUnitName);
        row.Status.Should().Be(ReportStatus.Fix);
        row.Recommendation.Should().Contain(LastSubscriptionIssues.Get(CustomerOtherGroup).Recommendation)
            .And.Contain(LastSubscriptionIssues.Get(NotBilled).Recommendation)
            .And.NotContain(LastSubscriptionIssues.Get(NoUnitName).Recommendation);
        row.IssueCodes.Should().Be("CUST-OTHER, NOT-BILLED, NO-NAME");
    }

    [Test]
    public void SharedServiceLog_IsMentionedInNotes() =>
        Run(Source(subsOnLog: 2)).Notes.Should().Contain("Service log 202612-001 carries 2 subscriptions.");

    [Test]
    public void EveryIssueHasACatalogueEntry()
    {
        foreach (var issue in Enum.GetValues<LastSubscriptionIssue>())
            LastSubscriptionIssues.Get(issue).Code.Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public void IgnoredChecks_AreNotInTheCatalogue() =>
        LastSubscriptionIssues.All.Select(i => i.Code).Should().NotContain(["TASK-LINK", "LATER-LOGS", "GAP", "CUST-GROUP"]);
}
