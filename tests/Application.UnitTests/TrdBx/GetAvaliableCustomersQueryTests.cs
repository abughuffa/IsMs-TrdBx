#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.Customers.Queries.GetAvaliable;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Mapster;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>The customer list with the Advanced parents (invoices) and without them (filters).</summary>
public class GetAvaliableCustomersQueryTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            new Customer { Id = 1, Name = "Basic", Account = "A1", UserName = "u1", BillingPlan = BillingPlan.Basic },
            new Customer { Id = 2, Name = "Parent", Account = "A2", UserName = "u2", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 3, ParentId = 2, Name = "Child", Account = "A3", UserName = "u3", BillingPlan = BillingPlan.Advanced },
            new Customer { Id = 4, Name = "Closed", Account = "A4", UserName = "u4", BillingPlan = BillingPlan.Advanced, IsAvailable = false });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    [TestCase(true, new[] { 1, 2, 3 })]
    [TestCase(false, new[] { 1, 3 })]
    public async Task Lists_the_advanced_parents_only_when_asked(bool withAdvParents, int[] expected)
    {
        var handler = new GetAvaliableCustomersQueryHandler(new TypeAdapterConfig(), _db.Factory.Object);

        var customers = await handler.Handle(
            new GetAvaliableCustomersQuery { WithAdvParents = withAdvParents }, CancellationToken.None);

        customers.Select(c => c.Id).Should().BeEquivalentTo(expected);
    }

    [Test]
    public async Task Children_are_shown_with_their_parent()
    {
        var handler = new GetAvaliableCustomersQueryHandler(MapsterConfiguration.Create(), _db.Factory.Object);

        var customers = await handler.Handle(new GetAvaliableCustomersQuery { WithAdvParents = true }, CancellationToken.None);

        customers.Select(c => c.ParentChild).Should().BeEquivalentTo("Basic", "Parent", "Parent - Child");
    }

    [Test]
    public void The_two_lists_are_cached_apart() =>
        new GetAvaliableCustomersQuery { WithAdvParents = true }.CacheKey
            .Should().NotBe(new GetAvaliableCustomersQuery { WithAdvParents = false }.CacheKey);
}
