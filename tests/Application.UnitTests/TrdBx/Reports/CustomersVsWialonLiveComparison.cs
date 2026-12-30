#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// Runs the Customers vs Wialon report against the local PostgreSQL database and LIVE Wialon (read-only searches).
/// Explicit: never runs in a normal test run. Needs TRDBX_REPORT_DB; reads the Wialon settings the way the app does
/// (src/Server.UI appsettings, Development settings and user secrets). Set TRDBX_REPORT_OUT_DIR to save the workbook.
/// </summary>
[Explicit("Needs a local TrdBx database and live Wialon access")]
[Category("LocalDatabase")]
public class CustomersVsWialonLiveComparison
{
    [Test]
    public async Task PrintsCounts()
    {
        var connectionString = Environment.GetEnvironmentVariable("TRDBX_REPORT_DB");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        var uiDir = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../src/Server.UI"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(uiDir, "appsettings.json"), optional: false)
            .AddJsonFile(Path.Combine(uiDir, "appsettings.Development.json"), optional: true)
            .AddUserSecrets("8118d19e-a6db-4446-bdb6-fa62b17f843d")
            .AddEnvironmentVariables()
            .Build();
        var wialonConfig = configuration.GetSection("Wialon").Get<WialonSessionConfig>() ?? new WialonSessionConfig();
        using var wialon = new WialonService(new HttpClient(), Options.Create(wialonConfig), NullLogger<WialonService>.Instance);

        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var context = new ApplicationDbContext(options);

        var report = await CustomersVsWialonReportLoader.LoadAsync(context, wialon, new GetCustomersVsWialonReportQuery(), DateTime.Now, default);

        TestContext.Out.WriteLine($"wialonUsersRead={report.WialonUsersRead} rows={report.Customers} both={report.OnBoth} localOnly={report.LocalOnly} wialonOnly={report.WialonOnly}");
        TestContext.Out.WriteLine($"fix={report.Fix} review={report.Review} ok={report.Ok}");
        foreach (var (issue, rows) in report.IssueCounts.Where(x => x.Rows > 0))
            TestContext.Out.WriteLine($"{issue.Code}={rows}");
        foreach (var group in report.Rows.SelectMany(r => r.Issues.Select(i => (Issue: i, Row: r))).GroupBy(x => x.Issue))
            foreach (var (_, row) in group.Take(3))
                TestContext.Out.WriteLine($"  e.g. {group.Key}: {row.Customer ?? row.WialonUserName} — {row.Notes}");

        report.WialonUsersRead.Should().BeGreaterThan(0);

        var dir = Environment.GetEnvironmentVariable("TRDBX_REPORT_OUT_DIR");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(CustomersVsWialonWorkbook.Build(report));
            var path = Path.Combine(dir, CustomersVsWialonWorkbook.FileName(report));
            await File.WriteAllBytesAsync(path, bytes);
            TestContext.Out.WriteLine($"saved {path}");
        }
    }
}
