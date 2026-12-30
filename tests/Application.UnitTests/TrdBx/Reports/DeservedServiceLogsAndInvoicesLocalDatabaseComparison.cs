#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Queries;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Queries;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Queries;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Queries;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// Runs the Deserved Service Logs and Invoices loaders against a real PostgreSQL database and prints the counts.
/// Explicit: never runs in a normal test run. Run with TRDBX_REPORT_DB set (see LastSubscriptionsLocalDatabaseComparison);
/// set TRDBX_REPORT_OUT_DIR to also save both workbooks there.
/// </summary>
[Explicit("Needs a local TrdBx PostgreSQL database")]
[Category("LocalDatabase")]
public class DeservedServiceLogsAndInvoicesLocalDatabaseComparison
{
    private static ApplicationDbContext? CreateContext()
    {
        var connectionString = Environment.GetEnvironmentVariable("TRDBX_REPORT_DB");
        if (string.IsNullOrWhiteSpace(connectionString)) return null;
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task SaveAsync(Application.Common.Models.Reports.ReportWorkbook workbook, string fileName)
    {
        var dir = Environment.GetEnvironmentVariable("TRDBX_REPORT_OUT_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(workbook);
        var path = Path.Combine(dir, fileName);
        await File.WriteAllBytesAsync(path, bytes);
        TestContext.Out.WriteLine($"saved {path}");
    }

    [Test]
    public async Task DeservedServiceLogs_AllDates_PrintsCounts()
    {
        await using var context = CreateContext();
        if (context is null) Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var report = await DeservedServiceLogsReportLoader.LoadAsync(context!, new GetDeservedServiceLogsReportQuery(), today, default);

        TestContext.Out.WriteLine($"logs={report.Logs} amount={report.Amount} invoiced={report.InvoicedAmount} paid={report.PaidAmount}");
        TestContext.Out.WriteLine($"notInvoiced={report.NotInvoiced} notInvoicedAmount={report.NotInvoicedAmount} fix={report.Fix} review={report.Review} ok={report.Ok}");
        foreach (var (issue, rows) in report.IssueCounts.Where(x => x.Rows > 0))
            TestContext.Out.WriteLine($"{issue.Code}={rows}");
        foreach (var row in report.Rows.Where(r => r.Issues.Count > 0))
            TestContext.Out.WriteLine($"  {row.ServiceNo} {row.IssueCodes}: {row.Notes}");

        report.Logs.Should().BeGreaterThan(0);
        await SaveAsync(DeservedServiceLogsWorkbook.Build(report, DateTime.Now), DeservedServiceLogsWorkbook.FileName(report));
    }

    [Test]
    public async Task Invoices_AllDates_PrintsCounts()
    {
        await using var context = CreateContext();
        if (context is null) Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var report = await InvoicesReportLoader.LoadAsync(context!, new GetInvoicesReportQuery(), today, default);

        TestContext.Out.WriteLine($"invoices={report.Invoices} grand={report.GrandTotal} paid={report.PaidAmount} outstanding={report.Outstanding}");
        TestContext.Out.WriteLine($"overdue={report.Overdue} overdueAmount={report.OverdueAmount} fix={report.Fix} review={report.Review} ok={report.Ok}");
        foreach (var (issue, rows) in report.IssueCounts.Where(x => x.Rows > 0))
            TestContext.Out.WriteLine($"{issue.Code}={rows}");
        foreach (var row in report.Rows.Where(r => r.Issues.Count > 0))
            TestContext.Out.WriteLine($"  {row.InvoiceNo} {row.IssueCodes}: {row.Notes}");

        report.Invoices.Should().BeGreaterThan(0);
        await SaveAsync(InvoicesWorkbook.Build(report, DateTime.Now), InvoicesWorkbook.FileName(report));
    }

    [Test]
    public async Task SimCardsExpiry_PrintsCounts()
    {
        await using var context = CreateContext();
        if (context is null) Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var report = await SimCardsExpiryReportLoader.LoadAsync(context!, new GetSimCardsExpiryReportQuery(), today, default);

        TestContext.Out.WriteLine($"units={report.Units} expired={report.Expired} expiringSoon={report.ExpiringSoon} valid={report.Valid} noExpiry={report.NoExpiryDate} noSim={report.NoSimCard} rechargeable={report.Rechargeable} days={report.Days.Count}");
        foreach (var row in report.Rows.Where(r => r.Status != Application.TrdBx.Features.Reports.Common.ReportStatus.OK && r.State != Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs.SimExpiryState.ExpiringSoon))
            TestContext.Out.WriteLine($"  {row.SNo} {row.SimCardNo} {row.IssueCodes}: {row.Notes}");

        report.Units.Should().BeGreaterThan(0);
        await SaveAsync(SimCardsExpiryWorkbook.Build(report, DateTime.Now), SimCardsExpiryWorkbook.FileName(report));
    }

    [Test]
    public async Task Tickets_AllDates_PrintsCounts()
    {
        await using var context = CreateContext();
        if (context is null) Assert.Ignore("Set TRDBX_REPORT_DB to a PostgreSQL connection string.");

        var report = await TicketsReportLoader.LoadAsync(context!, new GetTicketsReportQuery(), DateOnly.FromDateTime(DateTime.Today), default);

        TestContext.Out.WriteLine($"tickets={report.Tickets} fix={report.Fix} review={report.Review} ok={report.Ok} withLog={report.Rows.Count(r => r.ServiceNo is not null)}");
        foreach (var (issue, rows) in report.IssueCounts.Where(x => x.Rows > 0))
            TestContext.Out.WriteLine($"{issue.Code}={rows}");
        foreach (var row in report.Rows.Where(r => r.Issues.Count > 0))
            TestContext.Out.WriteLine($"  {row.TicketNo} {row.ServiceTask} {row.IssueCodes}: {row.Notes}");

        report.Tickets.Should().BeGreaterThan(0);
        await SaveAsync(TicketsWorkbook.Build(report, DateTime.Now), TicketsWorkbook.FileName(report));
    }
}
