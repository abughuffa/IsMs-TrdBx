#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Delete;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>Deleting several invoices: those whose status allows it go, the others stay.</summary>
public class DeleteInvoiceCommandTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(new Customer { Id = 1, Name = "Customer", Account = "Cus", UserName = "cus" });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private Task SeedInvoiceAsync(int id, IStatus status, bool taxable = false) => _db.SeedAsync(
        new ServiceLog { Id = id, ServiceNo = $"S-{id}", CustomerId = 1, Description = "log", IsBilled = true },
        new Invoice
        {
            Id = id, InvoiceNo = $"INV-{id}", CustomerId = 1, IStatus = status, IsTaxable = taxable,
            InvoiceItemGroups = [new InvoiceItemGroup { Id = id, ServiceLogId = id }]
        });

    private async Task<Result<int>> DeleteAsync(params int[] ids) =>
        await new DeleteInvoiceCommandHandler(_db.Factory.Object).Handle(new DeleteInvoiceCommand(ids), CancellationToken.None);

    [Test]
    public async Task Deletes_the_allowed_invoices_and_names_the_kept_ones()
    {
        await SeedInvoiceAsync(1, IStatus.Draft);
        await SeedInvoiceAsync(2, IStatus.Paid);
        await SeedInvoiceAsync(3, IStatus.Billed);
        await SeedInvoiceAsync(4, IStatus.Draft); // not requested

        var result = await DeleteAsync(1, 2, 3);

        result.Succeeded.Should().BeTrue();
        result.ErrorMessage.Should().Contain("INV-2").And.NotContain("INV-1").And.NotContain("INV-3");
        await using var context = _db.CreateContext();
        (await context.Invoices.Select(i => i.Id).ToListAsync()).Should().BeEquivalentTo([2, 4]);
        (await context.InvoiceItemGroups.Select(g => g.InvoiceId).ToListAsync()).Should().BeEquivalentTo([2, 4]);
        (await context.ServiceLogs.Where(s => s.IsBilled).Select(s => s.Id).ToListAsync()).Should().BeEquivalentTo([2, 4]);
    }

    [TestCase(IStatus.Draft, false, true)]
    [TestCase(IStatus.Draft, true, true)]
    [TestCase(IStatus.SentToTax, false, false)]
    [TestCase(IStatus.Ready, false, true)]
    [TestCase(IStatus.Ready, true, false)]
    [TestCase(IStatus.Billed, false, true)]
    [TestCase(IStatus.Billed, true, false)]
    [TestCase(IStatus.Canceled, false, true)]
    [TestCase(IStatus.Canceled, true, false)]
    [TestCase(IStatus.PartaillyPaid, false, false)]
    [TestCase(IStatus.Paid, false, false)]
    public async Task Status_and_tax_decide_whether_an_invoice_can_be_deleted(IStatus status, bool taxable, bool deleted)
    {
        await SeedInvoiceAsync(1, status, taxable);

        (await DeleteAsync(1)).Succeeded.Should().Be(deleted);

        await using var context = _db.CreateContext();
        (await context.Invoices.AnyAsync()).Should().Be(!deleted);
    }

    [Test]
    public async Task Unknown_ids_fail() => (await DeleteAsync(99)).Succeeded.Should().BeFalse();
}
