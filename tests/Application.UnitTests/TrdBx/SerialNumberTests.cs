#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>TicketNo, ServiceNo, InvoiceNo and TrackedAssetNo: the next number and its uniqueness.</summary>
public class SerialNumberTests
{
    private static readonly DateOnly December = new(2026, 12, 28);
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(new Customer { Id = 1, Name = "Customer", Account = "Cus", UserName = "cus" });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static ServiceLog Log(string no) => new() { ServiceNo = no, CustomerId = 1, SerDate = December, Description = no };

    private async Task<string> NextServiceNoAsync()
    {
        await using var context = _db.CreateContext();
        return await new SubscriptionServices().GetSerialNumberAsync(context, SerialFor.ServiceLog, December);
    }

    [TestCase("202612-001")]
    [TestCase("202612-058", "202612-0056", "202612-057")]
    [TestCase("202612-126", "202612-125", "202612-99-20581", "202612-99-21141")]
    [TestCase("202612-1001", "202612-999", "202612-1000")]
    [TestCase("202612-001", "202611-018", "100-19413")]
    public async Task Next_number_follows_the_highest_sequence_of_the_month(string expected, params string[] existing)
    {
        await _db.SeedAsync(existing.Select(Log).ToArray<object>());

        (await NextServiceNoAsync()).Should().Be(expected);
    }

    [TestCase("202612-057", "202612-058")]
    [TestCase("202612-999", "202612-1000")]
    public void After_adds_one(string serial, string expected) => SerialNumbers.After(serial).Should().Be(expected);

    [Test]
    public async Task Numbers_taken_by_someone_else_before_saving_are_replaced()
    {
        await using var mine = _db.CreateContext();
        mine.ServiceLogs.AddRange(Log("202612-001"), Log("202612-002"));
        await _db.SeedAsync(Log("202612-001"));

        await mine.SaveChangesAsync();

        await using var context = _db.CreateContext();
        (await context.ServiceLogs.Select(l => l.ServiceNo).ToListAsync())
            .Should().BeEquivalentTo("202612-001", "202612-002", "202612-003");
    }

    [Test]
    public async Task A_number_repeated_in_one_save_is_rejected()
    {
        await using var context = _db.CreateContext();
        context.ServiceLogs.AddRange(Log("202612-001"), Log("202612-001"));

        await FluentActions.Awaiting(() => context.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task Every_number_column_is_unique()
    {
        await using var context = _db.CreateContext();
        foreach (var (type, column) in new[]
                 {
                     (typeof(Ticket), nameof(Ticket.TicketNo)), (typeof(ServiceLog), nameof(ServiceLog.ServiceNo)),
                     (typeof(Invoice), nameof(Invoice.InvoiceNo)), (typeof(TrackedAsset), nameof(TrackedAsset.TrackedAssetNo))
                 })
        {
            var entity = context.Model.FindEntityType(type)!;
            entity.FindIndex(entity.FindProperty(column)!)!.IsUnique.Should().BeTrue(column);
        }
    }
}
