#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Features.Tickets.Commands.Execute;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Export;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Queries;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>The Tickets report from database to rows and workbook. Unit 1 (SN-1) belongs to child customer 2 of parent 1.</summary>
public class TicketsReportTests
{
    private static readonly DateOnly Today = new(2026, 12, 30);
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par" },
            new Customer { Id = 2, ParentId = 1, Name = "Child", Account = "Par", UserName = "par.a" },
            new Customer { Id = 5, Name = "Old owner", Account = "Old", UserName = "old" },
            new TrackingUnit { Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2, UStatus = UStatus.InstalledActive },
            new TrackingUnit { Id = 2, SNo = "SN-2", TrackingUnitModelId = 1, UStatus = UStatus.New });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static Ticket Ticket(int id, TicketStatus status, DateOnly tcDate, ServiceTask task = ServiceTask.Check, int unit = 1,
        DateTime? recorded = null, DateOnly? accepted = null, DateOnly? executed = null, string? note = null) => new()
    {
        Id = id, TicketNo = $"202612-{id:000}", ServiceTask = task, TicketStatus = status, TrackingUnitId = unit, Description = "d",
        TcDate = tcDate, TaDate = accepted, TeDate = executed, Note = note, CreatedAt = recorded ?? tcDate.ToDateTime(new TimeOnly(9, 0))
    };

    private static ServiceLog Log(int id, DateOnly date, string description, ServiceTask task = ServiceTask.Check, int customer = 2) => new()
    {
        Id = id, ServiceNo = $"SL-{id}", ServiceTask = task, CustomerId = customer, SerDate = date, Description = description
    };

    private async Task<TicketsReportDto> LoadAsync(GetTicketsReportQuery? query = null)
    {
        await using var context = _db.CreateContext();
        return await TicketsReportLoader.LoadAsync(context, query ?? new GetTicketsReportQuery(), Today, default);
    }

    private static DateOnly Dec(int day) => new(2026, 12, day);

    [TestCase(23, false)] // 7 days
    [TestCase(22, true)]
    public async Task OpenTicket_IsLateAfterSevenDays(int day, bool late)
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Opened, Dec(day)));
        var row = (await LoadAsync()).Rows.Single();
        row.Issues.Contains(TicketIssue.Late).Should().Be(late);
        row.Status.Should().Be(late ? ReportStatus.Fix : ReportStatus.OK);
        row.DaysWaiting.Should().Be(30 - day);
        (row.Parent, row.Customer).Should().Be(("Parent", "Child"));
    }

    [Test]
    public async Task AcceptedTicket_CanBeLate_AndSaysWhenItWasAccepted()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Accepted, Dec(1), accepted: Dec(3)));
        (await LoadAsync()).Rows.Single().Notes.Should().Contain("Created 2026-12-01, accepted 2026-12-03, waiting 29 days.");
    }

    [Test]
    public async Task RejectedTicket_IsReviewWithItsReason()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Rejected, Dec(1), note: "Vehicle away"));
        var row = (await LoadAsync()).Rows.Single();
        row.Issues.Should().Equal(TicketIssue.Rejected);
        row.Notes.Should().Contain("Vehicle away");
        row.DaysWaiting.Should().BeNull();
    }

    [Test]
    public async Task ClosedTicket_FindsItsLogBySerialNumber_AndTakesItsCustomer()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Closed, Dec(10)),
            Log(1, Dec(10), "كشف على الوحدة (SN-11).", customer: 1),   // another unit
            Log(2, Dec(12), "كشف على الوحدة (SN-1).", customer: 5));   // before the unit moved to customer 2
        var row = (await LoadAsync()).Rows.Single();
        (row.ServiceNo, row.Customer, row.Status).Should().Be(("SL-2", "Old owner", ReportStatus.OK));
    }

    [Test]
    public async Task ClosedTicket_FindsItsLogByLinkedUnit_OnlyForTheSameTask()
    {
        var linked = Log(1, Dec(10), "no serial", ServiceTask.Install);
        linked.WialonTasks = [new WialonTask { Id = 1, TrackingUnitId = 1, WialonAPIAction = WialonAPIAction.AddToWialon, Description = "add" }];
        await _db.SeedAsync(linked, Ticket(1, TicketStatus.Closed, Dec(10), ServiceTask.Install), Ticket(2, TicketStatus.Closed, Dec(10), ServiceTask.Recover));

        var report = await LoadAsync();
        report.Rows.Single(r => r.TicketId == 1).ServiceNo.Should().Be("SL-1");
        report.Rows.Single(r => r.TicketId == 2).Issues.Should().Equal(TicketIssue.NoServiceLog);
    }

    [Test]
    public async Task LogFarFromTheTicket_IsNotItsLog_ButIsNamedInTheNote()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Closed, Dec(10)), Log(1, new DateOnly(2026, 6, 1), "(SN-1)"));
        var row = (await LoadAsync()).Rows.Single();
        row.Issues.Should().Equal(TicketIssue.NoServiceLog);
        row.Status.Should().Be(ReportStatus.Review);
        row.Notes.Should().Contain("SL-1 on 2026-06-01");
    }

    [Test]
    public async Task Dates_SurviveClosingOverwritingTcDate()
    {
        await _db.SeedAsync(
            Ticket(1, TicketStatus.Closed, Dec(20), recorded: new DateTime(2026, 12, 16, 8, 0, 0)),                      // TcDate overwritten on closing
            Ticket(2, TicketStatus.Closed, Dec(5), recorded: new DateTime(2026, 12, 19, 8, 0, 0)),                       // entered later with an earlier date
            Ticket(3, TicketStatus.Closed, Dec(18), recorded: new DateTime(2026, 12, 1, 8, 0, 0), executed: Dec(21)));   // TeDate filled: TcDate is right
        var rows = (await LoadAsync()).Rows.ToDictionary(r => r.TicketId);
        (rows[1].CreatedDate, rows[1].ClosedDate, rows[1].DaysToClose).Should().Be((Dec(16), Dec(20), 4));
        (rows[2].CreatedDate, rows[2].ClosedDate).Should().Be((Dec(5), Dec(5)));
        (rows[3].CreatedDate, rows[3].ClosedDate).Should().Be((Dec(18), Dec(21)));
    }

    [Test]
    public async Task MarkAsExecuted_FillsTheExecutionDate_AndKeepsTheOthers()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Accepted, new DateOnly(2026, 1, 5), accepted: new DateOnly(2026, 1, 6)));

        var before = DateOnly.FromDateTime(DateTime.Now);
        var result = await new MarkAsExecutedTicketCommandHandler(_db.Factory.Object)
            .Handle(new MarkAsExecutedTicketCommand { Id = 1 }, default);

        result.Succeeded.Should().BeTrue();
        await using var context = _db.CreateContext();
        var ticket = context.Tickets.Single();
        (ticket.TicketStatus, ticket.TcDate, ticket.TaDate).Should()
            .Be((TicketStatus.Closed, new DateOnly(2026, 1, 5), (DateOnly?)new DateOnly(2026, 1, 6)));
        ticket.TeDate.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateOnly.FromDateTime(DateTime.Now));
    }

    [Test]
    public async Task UnitWithoutCustomer_IsGroupedAsNoCustomer()
    {
        await _db.SeedAsync(Ticket(1, TicketStatus.Opened, Dec(29), unit: 2));
        var row = (await LoadAsync()).Rows.Single();
        (row.Parent, row.Customer, row.ParentId).Should().Be(("(no customer)", "(no customer)", 0));
    }

    [Test]
    public async Task Filters_NarrowTheRows()
    {
        await _db.SeedAsync(
            Ticket(1, TicketStatus.Opened, new DateOnly(2026, 11, 1)),
            Ticket(2, TicketStatus.Opened, Dec(29), ServiceTask.Install, unit: 2),
            Ticket(3, TicketStatus.Rejected, Dec(28)));
        async Task<int[]> Ids(GetTicketsReportQuery q) => (await LoadAsync(q)).Rows.Select(r => r.TicketId).ToArray();

        (await Ids(new())).Should().Equal(2, 3, 1); // newest first
        (await Ids(new() { Period = ReportPeriod.ThisMonth })).Should().Equal(2, 3);
        (await Ids(new() { CustomerId = 1 })).Should().Equal(3, 1); // a parent stands for its children
        (await Ids(new() { CustomerId = 2 })).Should().Equal(3, 1);
        (await Ids(new() { CustomerId = 5 })).Should().BeEmpty();
        (await Ids(new() { ServiceTask = ServiceTask.Install })).Should().Equal(2);
        (await Ids(new() { TicketStatus = TicketStatus.Rejected })).Should().Equal(3);
        (await Ids(new() { Issue = TicketIssue.Late })).Should().Equal(1);
        (await Ids(new() { Status = ReportStatus.OK })).Should().Equal(2);
    }

    [Test]
    public void Catalogue_CoversEveryIssue_AndNamesTheLateLimit()
    {
        TicketIssues.All.Select(i => i.Issue).Should().BeEquivalentTo(Enum.GetValues<TicketIssue>());
        TicketIssues.Get(TicketIssue.Late).Meaning.Should().Contain($"{TicketAnalyzer.LateAfterDays} days");
    }

    [Test]
    public async Task WorkbookFormulasMatchTheReport()
    {
        await _db.SeedAsync(
            Ticket(1, TicketStatus.Opened, new DateOnly(2026, 11, 1)), Ticket(2, TicketStatus.Accepted, Dec(29), ServiceTask.Install, unit: 2, accepted: Dec(29)),
            Ticket(3, TicketStatus.Rejected, Dec(28)), Ticket(4, TicketStatus.Closed, Dec(10)), Log(1, Dec(10), "(SN-1)"));
        var report = await LoadAsync();
        TicketsWorkbook.FileName(report).Should().Be("Tickets-AllDates-2026-12-30.xlsx");
        var generated = new DateTime(2026, 12, 30, 9, 0, 0);

        await ArabicWorkbook.ShouldCalculateLikeEnglish(() => TicketsWorkbook.Build(report, generated));
        using var xl = new XLWorkbook(new MemoryStream(
            await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(TicketsWorkbook.Build(report, generated))));
        xl.Worksheets.Select(w => w.Name).Should().Equal("Summary", "By Parent", "Tickets");

        var summary = xl.Worksheet("Summary");
        double Figure(string label) => summary.Cell(Enumerable.Range(1, 60).First(r => summary.Cell(r, 1).GetString() == label), 3).Value.GetNumber();
        Figure("Tickets").Should().Be(4);
        foreach (var status in Enum.GetValues<TicketStatus>()) Figure(status.ToString()).Should().Be(report.Count(status)).And.Be(1);
        (Figure("Fix"), Figure("Review"), Figure("OK")).Should().Be((report.Fix, report.Review, report.Ok)).And.Be((1, 1, 2));
        Figure("Check").Should().Be(3);
        foreach (var (issue, rows) in report.IssueCounts) Figure(issue.Code).Should().Be(rows, issue.Code);

        var byParent = xl.Worksheet("By Parent");
        byParent.Cell(3, 1).GetString().Should().Be("Parent");
        byParent.Cell(4, 2).Value.GetNumber().Should().Be(4);
    }
}
