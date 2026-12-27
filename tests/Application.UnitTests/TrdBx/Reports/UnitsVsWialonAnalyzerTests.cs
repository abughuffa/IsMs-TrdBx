#nullable enable
using System.Collections.Generic;
using System.Linq;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis.UnitsVsWialonIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class UnitsVsWialonAnalyzerTests
{
    private static readonly WialonGroupRef MainGroup = new(500, "Parent");
    private static readonly WialonGroupRef OwnSubGroup = new(501, "Child A");
    private static readonly WialonGroupRef SiblingGroup = new(502, "Child B");

    private static LocalUnitSide Local(UStatus status = UStatus.InstalledActive, string name = "Truck 2025-3026", string? sim = "925551234",
        long? wid = 9001, long? expectedAccount = 77, long? rootUser = 33) => new()
    {
        UnitId = 1,
        SNo = "862522030300001",
        UnitName = name,
        ExpectedName = name,
        Status = status,
        WUnitId = wid,
        SimCardNo = sim,
        CustomerId = 11,
        CustomerName = "Child A",
        ParentId = 10,
        ParentName = "Parent",
        RootWUserId = rootUser,
        ExpectedAccountId = expectedAccount,
        WantedGroups = [MainGroup, OwnSubGroup],
        ForbiddenGroups = [SiblingGroup]
    };

    private static WialonUnitSide Wialon(string? name = "Truck 2025-3026", string? uid = "862522030300001", string? phone = "+218925551234",
        bool active = true, long account = 77, params long[] groups) => new()
    {
        Id = 9001,
        Name = name,
        UniqueId = uid,
        Phone = phone,
        IsActive = active,
        AccountId = account,
        GroupIds = new HashSet<long>(groups.Length > 0 ? groups : [500, 501])
    };

    private static UnitsVsWialonRowDto Run(LocalUnitSide? local, WialonUnitSide? wialon, UnitMatch match = UnitMatch.WialonId) =>
        UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Local = local, Wialon = wialon, Match = local is null || wialon is null ? UnitMatch.None : match });

    [Test]
    public void MatchingUnit_IsOk()
    {
        var row = Run(Local(), Wialon());
        row.Issues.Should().BeEmpty();
        row.Status.Should().Be(ReportStatus.OK);
        row.Presence.Should().Be("Both");
    }

    [Test]
    public void LocalActiveUnitMissingOnWialon_IsFix()
    {
        var row = Run(Local(), null);
        row.Issues.Should().Equal(NotOnWialon);
        row.Status.Should().Be(ReportStatus.Fix);
        row.Presence.Should().Be("Local only");
        row.Notes.Should().Contain("Wialon id 9001 stored locally was not found");
    }

    [Test]
    public void WialonUnitWithoutLocalUnit_IsReview()
    {
        var row = UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource
        {
            Wialon = Wialon(), Match = UnitMatch.None, WialonOnlyParent = (10, "Parent")
        });
        row.Issues.Should().Equal(NotLocal);
        row.Status.Should().Be(ReportStatus.Review);
        row.Parent.Should().Be("Parent");
        row.Presence.Should().Be("Wialon only");
    }

    [Test]
    public void WialonOnlyUnitOnAnUnknownAccount_IsGroupedAsUnknown() =>
        UnitsVsWialonAnalyzer.Analyze(new UnitsVsWialonSource { Wialon = Wialon() }).Parent.Should().Be("(unknown account)");

    [Test]
    public void ActiveLocally_DeactivatedOnWialon_IsFix() =>
        Run(Local(), Wialon(active: false)).Issues.Should().Equal(WialonInactive);

    [Test]
    public void InactiveLocally_ActiveOnWialon_IsReview()
    {
        var row = Run(Local(UStatus.Recovered), Wialon());
        row.Issues.Should().Equal(LocalInactive);
        row.Status.Should().Be(ReportStatus.Review);
    }

    [Test]
    public void DifferentUniqueId_IsFix()
    {
        var row = Run(Local(), Wialon(uid: "862522030399999"));
        row.Issues.Should().Equal(SerialNumber);
        row.Notes.Should().Contain("Unique id on Wialon '862522030399999', serial locally '862522030300001'.");
    }

    [Test]
    public void MatchedBySerial_FlagsTheStoredWialonId() =>
        Run(Local(wid: null), Wialon(), UnitMatch.SerialNumber).Issues.Should().Equal(WialonIdLink);

    [Test]
    public void DifferentName_IsReview_ButSpacingIsIgnored()
    {
        Run(Local(), Wialon(name: "  Truck   2025-3026 ")).Issues.Should().BeEmpty();
        var row = Run(Local(), Wialon(name: "Truck 2025-3027"));
        row.Issues.Should().Equal(Name);
        row.Status.Should().Be(ReportStatus.Review);
    }

    [TestCase("+218925551234", false)]
    [TestCase("+218 925 551 234", false)] // spaces are ignored
    [TestCase("925551234", true)]         // missing +218
    [TestCase("+218925551235", true)]
    [TestCase(null, true)]
    public void Phone_MustBePlus218AndTheLocalSim(string? wialonPhone, bool mismatch) =>
        Run(Local(), Wialon(phone: wialonPhone)).Issues.Contains(UnitsVsWialonIssue.Phone).Should().Be(mismatch);

    [Test]
    public void PhoneWithoutPrefix_SaysSo() =>
        Run(Local(), Wialon(phone: "925551234")).Notes.Should().Contain("does not start with +218; expected +218925551234.");

    [Test]
    public void NoLocalSim_ButAPhoneOnWialon_IsAMismatch()
    {
        Run(Local(sim: null), Wialon(phone: null)).Issues.Should().BeEmpty();
        Run(Local(sim: null), Wialon(phone: "+218925551234")).Notes.Should().Contain("but no SIM card locally");
    }

    [Test]
    public void BilledToAnotherAccount_IsFix()
    {
        var row = Run(Local(), Wialon(account: 88));
        row.Issues.Should().Equal(OwnerAccount);
        row.Notes.Should().Contain("Billed to account 88; Parent's account is 77.");
    }

    [Test]
    public void ParentWithoutWialonUser_IsAnOwnerAccountIssue() =>
        Run(Local(expectedAccount: null, rootUser: null), Wialon()).Notes.Should().Contain("Parent has no Wialon user");

    [Test]
    public void MissingFromOwnGroupOrInASiblingGroup_IsFix()
    {
        Run(Local(), Wialon(groups: [500])).Notes.Should().Contain("Not in the group of Child A.");
        var row = Run(Local(), Wialon(groups: [500, 501, 502]));
        row.Issues.Should().Equal(OwnerGroup);
        row.Notes.Should().Contain("In the group of Child B.");
    }

    [Test]
    public void Expected_PrefixesTheLocalSim()
    {
        WialonPhone.Expected("925551234").Should().Be("+218925551234");
        WialonPhone.Expected("  ").Should().BeNull();
        WialonPhone.Expected("0925551234").Should().Be("+218925551234");
        WialonPhone.Expected("218925551234").Should().Be("+218925551234");
        WialonPhone.Expected("+218 925551234").Should().Be("+218925551234");
        WialonPhone.Expected("00218925551234").Should().Be("+218925551234");
    }
}
