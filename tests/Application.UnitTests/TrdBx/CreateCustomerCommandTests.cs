#nullable enable
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Features.Customers.Commands.Create;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>One command creates a parent customer (no parent chosen) or a child customer.</summary>
public class CreateCustomerCommandTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(new Customer
        {
            Id = 1, Name = "Parent", Account = "ParentAcc", UserName = "parent",
            BillingPlan = BillingPlan.Advanced, IsTaxable = true, IsRenewable = true
        });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private async Task<Customer> CreateAsync(CreateCustomerCommand command)
    {
        (await new CreateCustomerCommandValidator().ValidateAsync(command)).IsValid.Should().BeTrue();

        var wialon = new Mock<IWialonCustomerProvisioner>();
        wialon.Setup(w => w.ProvisionAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var handler = new CreateCustomerCommandHandler(
            new MapsterObjectMapper(MapsterConfiguration.Create()), _db.Factory.Object, wialon.Object);

        var result = await handler.Handle(command, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await using var context = _db.CreateContext();
        return await context.Customers.SingleAsync(c => c.Id == result.Data);
    }

    [Test]
    public async Task Without_a_parent_creates_a_parent_customer()
    {
        var customer = await CreateAsync(new CreateCustomerCommand { Name = "New", Account = "NewAcc", UserName = "new" });

        customer.ParentId.Should().BeNull();
        customer.Account.Should().Be("NewAcc");
    }

    [Test]
    public async Task With_a_parent_creates_a_child_with_the_parents_account()
    {
        var customer = await CreateAsync(new CreateCustomerCommand { ParentId = 1, Name = "Child", UserName = "child" });

        customer.ParentId.Should().Be(1);
        customer.Account.Should().Be("ParentAcc");
        customer.IsTaxable.Should().BeTrue();
        customer.IsRenewable.Should().BeTrue();
    }

    [Test]
    public async Task Account_is_required_only_without_a_parent()
    {
        var result = await new CreateCustomerCommandValidator()
            .ValidateAsync(new CreateCustomerCommand { Name = "New", UserName = "new" });

        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateCustomerCommand.Account));
    }

    [Test]
    public void Contact_details_must_fit_their_columns()
    {
        var command = new CreateCustomerCommand
        {
            ParentId = 1, Name = "A", Mobile1 = new string('1', 51), Mobile2 = new string('1', 51), Email = new string('e', 101)
        };

        new CreateCustomerCommandValidator().Validate(command).Errors.Should().HaveCount(3);
    }
}
