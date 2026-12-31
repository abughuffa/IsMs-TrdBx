#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Queries;
using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>The customer filter shared by the reports.</summary>
public class CustomerFilterTests
{
    private sealed record Row(int ParentId, string Parent, int CustomerId, string CustomerName) : ICustomerRow;

    private static readonly Row Child = new(1, "Parent", 2, "Child");
    private static readonly Row Sibling = new(1, "Parent", 3, "Sibling");
    private static readonly Row Single = new(4, "Single", 4, "Single");

    [Test]
    public void Options_ListParentsAndNameChildrenWithTheirParent() =>
        CustomerFilter.Options([Child, Sibling, Single, Child]).Should().BeEquivalentTo(new Dictionary<int, string>
        {
            [1] = "Parent", [2] = "Parent - Child", [3] = "Parent - Sibling", [4] = "Single"
        });

    [TestCase(null, 3)]
    [TestCase(1, 2)] // the parent covers its children
    [TestCase(2, 1)]
    [TestCase(4, 1)]
    public void Matches_ParentCoversItsChildren(int? selected, int expected) =>
        new[] { Child, Sibling, Single }.Count(r => CustomerFilter.Matches(selected, r)).Should().Be(expected);

    [Test]
    public async Task Invoices_UseTheCustomersOwnName_NotThePrintedOne()
    {
        await using var db = await TrdBxTestDb.CreateAsync();
        await db.SeedAsync(
            new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par" },
            new Customer { Id = 2, ParentId = 1, Name = "Child", Account = "Par", UserName = "par.a" },
            new Invoice { Id = 1, InvoiceNo = "INV-1", CustomerId = 2, DisplayCusName = "Parent-Child" });
        await using var context = db.CreateContext();

        var report = await InvoicesReportLoader.LoadAsync(context, new GetInvoicesReportQuery { CustomerId = 2 }, new(2026, 12, 30), default);

        report.Rows.Single().Customer.Should().Be("Parent-Child");
        CustomerFilter.Options(report.Rows)[2].Should().Be("Parent - Child");
    }
}
