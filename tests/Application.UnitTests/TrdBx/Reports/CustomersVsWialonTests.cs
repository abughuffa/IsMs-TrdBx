#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Commands;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis.CustomersVsWialonIssue;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// The Customers vs Wialon report from database and Wialon items to rows, workbook and "update from Wialon".
/// Parent 1 (user 100, account 900, group 1000) has the child 2 (user 200, group 2000).
/// </summary>
public class CustomersVsWialonTests
{
    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;
    private List<WialonItemInfo> _users = null!;
    private List<WialonItemInfo> _accounts = null!;
    private List<WialonItemInfo> _groups = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _users = [Item(100, "ParCo", 900), Item(200, "par.a", 900)];
        _accounts = [Item(900, "ParCo", 900)];
        _groups = [Item(1000, "ParCoGr", 900), Item(2000, "par.aGr", 900)];

        // Strict: anything but these reads (so any write to Wialon) fails the test.
        _wialon = new Mock<IWialonService>(MockBehavior.Strict);
        _wialon.Setup(w => w.ListItemsAsync("user", It.IsAny<CancellationToken>())).ReturnsAsync(() => _users);
        _wialon.Setup(w => w.ListItemsAsync("avl_resource", It.IsAny<CancellationToken>())).ReturnsAsync(() => _accounts);
        _wialon.Setup(w => w.ListItemsAsync("avl_unit_group", It.IsAny<CancellationToken>())).ReturnsAsync(() => _groups);
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static WialonItemInfo Item(long id, string name, long account) => new() { Id = id, Name = name, AccountId = account };

    private static Customer Parent(Action<Customer>? change = null) => With(new Customer
    {
        Id = 1, Name = "Parent", Account = "ParCo", UserName = "ParCo", BillingPlan = BillingPlan.Advanced, WUserId = 100, WUnitGroupId = 1000
    }, change);

    private static Customer Child(Action<Customer>? change = null) => With(new Customer
    {
        Id = 2, ParentId = 1, Name = "Child", Account = "ParCo", UserName = "par.a", BillingPlan = BillingPlan.Advanced, WUserId = 200, WUnitGroupId = 2000
    }, change);

    private static Customer With(Customer customer, Action<Customer>? change)
    {
        change?.Invoke(customer);
        return customer;
    }

    private async Task<CustomersVsWialonReportDto> RunAsync(params Customer[] customers)
    {
        await _db.SeedAsync(customers);
        return await LoadAsync(new GetCustomersVsWialonReportQuery());
    }

    private async Task<CustomersVsWialonReportDto> LoadAsync(CustomersVsWialonReportFilter filter)
    {
        await using var context = _db.CreateContext();
        return await CustomersVsWialonReportLoader.LoadAsync(context, _wialon.Object, filter, new DateTime(2026, 12, 30, 10, 5, 0), default);
    }

    private static CustomersVsWialonRowDto Row(CustomersVsWialonReportDto report, int customerId) => report.Rows.Single(r => r.CustomerId == customerId);

    [Test]
    public async Task MatchingFamily_IsOk_ParentFirst()
    {
        var report = await RunAsync(Parent(), Child());

        report.Rows.Select(r => r.CustomerId).Should().Equal(1, 2);
        report.Rows.Should().OnlyContain(r => r.Status == ReportStatus.OK && r.Presence == "Both" && r.Parent == "Parent");
        report.WialonUsersRead.Should().Be(2);
    }

    [Test]
    public async Task CustomerWithoutUser_IsFix_WithOrWithoutAStoredId()
    {
        _users.RemoveAt(1);
        var report = await RunAsync(Parent(), Child(), Child(c => { c.Id = 3; c.UserName = "par.b"; c.WUserId = null; c.WUnitGroupId = null; }));

        Row(report, 2).Issues.Should().Equal(NotOnWialon);
        Row(report, 2).Status.Should().Be(ReportStatus.Fix);
        Row(report, 2).Notes.Should().Contain("Wialon user id 200 stored locally was not found, nor user name 'par.a'.");
        Row(report, 3).Notes.Should().Contain("No Wialon user id stored locally and user name 'par.b' not found.");
    }

