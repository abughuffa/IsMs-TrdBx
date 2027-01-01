#nullable enable
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Delete;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>Deleting an invoice line or group that no longer exists, e.g. already removed in another tab.</summary>
public class DeleteInvoiceItemCommandTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp() => _db = await TrdBxTestDb.CreateAsync();

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    [Test]
    public async Task Missing_item_gives_the_not_found_message()
    {
        var result = await new DeleteInvoiceItemCommandHandler(_db.Factory.Object)
            .Handle(new DeleteInvoiceItemCommand(99), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("Faild to delete Item with id: [99].");
    }

    [Test]
    public async Task Missing_group_gives_the_not_found_message()
    {
        var result = await new DeleteInvoiceItemGroupCommandHandler(_db.Factory.Object)
            .Handle(new DeleteInvoiceItemGroupCommand(99), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("Item group with ID 99 not found.");
    }
}
