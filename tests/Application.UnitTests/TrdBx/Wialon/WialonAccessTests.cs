#nullable enable
using System;
using System.Linq;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Wialon;

/// <summary>
/// The rights lists of BLogic/AccessRightPresetMaskSet and their Wialon bits
/// (SDK core/check_items_billing, access flags tables).
/// </summary>
public class WialonAccessTests
{
    private static readonly WialonItemKind[] AllKinds = Enum.GetValues<WialonItemKind>();

    [TestCase(WialonAccessTarget.Account, WialonItemKind.Resource)]
    [TestCase(WialonAccessTarget.SharedReportsResource, WialonItemKind.Resource)]
    [TestCase(WialonAccessTarget.SubUsers, WialonItemKind.User)]
    [TestCase(WialonAccessTarget.AllUnitGroups, WialonItemKind.UnitGroup)]
    [TestCase(WialonAccessTarget.OwnUnitGroup, WialonItemKind.UnitGroup)]
    [TestCase(WialonAccessTarget.Units, WialonItemKind.Unit)]
    public void KindOf_MapsEveryTarget(WialonAccessTarget target, WialonItemKind kind) =>
        WialonAccess.KindOf(target).Should().Be(kind);

    [Test]
    public void KindOf_CoversEveryTarget()
    {
        foreach (var target in Enum.GetValues<WialonAccessTarget>())
            FluentActions.Invoking(() => WialonAccess.KindOf(target)).Should().NotThrow();
    }

    [TestCase(WialonItemKind.Resource, "avl_resource")]
    [TestCase(WialonItemKind.User, "user")]
    [TestCase(WialonItemKind.Unit, "avl_unit")]
    [TestCase(WialonItemKind.UnitGroup, "avl_unit_group")]
    [TestCase(WialonItemKind.Route, "avl_route")]
    public void WialonType_IsTheSearchItemsType(WialonItemKind kind, string type) =>
        WialonAccess.WialonType(kind).Should().Be(type);

    [TestCase(WialonItemKind.Resource, 17)]
    [TestCase(WialonItemKind.User, 3)]
    [TestCase(WialonItemKind.Unit, 15)]
    [TestCase(WialonItemKind.UnitGroup, 15)]
    [TestCase(WialonItemKind.Route, 1)]
    public void SpecialRights_HasTheListedNumberOfRights(WialonItemKind kind, int count) =>
        WialonAccess.SpecialRights(kind).Should().HaveCount(count);

    [Test]
    public void StandardRights_HasTheSixteenGeneralFlags()
    {
        WialonAccess.StandardRights.Should().HaveCount(16);
        WialonAccess.StandardRights.Aggregate(0L, (m, r) => m | r.Flag).Should().Be(0xFFFF);
    }

    [Test]
    public void UnitsAndUnitGroups_ShareOneRightsTable() =>
        WialonAccess.SpecialRights(WialonItemKind.UnitGroup).Should().BeSameAs(WialonAccess.SpecialRights(WialonItemKind.Unit));

    [TestCaseSource(nameof(AllKinds))]
    public void EveryRight_IsOneBit_AndNoTwoRightsShareABit(WialonItemKind kind)
    {
        var rights = WialonAccess.StandardRights.Concat(WialonAccess.SpecialRights(kind)).ToList();

        rights.Should().OnlyContain(r => r.Flag > 0 && (r.Flag & (r.Flag - 1)) == 0, "each right is a single flag bit");
        rights.Select(r => r.Flag).Should().OnlyHaveUniqueItems();
        rights.Select(r => r.Name).Should().OnlyHaveUniqueItems();
    }

    [TestCaseSource(nameof(AllKinds))]
    public void SpecialRights_UseOnlyTheBitsAboveTheGeneralFlags(WialonItemKind kind) =>
        WialonAccess.SpecialRights(kind).Should().OnlyContain(r => r.Flag >= 0x100000);

    [TestCaseSource(nameof(AllKinds))]
    public void ListedRightsMask_IsEveryListedFlag_AndFitsInAllRights(WialonItemKind kind)
    {
        var expected = WialonAccess.StandardRights.Concat(WialonAccess.SpecialRights(kind))
            .Aggregate(0L, (m, r) => m | r.Flag);

        var mask = WialonAccess.ListedRightsMask(kind);

        mask.Should().Be(expected);
        (mask & ~WialonAccess.AllRights).Should().Be(0);
    }

    [Test]
    public void KnownWialonBits_AreWhereTheSdkPutsThem()
    {
        WialonAccess.SpecialRights(WialonItemKind.Resource).Should().Contain((0x100000000, "Manage account"));
        WialonAccess.SpecialRights(WialonItemKind.User).Should().Contain((0x200000, "Act on behalf of this user (create objects, log in, etc.)"));
        WialonAccess.SpecialRights(WialonItemKind.Unit).Should().Contain((0x1000000, "Send commands"));
        WialonAccess.AllRights.Should().Be(0xFFFFFFFFFFFFFFF);
    }
}

/// <summary>WialonSyncReport.ToResult: what a daily-task command returns after its Wialon tasks ran.</summary>
public class WialonSyncReportTests
{
    [Test]
    public void AllTasksDone_IsAPlainSuccess()
    {
        var result = new WialonSyncReport(2, 0, []).ToResult(7);

        result.Succeeded.Should().BeTrue();
        result.Data.Should().Be(7);
        result.Errors.Should().BeEmpty();
    }

    [Test]
    public void NothingToRun_IsAPlainSuccess() =>
        WialonSyncReport.Nothing.ToResult(7).Errors.Should().BeEmpty();

    [Test]
    public void FailedTasks_StillSucceed_ButCarryOneWarning()
    {
        var result = new WialonSyncReport(1, 2, ["timeout", "error 7"]).ToResult(7);

        result.Succeeded.Should().BeTrue("the local change is already saved");
        result.Data.Should().Be(7);
        var warning = result.Errors.Should().ContainSingle().Subject;
        warning.Should().Contain("2 task(s) still pending").And.Contain("timeout; error 7");
    }

    [Test]
    public void SuccessWithWarnings_KeepsDataAndWarnings()
    {
        var result = Result<int>.SuccessWithWarnings(3, ["a", "b"]);

        result.Succeeded.Should().BeTrue();
        result.Data.Should().Be(3);
        result.ErrorMessage.Should().Be("a, b");
    }
}
