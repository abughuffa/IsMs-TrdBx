using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;

/// <summary>One report row: a ticket, its unit and service log, and the result of the checks.</summary>
public sealed class TicketRowDto : ICustomerRow
{
    public required int TicketId { get; init; }
    public required string TicketNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required TicketStatus TicketStatus { get; init; }
    public required string Description { get; init; }
    public string? TicketNote { get; init; }
    public required DateOnly CreatedDate { get; init; }
    public DateOnly? AcceptedDate { get; init; }
    public DateOnly? ClosedDate { get; init; }
    /// <summary>Days since creation of an opened or accepted ticket; null for the others.</summary>
    public int? DaysWaiting { get; init; }
    /// <summary>Days from creation to closing; null while the ticket is not closed.</summary>
    public int? DaysToClose { get; init; }

    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public required UStatus UnitStatus { get; init; }
    /// <summary>"(no customer)" is translated on reading: the report is shared by users with different languages.</summary>
    public required string Parent { get => ParentId == 0 ? AppText.Get(field) : field; init; }
    public required int ParentId { get; init; }
    public required string Customer { get => ParentId == 0 ? AppText.Get(field) : field; init; }
    public required int CustomerId { get; init; }
    string ICustomerRow.CustomerName => Customer;
    public string? ServiceNo { get; init; }
    public DateOnly? ServiceDate { get; init; }

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<TicketIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => TicketIssues.Get(i).Code));
}
