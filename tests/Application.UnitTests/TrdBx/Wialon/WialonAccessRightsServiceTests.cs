#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using H = CleanArchitecture.Blazor.Domain.Enums.WialonAccessHolder;
using T = CleanArchitecture.Blazor.Domain.Enums.WialonAccessTarget;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Wialon;

/// <summary>
/// WialonAccessRightsService against an in-memory database and a mocked Wialon API.
/// Family: parent 1 (Wialon user 100, group 1000), children 2 (user 200, group 2000) and
/// 3 (user 300, group 3000). Account 50, shared reports resource 60.
/// </summary>
public class WialonAccessRightsServiceTests
{
    private const long AccountId = 50, SharedResourceId = 60;

    // One distinct mask per rule, so every Wialon call shows which rule it came from.
    private static readonly Dictionary<(H, T), long> AdvancedMasks = new()
    {
        [(H.ParentUser, T.Account)] = 0x11,
        [(H.ParentUser, T.SharedReportsResource)] = 0x12,
        [(H.ParentUser, T.SubUsers)] = 0x13,
        [(H.ParentUser, T.AllUnitGroups)] = 0x14,
        [(H.ParentUser, T.Units)] = 0x15,
        [(H.ChildUser, T.Account)] = 0x21,
        [(H.ChildUser, T.SharedReportsResource)] = 0x22,
        [(H.ChildUser, T.OwnUnitGroup)] = 0x23,
        [(H.ChildUser, T.Units)] = 0x24,
    };

    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;
    private List<(long User, long Item, long Mask)> _granted = null!;
    private WialonAccessRightsService _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _granted = [];