    [Test]
    public async Task WialonOnlyUser_IsPlacedUnderTheParentOfItsAccount()
    {
        _users.AddRange([Item(300, "staff", 900), Item(301, "stranger", 999)]);
        var report = await RunAsync(Parent(), Child());

        var staff = report.Rows.Single(r => r.WialonUserId == 300);
        (staff.Parent, staff.ParentId, staff.Presence, staff.Status).Should().Be(("Parent", 1, "Wialon only", ReportStatus.Review));
        staff.Issues.Should().Equal(NotLocal);
        report.Rows.Single(r => r.WialonUserId == 301).Parent.Should().Be("(unknown account)");
    }

    [Test]
    public async Task UnavailableCustomer_IsListedOnlyWhileItsUserExists()
    {
        var report = await RunAsync(Parent(), Child(c => { c.IsAvailable = false; c.WUnitGroupId = null; }),
            Child(c => { c.Id = 3; c.UserName = ""; c.IsAvailable = false; c.WUserId = null; c.WUnitGroupId = null; }));

        Row(report, 2).Issues.Should().Equal(LocalUnavailable);
        Row(report, 2).CanUpdateFromWialon.Should().BeFalse();
        report.Rows.Should().NotContain(r => r.CustomerId == 3);
    }

    [Test]
    public async Task DifferentUserAndAccountNames_AreReview_ButLetterCaseIsIgnored()
    {
        _users = [Item(100, "parco", 900), Item(200, "par.z", 900)];
        _accounts = [Item(900, "Other", 900)];
        var report = await RunAsync(Parent(), Child());

        Row(report, 1).Issues.Should().Equal(AccountName);
        Row(report, 2).Issues.Should().Equal(CustomersVsWialonIssue.UserName); // the account name is checked on the parent only
        Row(report, 2).Status.Should().Be(ReportStatus.Review);
    }

    [Test]
    public async Task ChildUserAndGroupInAnotherAccount_AreFix()
    {
        _users[1].AccountId = 901;
        _groups[1].AccountId = 901;
        var report = await RunAsync(Parent(), Child());

        Row(report, 2).Issues.Should().Equal(OwnerAccount, GroupAccount);
        Row(report, 2).Notes.Should().Contain("User is in account 901; Parent's account is 900.");
    }

    [Test]
    public async Task ParentWithoutUser_LeavesTheChildAccountUnknown()
    {
        _users.RemoveAt(0);
        var report = await RunAsync(Parent(), Child());

        Row(report, 2).Issues.Should().Equal(OwnerAccount);
        Row(report, 2).Notes.Should().Contain("Parent has no Wialon user, so its account is unknown.");
    }

    [TestCase("ParCoGr", false)]
    [TestCase("ParGr", false)]   // older convention: without the Co / Ac ending
    [TestCase("pargr", false)]
    [TestCase("OtherGr", true)]
    public async Task GroupName_MayFollowEitherConvention(string name, bool mismatch)
    {
        _groups[0].Name = name;
        var report = await RunAsync(Parent());
        Row(report, 1).Issues.Contains(GroupName).Should().Be(mismatch);
    }

    [Test]
    public async Task MissingGroup_IsFix_ButABasicParentNeedsNone()
    {
        _groups.Clear();
        _users.Add(Item(500, "bas", 905));
        _accounts.Add(Item(905, "bas", 905));
        var report = await RunAsync(Parent(), Child(c => c.WUnitGroupId = null),
            new Customer { Id = 5, Name = "Basic", Account = "bas", UserName = "bas", BillingPlan = BillingPlan.Basic, WUserId = 500 });

        Row(report, 1).Notes.Should().Contain("Unit group id 1000 stored locally was not found, nor group 'ParCoGr'.");
        Row(report, 2).Issues.Should().Equal(GroupMissing);
        Row(report, 5).Issues.Should().BeEmpty();
    }

