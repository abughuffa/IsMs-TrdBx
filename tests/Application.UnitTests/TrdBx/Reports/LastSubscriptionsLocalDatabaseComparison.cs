#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Queries;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// Runs the Last Subscriptions loader against a real PostgreSQL database and prints the counts, to compare with
/// BLogic/LastSubscriptionReport/build_report.py for the same day. Explicit: never runs in a normal test run.
/// Run with: TRDBX_REPORT_DB="Host=localhost;Database=TrdBxDbase;Username=postgres;Password=..." \
///   dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~LastSubscriptionsLocalDatabaseComparison"
/// </summary>
[Explicit("Needs a local TrdBx PostgreSQL database")]
[Category("LocalDatabase")]
public class LastSubscriptionsLocalDatabaseComparison
{
    [Test]
    public async Task InstalledActive_ThisYear_PrintsCounts()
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

        var today = DateOnly.FromDateTime(DateTime.Today);
        var filter = new GetLastSubscriptionsReportQuery
        {
            UnitStatuses = [UStatus.InstalledActive],
            Period = ReportPeriod.ThisYear,
            Today = today
        };
        var report = await LastSubscriptionsReportLoader.LoadAsync(context, filter, today, default);

        TestContext.Out.WriteLine($"today={report.Today:yyyy-MM-dd} periodEnd={report.PeriodEnd:yyyy-MM-dd}");
        TestContext.Out.WriteLine($"units={report.Units} fix={report.Fix} review={report.Review} ok={report.Ok}");
        TestContext.Out.WriteLine($"expired={report.Expired} due={report.Due} activeBeyond={report.ActiveBeyond} withoutSubscription={report.UnitsWithoutSubscription.Count}");
        foreach (var (issue, units) in report.IssueCounts.Where(x => x.Units > 0))
            TestContext.Out.WriteLine($"{issue.Code}={units}");

        report.Units.Should().BeGreaterThan(0);

        // Optionally save the rendered workbook to inspect it: TRDBX_REPORT_OUT=/path/to/file.xlsx
        var output = Environment.GetEnvironmentVariable("TRDBX_REPORT_OUT");
        if (!string.IsNullOrWhiteSpace(output))
        {
            var workbook = LastSubscriptionsWorkbook.Build(report, DateTime.Now);
            var bytes = await new ReportExcelService(new TestLogger()).RenderAsync(workbook);
            await File.WriteAllBytesAsync(output, bytes);
            TestContext.Out.WriteLine($"saved {output} ({bytes.Length} bytes)");
        }
    }

    private sealed class TestLogger : Microsoft.Extensions.Logging.ILogger<ReportExcelService>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            TestContext.Out.WriteLine($"[{logLevel}] {formatter(state, exception)} {exception?.GetType().Name}: {exception?.Message}");
    }
}