        _wialon = new Mock<IWialonService>();
        _wialon.SetupGet(w => w.SharedReportsResourceName).Returns("Shared");
        _wialon.Setup(w => w.GetUserAccountIdAsync(100, It.IsAny<CancellationToken>())).ReturnsAsync(AccountId);
        _wialon.Setup(w => w.FindItemByNameAsync("avl_resource", "Shared", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonItemInfo { Id = SharedResourceId, Name = "Shared" });
        _wialon.Setup(w => w.GetItemAccessorsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<long, long>());
        _wialon.Setup(w => w.SetItemAccessAsync(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .Callback((long user, long item, long mask, CancellationToken _) => _granted.Add((user, item, mask)))
            .Returns(Task.CompletedTask);

        _sut = new WialonAccessRightsService(_db.Factory.Object, _wialon.Object, NullLogger<WialonAccessRightsService>.Instance);

        await _db.SeedAsync(
            new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par", BillingPlan = BillingPlan.Advanced, WUserId = 100, WUnitGroupId = 1000 },
            new Customer { Id = 2, ParentId = 1, Name = "ChildA", Account = "Par.A", UserName = "par.a", BillingPlan = BillingPlan.Advanced, WUserId = 200, WUnitGroupId = 2000 },
            new Customer { Id = 3, ParentId = 1, Name = "ChildB", Account = "Par.B", UserName = "par.b", BillingPlan = BillingPlan.Advanced, WUserId = 300, WUnitGroupId = 3000 },
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private async Task SeedAdvancedRulesAsync(Func<(H, T), long?>? maskOf = null)
    {
        var entities = new List<object>();
        foreach (var ((holder, target), mask) in AdvancedMasks)
        {
            var preset = new WialonAccessPreset
            {
                Name = $"{holder}-{target}",
                ItemKind = WialonAccess.KindOf(target),
                AccessMask = maskOf is null ? mask : maskOf((holder, target))
            };
            entities.Add(new WialonAccessRule { BillingPlan = BillingPlan.Advanced, Holder = holder, Target = target, Preset = preset });
        }
        await _db.SeedAsync(entities.ToArray());
    }

    private static TrackingUnit OnWialonUnit(int id, int customerId, long wUnitId) => new()
    {
        Id = id, SNo = $"SN-{id}", TrackingUnitModelId = 1, CustomerId = customerId,
        UStatus = UStatus.InstalledActive, IsOnWialon = true, WUnitId = (int)wUnitId
    };

    private void UnitAccessors(long wUnitId, Dictionary<long, long> accessors) =>
        _wialon.Setup(w => w.GetItemAccessorsAsync(wUnitId, It.IsAny<CancellationToken>())).ReturnsAsync(accessors);

    // =====================================================================
    //  Presets and rules
    // =====================================================================

    [TestCase("")]
    [TestCase("   ")]
    public async Task SavePreset_NeedsAName(string name)
    {
        var result = await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = name, ItemKind = WialonItemKind.Unit });

        result.Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task SavePreset_RejectsANegativeMask()
    {
        var result = await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = "X", AccessMask = -1 });

        result.Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task SavePreset_CreatesATrimmedPreset()
    {
        var result = await _sut.SavePresetAsync(new WialonAccessPresetDto
        {
            Name = "  Read only ", ItemKind = WialonItemKind.Unit, AccessMask = 0x1, Description = "  "
        });

        result.Succeeded.Should().BeTrue();
        await using var check = _db.CreateContext();
        var saved = await check.WialonAccessPresets.SingleAsync(p => p.Id == result.Data);
        saved.Name.Should().Be("Read only");
        saved.AccessMask.Should().Be(0x1);
        saved.Description.Should().BeNull();
    }

    [Test]
    public async Task SavePreset_NameIsUniquePerItemKind()
    {
        (await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = "Full", ItemKind = WialonItemKind.Unit })).Succeeded.Should().BeTrue();

        (await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = "Full", ItemKind = WialonItemKind.Unit })).Succeeded.Should().BeFalse();
        (await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = "Full", ItemKind = WialonItemKind.User })).Succeeded.Should().BeTrue();
    }

    [Test]
    public async Task SavePreset_KindCannotChange_WhileRulesUseIt()
    {
        await SeedAdvancedRulesAsync();
        var setup = await _sut.GetSetupAsync();
        var used = setup.Presets.First(p => p.UsedByRules > 0);

        var result = await _sut.SavePresetAsync(new WialonAccessPresetDto
        {
            Id = used.Id, Name = used.Name, ItemKind = WialonItemKind.Route, AccessMask = used.AccessMask
        });

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("used by rules");
    }

    [Test]
    public async Task DeletePreset_RefusesAPresetUsedByRules_AndDeletesAnUnusedOne()
    {
        await SeedAdvancedRulesAsync();
        var used = (await _sut.GetSetupAsync()).Presets.First();
        var unused = await _sut.SavePresetAsync(new WialonAccessPresetDto { Name = "Spare", ItemKind = WialonItemKind.Route });

        (await _sut.DeletePresetAsync(used.Id)).Succeeded.Should().BeFalse();
        (await _sut.DeletePresetAsync(unused.Data)).Succeeded.Should().BeTrue();
        (await _sut.DeletePresetAsync(unused.Data)).Succeeded.Should().BeFalse("it is gone");
    }

    [Test]
    public async Task SetRulePreset_NeedsAPresetOfTheRulesItemKind()
    {
        await SeedAdvancedRulesAsync();
        var setup = await _sut.GetSetupAsync();
        var unitRule = setup.Rules.Single(r => r.Holder == H.ParentUser && r.Target == T.Units);
        var userPreset = setup.Presets.First(p => p.ItemKind == WialonItemKind.User);
        var unitPreset = setup.Presets.First(p => p.ItemKind == WialonItemKind.Unit);

        (await _sut.SetRulePresetAsync(unitRule.Id, userPreset.Id)).Succeeded.Should().BeFalse();
        (await _sut.SetRulePresetAsync(unitRule.Id, unitPreset.Id)).Succeeded.Should().BeTrue();
        (await _sut.SetRulePresetAsync(unitRule.Id, null)).Succeeded.Should().BeTrue();
        (await _sut.SetRulePresetAsync(unitRule.Id, 9999)).Succeeded.Should().BeFalse();
        (await _sut.SetRulePresetAsync(9999, null)).Succeeded.Should().BeFalse();

        (await _sut.GetSetupAsync()).Rules.Single(r => r.Id == unitRule.Id).PresetId.Should().BeNull();
    }

    [Test]
    public async Task GetSetup_ReturnsRulesWithTheirItemKind_AndPresetUsage()
    {
        await SeedAdvancedRulesAsync();

        var setup = await _sut.GetSetupAsync();

        setup.SharedReportsResourceName.Should().Be("Shared");
        setup.Rules.Should().HaveCount(AdvancedMasks.Count);
        setup.Rules.Should().OnlyContain(r => r.ItemKind == WialonAccess.KindOf(r.Target));
        setup.Presets.Should().OnlyContain(p => p.UsedByRules == 1);
    }

    // =====================================================================
    //  Import from Wialon
    // =====================================================================

    [Test]
    public async Task ImportMask_NeedsBothNames() =>
        (await _sut.ImportMaskAsync(WialonItemKind.Unit, "", "car")).Succeeded.Should().BeFalse();

    [Test]
    public async Task ImportMask_ReadsTheUsersMaskOnTheItem()
    {
        _wialon.Setup(w => w.FindItemByNameAsync("user", "par.a", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonItemInfo { Id = 200 });
        _wialon.Setup(w => w.FindItemByNameAsync("avl_unit", "car", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonItemInfo { Id = 9001 });
        UnitAccessors(9001, new() { [200] = 0x1F });

        var result = await _sut.ImportMaskAsync(WialonItemKind.Unit, " par.a ", "car");

        result.Succeeded.Should().BeTrue();
        result.Data.Should().Be(0x1F);
    }

    [Test]
    public async Task ImportMask_UserWithoutAnEntry_HasNoAccess()
    {
        _wialon.Setup(w => w.FindItemByNameAsync(It.IsAny<string>(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonItemInfo { Id = 5 });

        var result = await _sut.ImportMaskAsync(WialonItemKind.Unit, "u", "i");

        result.Succeeded.Should().BeTrue();
        result.Data.Should().Be(0);
    }

    [Test]
    public async Task ImportMask_UnknownUser_Fails()
    {
        var result = await _sut.ImportMaskAsync(WialonItemKind.Unit, "nobody", "car");

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("nobody");
    }

    [Test]
    public async Task ImportMask_WialonError_IsAFailureNotAnException()
    {
        _wialon.Setup(w => w.FindItemByNameAsync(It.IsAny<string>(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("error 7"));

        var result = await _sut.ImportMaskAsync(WialonItemKind.Unit, "u", "i");

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("error 7");
    }

    // =====================================================================
    //  Applying the rules
    // =====================================================================

    [Test]
    public async Task ApplyFamily_UnknownCustomer_Fails() =>
        (await _sut.ApplyCustomerFamilyAsync(42)).Succeeded.Should().BeFalse();

    [Test]
    public async Task ApplyFamily_ParentNotOnWialon_Fails()
    {
        await _db.SeedAsync(new Customer { Id = 10, Name = "Offline", Account = "Off", UserName = "off", BillingPlan = BillingPlan.Advanced });

        var result = await _sut.ApplyCustomerFamilyAsync(10);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("WUserId");
    }

    [Test]
    public async Task ApplyFamily_WithoutRules_DoesNothing()
    {
        var result = await _sut.ApplyCustomerFamilyAsync(1);

        result.Succeeded.Should().BeTrue();
        _granted.Should().BeEmpty();
    }

    [Test]
    public async Task ApplyFamily_GrantsEveryRuleToTheWholeFamily()
    {
        await SeedAdvancedRulesAsync();
        await _db.SeedAsync(
            OnWialonUnit(1, customerId: 2, wUnitId: 9001),
            OnWialonUnit(2, customerId: 1, wUnitId: 9002),
            new TrackingUnit { Id = 3, SNo = "SN-3", TrackingUnitModelId = 1, CustomerId = 3, UStatus = UStatus.InstalledInactive });
        UnitAccessors(9001, new() { [100] = 0x15, [300] = 0x24 });

        // Started from a child: the whole family of its parent is applied.
        var result = await _sut.ApplyCustomerFamilyAsync(2);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _granted.Should().BeEquivalentTo(new List<(long, long, long)>
        {
            // Parent user
            (100, AccountId, 0x11), (100, SharedResourceId, 0x12),
            (100, 200, 0x13), (100, 300, 0x13),
            (100, 1000, 0x14), (100, 2000, 0x14), (100, 3000, 0x14),
            // Child users
            (200, AccountId, 0x21), (200, SharedResourceId, 0x22), (200, 2000, 0x23),
            (300, AccountId, 0x21), (300, SharedResourceId, 0x22), (300, 3000, 0x23),
            // Child A's unit: parent and owner get it, child B loses it
            (100, 9001, 0x15), (200, 9001, 0x24), (300, 9001, 0),
            // Parent's own unit
            (100, 9002, 0x15),
        });
    }

    [Test]
    public async Task ApplyFamily_SkipsRulesWhosePresetHasNoMask()
    {
        await SeedAdvancedRulesAsync(rule => rule.Item1 == H.ParentUser ? null : AdvancedMasks[rule]);

        var result = await _sut.ApplyCustomerFamilyAsync(1);

        result.Succeeded.Should().BeTrue();
        _granted.Should().NotBeEmpty().And.OnlyContain(g => g.User == 200 || g.User == 300);
    }

    [Test]
    public async Task ApplyFamily_OtherPlansRulesDoNotApply()
    {
        await SeedAdvancedRulesAsync();
        await _db.SeedAsync(new Customer { Id = 20, Name = "Basic", Account = "Bas", UserName = "bas", BillingPlan = BillingPlan.Basic, WUserId = 900 });

        (await _sut.ApplyCustomerFamilyAsync(20)).Succeeded.Should().BeTrue();
        _granted.Should().BeEmpty();
    }

    [Test]
    public async Task ApplyFamily_WialonErrors_AreCollected_AndTheRestStillRuns()
    {
        await SeedAdvancedRulesAsync();
        _wialon.Setup(w => w.SetItemAccessAsync(100, AccountId, It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("error 7"));

        var result = await _sut.ApplyCustomerFamilyAsync(1);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("error 7");
        _granted.Should().Contain((200, AccountId, 0x21));
    }

    [Test]
    public async Task ApplyUnit_DoesNotRevokeASiblingThatHasNoAccess()
    {
        await SeedAdvancedRulesAsync();
        await _db.SeedAsync(OnWialonUnit(1, customerId: 2, wUnitId: 9001));
        UnitAccessors(9001, new() { [300] = 0 });

        await using var context = _db.CreateContext();
        var unit = await context.TrackingUnits.Include(u => u.Customer).ThenInclude(c => c!.Parent).SingleAsync();

        var errors = await _sut.ApplyUnitAsync(context, unit, 9001);

        errors.Should().BeEmpty();
        _granted.Should().BeEquivalentTo(new List<(long, long, long)> { (100, 9001, 0x15), (200, 9001, 0x24) });
    }

    [Test]
    public async Task ApplyUnit_WithoutAChildUnitsRule_LeavesSiblingsAlone()
    {
        await SeedAdvancedRulesAsync(rule => rule == (H.ChildUser, T.Units) ? null : AdvancedMasks[rule]);
        await _db.SeedAsync(OnWialonUnit(1, customerId: 2, wUnitId: 9001));
        UnitAccessors(9001, new() { [300] = 0x24 });

        await using var context = _db.CreateContext();
        var unit = await context.TrackingUnits.Include(u => u.Customer).ThenInclude(c => c!.Parent).SingleAsync();

        await _sut.ApplyUnitAsync(context, unit, 9001);

        _granted.Should().BeEquivalentTo(new List<(long, long, long)> { (100, 9001, 0x15) });
        _wialon.Verify(w => w.GetItemAccessorsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ApplyUnit_ReturnsWialonErrorsInsteadOfThrowing()
    {
        await SeedAdvancedRulesAsync();
        await _db.SeedAsync(OnWialonUnit(1, customerId: 2, wUnitId: 9001));
        _wialon.Setup(w => w.SetItemAccessAsync(It.IsAny<long>(), 9001, It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("error 7"));

        await using var context = _db.CreateContext();
        var unit = await context.TrackingUnits.Include(u => u.Customer).ThenInclude(c => c!.Parent).SingleAsync();

        var errors = await _sut.ApplyUnitAsync(context, unit, 9001);

        errors.Should().HaveCount(2).And.OnlyContain(e => e.Contains("error 7"));
    }

    [Test]
    public async Task ApplyUnit_UnitWithoutCustomer_DoesNothing()
    {
        await SeedAdvancedRulesAsync();
        await using var context = _db.CreateContext();

        var errors = await _sut.ApplyUnitAsync(context, new TrackingUnit { Id = 5 }, 9001);

        errors.Should().BeEmpty();
        _granted.Should().BeEmpty();
    }
}