    [Test]
    public async Task AnItemLinkedToOneCustomer_IsNotMatchedByNameToAnother()
    {
        // Customer 3 carries the child's user name, but user 200 and group 2000 are stored on the child.
        var report = await RunAsync(Parent(), Child(), Child(c => { c.Id = 3; c.Name = "Copy"; c.WUserId = null; c.WUnitGroupId = null; }));

        Row(report, 2).Issues.Should().BeEmpty();
        Row(report, 3).Issues.Should().Equal(NotOnWialon);
    }

    [Test]
    public async Task Filters_NarrowTheRows()
    {
        _users.Add(Item(301, "stranger", 999));
        await RunAsync(Parent(), Child(c => c.UserName = "old"));

        (await LoadAsync(new GetCustomersVsWialonReportQuery { ParentCustomerId = 1 })).Customers.Should().Be(2);
        (await LoadAsync(new GetCustomersVsWialonReportQuery { Presence = "Wialon only" })).Customers.Should().Be(1);
        (await LoadAsync(new GetCustomersVsWialonReportQuery { Status = ReportStatus.OK })).Customers.Should().Be(1);
        (await LoadAsync(new GetCustomersVsWialonReportQuery { Issue = CustomersVsWialonIssue.UserName })).Rows.Single().CustomerId.Should().Be(2);
    }

