#nullable enable
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.Customers.Commands.Update;
using CleanArchitecture.Blazor.Application.Features.Customers.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>One command updates a parent customer (and its children's shared values) or a child customer.</summary>
public class UpdateCustomerCommandTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            Customer(1, null, "AccA", BillingPlan.Advanced),
            Customer(2, null, "AccB", BillingPlan.Advanced, taxable: true),
            Customer(3, null, "AccC", BillingPlan.Basic),
            Customer(4, 1, "AccA", BillingPlan.Advanced));
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static Customer Customer(int id, int? parentId, string account, BillingPlan plan, bool taxable = false) => new()
    {
        Id = id, ParentId = parentId, Name = $"C{id}", UserName = $"c{id}", Account = account,
        BillingPlan = plan, IsTaxable = taxable, WUserId = 100 + id
    };

    private async Task<Customer> LoadAsync(int id)
    {
        await using var context = _db.CreateContext();
        return await context.Customers.SingleAsync(c => c.Id == id);
    }

    private async Task<Result<int>> UpdateAsync(UpdateCustomerCommand command) =>
        await new UpdateCustomerCommandHandler(_db.Factory.Object).Handle(command, CancellationToken.None);

    [Test]
    public async Task Parent_update_gives_the_new_values_to_its_children()
    {
        var result = await UpdateAsync(new() { Id = 1, Name = "New", UserName = "c1", Account = "NewAcc", IsTaxable = true, IsRenewable = true });

        result.Succeeded.Should().BeTrue();
        var parent = await LoadAsync(1);
        parent.Name.Should().Be("New");
        parent.BillingPlan.Should().Be(BillingPlan.Advanced);
        parent.WUserId.Should().Be(101);
        var child = await LoadAsync(4);
        child.Name.Should().Be("C4");
        child.Account.Should().Be("NewAcc");
        child.IsTaxable.Should().BeTrue();
        child.IsRenewable.Should().BeTrue();
    }

    [Test]
    public async Task Child_moved_to_another_parent_takes_its_values()
    {
        var result = await UpdateAsync(new() { Id = 4, ParentId = 2, Name = "C4", UserName = "c4", Account = "ignored" });

        result.Succeeded.Should().BeTrue();
        var child = await LoadAsync(4);
        child.ParentId.Should().Be(2);
        child.Account.Should().Be("AccB");
        child.IsTaxable.Should().BeTrue();
    }

    [TestCase(1, 2, TestName = "Parent_cannot_become_a_child")]
    [TestCase(4, null, TestName = "Child_cannot_become_a_parent")]
    [TestCase(4, 3, TestName = "Basic_customer_cannot_be_the_parent")]
    [TestCase(4, 4, TestName = "Child_cannot_be_its_own_parent")]
    [TestCase(9, null, TestName = "Unknown_customer_fails")]
    public async Task Refused(int id, int? parentId)
    {
        var result = await UpdateAsync(new() { Id = id, ParentId = parentId, Name = "Changed", UserName = "x", Account = "x" });

        result.Succeeded.Should().BeFalse();
        await using var context = _db.CreateContext();
        (await context.Customers.AnyAsync(c => c.Name == "Changed")).Should().BeFalse();
    }

    [Test]
    public void Command_mapped_from_the_dto_keeps_the_parent()
    {
        var mapper = new MapsterObjectMapper(MapsterConfiguration.Create());

        mapper.Map<UpdateCustomerCommand>(new CustomerDto { Id = 1 }).ParentId.Should().BeNull();
        mapper.Map<UpdateCustomerCommand>(new CustomerDto { Id = 4, ParentId = 1, BillingPlan = BillingPlan.Advanced })
            .Should().BeEquivalentTo(new { ParentId = 1, BillingPlan = BillingPlan.Advanced });
    }

    [Test]
    public void Account_is_required_only_for_a_parent()
    {
        var validator = new UpdateCustomerCommandValidator();

        validator.Validate(new UpdateCustomerCommand { Id = 1, Name = "A" }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateCustomerCommand { Id = 4, ParentId = 1, Name = "A" }).IsValid.Should().BeTrue();
    }

    [Test]
    public void Contact_details_must_fit_their_columns()
    {
        var command = new UpdateCustomerCommand
        {
            Id = 4, ParentId = 1, Name = "A", Mobile1 = new string('1', 51), Mobile2 = new string('1', 51), Email = new string('e', 101)
        };

        new UpdateCustomerCommandValidator().Validate(command).Errors.Should().HaveCount(3);
    }
}
