#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>
/// An in-memory SQLite database shared by every context it creates, so a handler or service that
/// opens (and disposes) its own context through <see cref="IApplicationDbContextFactory"/> sees the
/// rows a test seeded.
/// </summary>
public sealed class TrdBxTestDb : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private TrdBxTestDb(SqliteConnection connection)
    {
        _connection = connection;
        Factory = new Mock<IApplicationDbContextFactory>();
        Factory.Setup(f => f.CreateAsync(It.IsAny<CancellationToken>()))
            .Returns(() => new ValueTask<IApplicationDbContext>(CreateContext()));
    }

    public Mock<IApplicationDbContextFactory> Factory { get; }

    public static async Task<TrdBxTestDb> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var db = new TrdBxTestDb(connection);
        await using var context = db.CreateContext();
        await context.Database.EnsureCreatedAsync();
        return db;
    }

    public ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);

    /// <summary>Adds the rows in one context and saves them.</summary>
    public async Task SeedAsync(params object[] entities)
    {
        await using var context = CreateContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}

/// <summary>Builders for the billing tests: prices, units and their subscription periods.</summary>
public static class BillingData
{
    /// <summary>Gprs 100 + Host 265 = 365 a year, so the Active package costs exactly 1 a day in 2025.</summary>
    public static CPrice Price(decimal gprs = 100m, decimal host = 265m) => new() { Gprs = gprs, Host = host };

    public static DateOnly D(int year, int month, int day) => new(year, month, day);

    public static TrackingUnit Unit(UStatus status, bool onWialon = false, int id = 1, params Subscription[] periods) => new()
    {
        Id = id,
        SNo = $"SN-{id}",
        UStatus = status,
        IsOnWialon = onWialon,
        Subscriptions = new List<Subscription>(periods)
    };

    public static Subscription Period(
        int id, DateOnly start, DateOnly end, decimal dailyFee,
        SubPackageFees fees = SubPackageFees.FullFees, bool billed = false) => new()
    {
        Id = id,
        SsDate = start,
        SeDate = end,
        DailyFees = dailyFee,
        LastPaidFees = fees,
        ServiceLog = new ServiceLog { IsBilled = billed }
    };
}