    [Test]
    public async Task Update_StoresUserNameAndIds_AndClearsTheIssues()
    {
        _users[1].Name = " par.new ";
        _users.Add(Item(400, "par.c", 900));
        _groups.Add(Item(4000, "par.cGr", 900));
        await _db.SeedAsync(Parent(), Child(), // child: user name differs
            Child(c => { c.Id = 3; c.Name = "By name"; c.UserName = "par.c"; c.WUserId = null; c.WUnitGroupId = null; }),
            Child(c => { c.Id = 4; c.Name = "Gone"; c.UserName = "par.d"; c.WUserId = 777; c.WUnitGroupId = 7777; }));
        Row(await LoadAsync(new GetCustomersVsWialonReportQuery()), 3).Issues.Should().Equal(WialonIdLink);

        var handler = new UpdateCustomersFromWialonCommandHandler(_db.Factory.Object, _wialon.Object);
        var result = await handler.Handle(new UpdateCustomersFromWialonCommand { CustomerIds = [1, 2, 3, 4, 99] }, default);

        result.Succeeded.Should().BeTrue();
        (result.Data!.Updated, result.Data.Unchanged).Should().Be((2, 1));
        result.Data.Failures.Should().BeEquivalentTo(["Gone: not found on Wialon.", "Customer 99 was not found."]);

        await using var context = _db.CreateContext();
        var customers = await context.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id);
        customers[2].UserName.Should().Be("par.new");
        (customers[3].WUserId, customers[3].WUnitGroupId).Should().Be((400, 4000));
        (customers[4].WUserId, customers[4].WUnitGroupId).Should().Be((777, 7777)); // ids are never cleared
        Row(await LoadAsync(new GetCustomersVsWialonReportQuery()), 3).Issues.Should().BeEmpty();
    }

    [Test]
    public async Task Update_WithoutAGroupOnWialon_KeepsTheStoredGroupId()
    {
        _groups.RemoveAt(1);
        _users[1].Name = "par.new";
        await _db.SeedAsync(Parent(), Child());

        await new UpdateCustomersFromWialonCommandHandler(_db.Factory.Object, _wialon.Object)
            .Handle(new UpdateCustomersFromWialonCommand { CustomerIds = [2] }, default);

        await using var context = _db.CreateContext();
        (await context.Customers.AsNoTracking().SingleAsync(c => c.Id == 2)).WUnitGroupId.Should().Be(2000);
    }

    private async Task<Result<ClearCustomerWialonIdsResult>> ClearAsync(params int[] ids) =>
        await new ClearCustomerWialonIdsCommandHandler(_db.Factory.Object, _wialon.Object)
            .Handle(new ClearCustomerWialonIdsCommand { CustomerIds = ids }, default);

    [Test]
    public async Task ClearIds_EmptiesOnlyLocalOnlyCustomers()
    {
        var report = await RunAsync(Parent(), Child(),
            Child(c => { c.Id = 3; c.Name = "Gone"; c.UserName = "par.d"; c.WUserId = 777; c.WUnitGroupId = 7777; }),
            Child(c => { c.Id = 4; c.Name = "Never"; c.UserName = "par.e"; c.WUserId = null; c.WUnitGroupId = null; }));
        report.Rows.Where(r => r.CanClearWialonIds).Select(r => r.CustomerId).Should().Equal(3);

        var result = await ClearAsync(2, 3, 4, 99);

        (result.Data!.Cleared, result.Data.Unchanged).Should().Be((1, 1));
        result.Data.Failures.Should().BeEquivalentTo(["Child: has a user on Wialon, so its ids were kept.", "Customer 99 was not found."]);
        await using var context = _db.CreateContext();
        var customers = await context.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id);
        (customers[3].WUserId, customers[3].WUnitGroupId).Should().Be(((int?)null, (int?)null));
        (customers[2].WUserId, customers[2].WUnitGroupId).Should().Be((200, 2000));
        Row(await LoadAsync(new GetCustomersVsWialonReportQuery()), 3).CanClearWialonIds.Should().BeFalse();
    }

    [Test]
    public async Task ClearIds_WhenWialonReturnsTooFewUsers_ClearsNothing()
    {
        _users.Clear();
        await _db.SeedAsync(Parent(), Child());

        var result = await ClearAsync(1, 2);

        result.Succeeded.Should().BeFalse();
        await using var context = _db.CreateContext();
        (await context.Customers.AsNoTracking().CountAsync(c => c.WUserId != null && c.WUnitGroupId != null)).Should().Be(2);
    }

    [Test]
    public void IssueCodes_DoNotContainEachOther()
    {
        // The workbook counts "*CODE*" in the issue list.
        var codes = CustomersVsWialonIssues.All.Select(i => i.Code).ToList();
        codes.Should().OnlyContain(c => codes.Count(other => other.Contains(c)) == 1);
        CustomersVsWialonIssues.All.Select(i => i.Issue).Should().BeEquivalentTo(Enum.GetValues<CustomersVsWialonIssue>());
    }

    [Test]
    public async Task WorkbookFormulasMatchTheReport()
    {
        _users.Add(Item(301, "stranger", 999));
        var report = await RunAsync(Parent(), Child(c => c.UserName = "old"),
            Child(c => { c.Id = 3; c.Name = "Gone"; c.UserName = "par.d"; c.WUserId = null; c.WUnitGroupId = null; }));
        CustomersVsWialonWorkbook.FileName(report).Should().Be("CustomersVsWialon-2026-12-30-1005.xlsx");

        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => CustomersVsWialonWorkbook.Build(report));
        var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(CustomersVsWialonWorkbook.Build(report));
        using var xl = new XLWorkbook(new MemoryStream(bytes));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Customers");

        var summary = xl.Worksheet("Summary");
        double Figure(string label)
        {
            var row = Enumerable.Range(1, 80).First(r => summary.Cell(r, 1).GetString() == label);
            summary.Cell(row, 3).HasFormula.Should().BeTrue();
            return summary.Cell(row, 3).Value.GetNumber();
        }
        Figure("Customers").Should().Be(report.Customers).And.Be(4);
        Figure("On both").Should().Be(report.OnBoth).And.Be(2);
        Figure("Local only").Should().Be(report.LocalOnly).And.Be(1);
        Figure("Wialon only").Should().Be(report.WialonOnly).And.Be(1);
        Figure("Fix").Should().Be(report.Fix);
        Figure("Review").Should().Be(report.Review);
        Figure("OK").Should().Be(report.Ok);
        foreach (var (issue, rows) in report.IssueCounts) Figure(issue.Code).Should().Be(rows, issue.Code);
    }
}
