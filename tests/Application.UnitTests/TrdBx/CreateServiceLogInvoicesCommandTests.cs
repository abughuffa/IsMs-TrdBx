#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.Specification;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Create;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.CreateForServiceLogs;
using CleanArchitecture.Blazor.Application.Features.Invoices.Helper;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Specifications;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>Invoicing chosen service logs: one invoice per invoice type, all to one customer, all or nothing.</summary>
public class CreateServiceLogInvoicesCommandTests
{
    private static readonly DateOnly ServiceDate = new(2026, 1, 10);
    private static readonly DateOnly InvoiceDate = new(2026, 1, 20);

    private TrdBxTestDb _db = null!;
    private Mock<ISubscriptionServices> _services = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _services = new Mock<ISubscriptionServices>();
        _services.Setup(s => s.GetSerialNumberAsync(It.IsAny<IApplicationDbContext>(), SerialFor.Invoice, It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("202601-007");
        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Parent", Account = "P", UserName = "p", BillingPlan = BillingPlan.Advanced, IsTaxable = true },
            new Customer { Id = 2, ParentId = 1, Name = "ChildA", Account = "P", UserName = "a", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 3, ParentId = 1, Name = "ChildB", Account = "P", UserName = "b", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 4, Name = "Other", Account = "O", UserName = "o", BillingPlan = BillingPlan.Basic },
            new TrackingUnit { Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2 });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static ServiceLog Log(int id, ServiceTask task, int customerId = 2, decimal amount = 100m, DateOnly? date = null,
        bool deserved = true, bool billed = false) => new()
    {
        Id = id, ServiceNo = $"SL-{id}", ServiceTask = task, CustomerId = customerId, Amount = amount, Description = $"log {id}",
        SerDate = date ?? ServiceDate, IsDeserved = deserved, IsBilled = billed
    };

    private ValueTask<Result<CreateServiceLogInvoicesResult>> InvoiceAsync(
        int customerId, int[] ids, DateOnly? date = null, decimal tax = 1m, decimal discount = 0m, bool ignoreTaxes = false) =>
        new CreateServiceLogInvoicesCommandHandler(_db.Factory.Object, new MapsterObjectMapper(new TypeAdapterConfig()), _services.Object)
            .Handle(new CreateServiceLogInvoicesCommand
            {
                Ids = ids, CustomerId = customerId, InvoiceDate = date ?? InvoiceDate, TaxRate = tax, DiscountRate = discount, IgnoreTaxes = ignoreTaxes
            }, CancellationToken.None);

    private async Task<List<Invoice>> InvoicesAsync()
    {
        await using var context = _db.CreateContext();
        return await context.Invoices.AsNoTracking().Include(i => i.InvoiceItemGroups).ThenInclude(g => g.InvoiceItems)
            .OrderBy(i => i.InvoiceNo).ToListAsync();
    }

    private async Task ShouldBeRefusedAsync(Result<CreateServiceLogInvoicesResult> result, string reason)
    {
        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain(reason);
        (await InvoicesAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task MixedTasks_GiveOneInvoicePerType_WithFollowingNumbers()
    {
        await _db.SeedAsync(
            Log(1, ServiceTask.Install), Log(2, ServiceTask.RenewUnitSub), Log(3, ServiceTask.Transfer, customerId: 3),
            Log(4, ServiceTask.RecoverSimCard), Log(5, ServiceTask.Install)); // 5 is not requested

        var result = await InvoiceAsync(1, [1, 2, 3, 4, 4]);

        result.Succeeded.Should().BeTrue();
        result.Data!.InvoiceNos.Should().Equal("202601-007", "202601-008", "202601-009");
        var invoices = await InvoicesAsync();
        invoices.Select(i => i.InvoiceType).Should().Equal(InvoiceType.Support, InvoiceType.Install, InvoiceType.Renew);
        invoices.Select(i => string.Join(",", i.InvoiceItemGroups.OrderBy(g => g.SerialIndex).Select(g => g.ServiceLogId))).Should().Equal("3,4", "1", "2");
        invoices.Should().OnlyContain(i => i.CustomerId == 1 && i.DisplayCusName == "Parent" && i.IsTaxable && i.IStatus == IStatus.Draft
                                           && i.InvoiceDate == InvoiceDate && i.DueDate == InvoiceDate.AddDays(30));
        await using var context = _db.CreateContext();
        (await context.ServiceLogs.Where(l => l.IsBilled).Select(l => l.Id).ToListAsync()).Should().BeEquivalentTo([1, 2, 3, 4]);
    }

    [TestCase(false, "9.45", "198.45")]
    [TestCase(true, "0", "189")]
    public async Task Totals_IncludeSubscriptions_Discount_AndTax(bool ignoreTaxes, string tax, string grandTotal)
    {
        var log = Log(1, ServiceTask.RenewUnitSub);
        log.Subscriptions = [new Subscription { TrackingUnitId = 1, SsDate = new(2026, 1, 1), SeDate = new(2026, 1, 11), DailyFees = 11m, Description = "sub" }];
        await _db.SeedAsync(log);

        (await InvoiceAsync(2, [1], tax: 5m, discount: 10m, ignoreTaxes: ignoreTaxes)).Succeeded.Should().BeTrue();

        var invoice = (await InvoicesAsync()).Single();
        invoice.Total.Should().Be(210m);
        invoice.DiscountAmount.Should().Be(21m);
        invoice.TaxableAmount.Should().Be(189m);
        invoice.TaxAmount.Should().Be(decimal.Parse(tax, CultureInfo.InvariantCulture));
        invoice.GrandTotal.Should().Be(decimal.Parse(grandTotal, CultureInfo.InvariantCulture));
        invoice.IsTaxIgnored.Should().Be(ignoreTaxes);
        invoice.DisplayCusName.Should().Be("Parent-ChildA");
        invoice.InvoiceItemGroups.Single().InvoiceItems.Single().Amount.Should().Be(110m);
    }

    [Test]
    public async Task InvoiceDate_MayBeTheLatestServiceDate_ButNotBefore()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Check), Log(2, ServiceTask.Check, date: ServiceDate.AddDays(3)));

        await ShouldBeRefusedAsync(await InvoiceAsync(2, [1, 2], ServiceDate.AddDays(2)), "2026-01-13");
        (await InvoiceAsync(2, [1, 2], ServiceDate.AddDays(3))).Succeeded.Should().BeTrue();
    }

