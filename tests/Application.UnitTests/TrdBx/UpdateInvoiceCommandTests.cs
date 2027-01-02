#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Update;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Mapster;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>Changing the customer name printed on an invoice: drafts only, and nothing else changes.</summary>
public class UpdateInvoiceCommandTests
{
    [TestCase(IStatus.Draft, true)]
    [TestCase(IStatus.SentToTax, false)]
    [TestCase(IStatus.Billed, false)]
    public async Task ChangesTheNameOfADraftOnly(IStatus status, bool allowed)
    {
        await using var db = await TrdBxTestDb.CreateAsync();
        await db.SeedAsync(
            new Customer { Id = 1, Name = "Customer", Account = "C", UserName = "c", BillingPlan = BillingPlan.Basic },
            new Invoice
            {
                Id = 1, InvoiceNo = "INV-1", CustomerId = 1, DisplayCusName = "Old", Description = "text", GrandTotal = 25m,
                InvoiceDate = new DateOnly(2026, 1, 1), DueDate = new DateOnly(2026, 1, 8), IStatus = status
            });

        var result = await new UpdateInvoiceCommandHandler(new MapsterObjectMapper(new TypeAdapterConfig()), db.Factory.Object)
            .Handle(new UpdateInvoiceCommand { Id = 1, DisplayCusName = "New" }, CancellationToken.None);

        result.Succeeded.Should().Be(allowed);
        await using var context = db.CreateContext();
        var invoice = await context.Invoices.SingleAsync();
        invoice.DisplayCusName.Should().Be(allowed ? "New" : "Old");
        invoice.Should().BeEquivalentTo(new { InvoiceNo = "INV-1", CustomerId = 1, Description = "text", GrandTotal = 25m, IStatus = status });
    }

    [TestCase("", false)]
    [TestCase("  ", false)]
    [TestCase("Name", true)]
    public void TheNameIsRequired(string name, bool valid) =>
        new UpdateInvoiceCommandValidator().Validate(new UpdateInvoiceCommand { Id = 1, DisplayCusName = name }).IsValid.Should().Be(valid);
}
