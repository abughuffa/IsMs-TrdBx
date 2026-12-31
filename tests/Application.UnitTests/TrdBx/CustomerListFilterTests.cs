#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.Invoices.Queries.Pagination;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Queries.Pagination;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Queries.Pagination;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>
/// The customer filter of the Invoices, Service Logs and Tracking Units pages. Record n belongs to customer n:
/// 1 is the parent of 2 and 3, and 4 is a Basic customer on its own.
/// </summary>
public class CustomerListFilterTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            new Customer { Id = 1, Name = "Parent", Account = "P", UserName = "p", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 2, ParentId = 1, Name = "Child", Account = "P", UserName = "p.a", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 3, ParentId = 1, Name = "Sibling", Account = "P", UserName = "p.b", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 4, Name = "Basic", Account = "B", UserName = "b", BillingPlan = BillingPlan.Basic });
        await _db.SeedAsync(new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" });
        foreach (var id in new[] { 1, 2, 3, 4 })
            await _db.SeedAsync(
                new ServiceLog { Id = id, ServiceNo = $"S-{id}", CustomerId = id, Description = "log" },
                new Invoice { Id = id, InvoiceNo = $"INV-{id}", CustomerId = id },
                new TrackingUnit { Id = id, SNo = $"SN-{id}", TrackingUnitModelId = 1, CustomerId = id });
        await _db.SeedAsync(new TrackingUnit { Id = 5, SNo = "SN-5", TrackingUnitModelId = 1 }); // in stock, no customer
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static readonly object[] Cases =
    [
        new object?[] { null, new[] { 1, 2, 3, 4 } },
        new object?[] { 1, new[] { 1, 2, 3 } },
        new object?[] { 2, new[] { 2 } },
        new object?[] { 4, new[] { 4 } }
    ];

    [TestCaseSource(nameof(Cases))]
    public async Task Invoices(int? customerId, int[] expected)
    {
        var page = await new InvoicesWithPaginationQueryHandler(MapsterConfiguration.Create(), _db.Factory.Object)
            .Handle(new InvoicesWithPaginationQuery { CustomerId = customerId }, CancellationToken.None);

        page.Items.Select(i => i.Id).Should().BeEquivalentTo(expected);
        page.TotalItems.Should().Be(expected.Length);
    }

    [TestCaseSource(nameof(Cases))]
    public async Task ServiceLogs(int? customerId, int[] expected)
    {
        var page = await new ServiceLogsWithPaginationQueryHandler(MapsterConfiguration.Create(), _db.Factory.Object)
            .Handle(new ServiceLogsWithPaginationQuery { CustomerId = customerId }, CancellationToken.None);

        page.Items.Select(l => l.Id).Should().BeEquivalentTo(expected);
        page.TotalItems.Should().Be(expected.Length);
    }

    [TestCaseSource(nameof(Cases))]
    public async Task TrackingUnits(int? customerId, int[] expected)
    {
        // Without a filter the unit with no customer is listed too.
        if (customerId is null) expected = [.. expected, 5];

        var page = await new TrackingUnitsWithPaginationQueryHandler(MapsterConfiguration.Create(), _db.Factory.Object)
            .Handle(new TrackingUnitsWithPaginationQuery { CustomerId = customerId }, CancellationToken.None);

        page.Items.Select(u => u.Id).Should().BeEquivalentTo(expected);
        page.TotalItems.Should().Be(expected.Length);
    }
}