    [Test]
    public async Task LogsOfAnotherCustomer_RefuseTheWholeRequest()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Check), Log(2, ServiceTask.Check, customerId: 3), Log(3, ServiceTask.Check, customerId: 4));

        await ShouldBeRefusedAsync(await InvoiceAsync(1, [1, 2, 3]), "SL-3"); // another parent
        await ShouldBeRefusedAsync(await InvoiceAsync(2, [1, 2]), "SL-2"); // a sibling
    }

    [Test]
    public async Task LogsThatCannotBeInvoiced_RefuseTheWholeRequest()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Check), Log(2, ServiceTask.Check, deserved: false), Log(3, ServiceTask.SyncUnit));

        await ShouldBeRefusedAsync(await InvoiceAsync(2, [1, 2]), "SL-2");
        await ShouldBeRefusedAsync(await InvoiceAsync(2, [1, 3]), "SL-3");
        await ShouldBeRefusedAsync(await InvoiceAsync(2, [1, 99]), "#99");
        await ShouldBeRefusedAsync(await InvoiceAsync(99, [1]), "99");
    }

    [Test]
    public async Task AnInvoicedLog_IsNotInvoicedAgain()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Check));
        (await InvoiceAsync(2, [1])).Succeeded.Should().BeTrue();

        var again = await InvoiceAsync(2, [1]);

        again.Succeeded.Should().BeFalse();
        again.ErrorMessage.Should().Contain("SL-1");
        (await InvoicesAsync()).Should().ContainSingle();
    }

    [Test]
    public async Task ABilledLogWithoutAnInvoice_CanBeInvoiced()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Check, billed: true));

        (await InvoiceAsync(2, [1])).Succeeded.Should().BeTrue();
    }

    /// <summary>The mapping must match what the Create Invoice dialog picks up for each type.</summary>
    [Test]
    public void TypeOf_MatchesTheUnBilledSpecifications()
    {
        var specifications = new Dictionary<InvoiceType, ISpecification<ServiceLog>>
        {
            [InvoiceType.Check] = new UnBilledCheckInvoiceByCustomerChildSpecification(2),
            [InvoiceType.Install] = new UnBilledPaymentInvoiceByCustomerChildSpecification(2),
            [InvoiceType.Replace] = new UnBilledReplaceInvoiceByCustomerChildSpecification(2),
            [InvoiceType.Renew] = new UnBilledRenewInvoiceByCustomerChildSpecification(2),
            [InvoiceType.Subscription] = new UnBilledSubscriptionInvoiceByCustomerChildSpecification(2),
            [InvoiceType.Support] = new UnBilledSupportInvoiceByCustomerChildSpecification(2)
        };
        foreach (var task in Enum.GetValues<ServiceTask>())
        {
            var types = specifications.Where(s => s.Value.IsSatisfiedBy(Log(1, task))).Select(s => (InvoiceType?)s.Key).ToList();
            types.Should().HaveCountLessThanOrEqualTo(1);
            InvoiceLogic.TypeOf(task).Should().Be(types.SingleOrDefault(), "task {0}", task);
        }
    }

    [Test]
    public async Task CreateInvoiceCommand_StillCreatesTheSameInvoice()
    {
        await _db.SeedAsync(Log(1, ServiceTask.Install), Log(2, ServiceTask.Install, customerId: 3), Log(3, ServiceTask.Check));

        var result = await new CreateInvoiceCommandHandler(_db.Factory.Object, new MapsterObjectMapper(new TypeAdapterConfig()), _services.Object)
            .Handle(new CreateInvoiceCommand { CustomerId = 1, InvoiceType = InvoiceType.Install, InvoiceDate = InvoiceDate, TaxRate = 1m, DiscountRate = 10m }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var invoice = (await InvoicesAsync()).Single();
        invoice.Description.Should().Be("فاتورة سداد وحدات تتبع");
        (invoice.Total, invoice.DiscountAmount, invoice.TaxAmount, invoice.GrandTotal).Should().Be((200m, 20m, 1.8m, 181.8m));
    }

    [Test]
    public void Validator_RefusesFutureDates_BadRates_AndNoIds()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        static IEnumerable<string> Errors(CreateServiceLogInvoicesCommand c) =>
            new CreateServiceLogInvoicesCommandValidator().Validate(c).Errors.Select(e => e.PropertyName);

        Errors(new() { Ids = [1], CustomerId = 1, InvoiceDate = today }).Should().BeEmpty();
        Errors(new() { Ids = [], CustomerId = 0, InvoiceDate = today.AddDays(1), TaxRate = 101, DiscountRate = -1 })
            .Should().BeEquivalentTo("Ids", "CustomerId", "InvoiceDate", "TaxRate", "DiscountRate");
    }
}
