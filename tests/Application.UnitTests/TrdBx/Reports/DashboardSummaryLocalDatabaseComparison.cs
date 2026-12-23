#nullable enable
using System;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Dashboard.Queries;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// Runs the dashboard summary against a real PostgreSQL database and prints it. Explicit: never runs in a normal test run.
/// Run with: TRDBX_REPORT_DB="Host=localhost;Database=TrdBxDbase;Username=postgres;Password=..." \
///   dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~DashboardSummaryLocalDatabaseComparison"
/// </summary>
[Explicit("Needs a local TrdBx PostgreSQL database")]
[Category("LocalDatabase")]
public class DashboardSummaryLocalDatabaseComparison
{
    [Test]
    public async Task Summary_PrintsCounts()
    {
        var connectionString = Environment.GetEnvironmentVariable("TRDBX_REPORT_DB");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var context = new ApplicationDbContext(options);

        var s = await DashboardSummaryLoader.LoadAsync(context, DateOnly.FromDateTime(DateTime.Today), default);

        TestContext.Out.WriteLine($"today={s.Today:yyyy-MM-dd} accounts={s.Accounts} subCustomers={s.SubCustomers}");
        TestContext.Out.WriteLine($"units={s.TrackingUnits} active={s.ActiveUnits}");
        foreach (var row in s.UnitsByStatus)
            TestContext.Out.WriteLine($"  {row.Status}={row.Units}");
        TestContext.Out.WriteLine($"sims={s.SimCards} expired={s.SimCardsExpired} expiringSoon={s.SimCardsExpiringSoon}");
        TestContext.Out.WriteLine($"openTickets={s.OpenTickets} pendingWialonTasks={s.PendingWialonTasks}");
        TestContext.Out.WriteLine($"unbilledLogs={s.UnbilledServiceLogs} unbilledAmount={s.UnbilledAmount} logsThisMonth={s.ServiceLogsThisMonth}");
        TestContext.Out.WriteLine($"openInvoices={s.OpenInvoices} outstanding={s.Outstanding} overdue={s.OverdueInvoices} overdueAmount={s.OverdueAmount}");
        TestContext.Out.WriteLine($"invoicesThisMonth={s.InvoicesThisMonth} invoicedThisMonth={s.InvoicedThisMonth}");

        s.TrackingUnits.Should().BeGreaterThan(0);
    }
}
