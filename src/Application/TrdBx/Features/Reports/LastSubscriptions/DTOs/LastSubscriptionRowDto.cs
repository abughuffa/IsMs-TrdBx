using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;

public enum SubState
{
    Expired = 0,
    Due = 1,
    ActiveBeyond = 2
}

/// <summary>One report row: a unit, its last subscription, and the result of the checks.</summary>
public sealed class LastSubscriptionRowDto : ICustomerRow
{
    public required string Parent { get; init; }
    public required int ParentId { get; init; }
    public required string Child { get; init; }
    public required int ChildId { get; init; }
    int ICustomerRow.CustomerId => ChildId;
    string ICustomerRow.CustomerName => Child;
    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public string UnitName { get; init; } = string.Empty;
    public required UStatus UnitStatus { get; init; }

    public required int ServiceLogId { get; init; }
    public required string ServiceLogDescription { get; init; }
    public required string ServiceNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required bool IsBilled { get; init; }

    public required int SubscriptionId { get; init; }
    public required string SubscriptionDescription { get; init; }
    public required DateOnly SsDate { get; init; }
    public required DateOnly SeDate { get; init; }
    public required decimal DailyFees { get; init; }
    public required bool Invoiced { get; init; }

    public required SubState SubState { get; init; }
    public required LocalizedText SubStateLabel { get; init; }
    /// <summary>Text shown for the state, for example "Due this month".</summary>
    public string SubStateText => SubStateLabel.ToString();
    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<LastSubscriptionIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    /// <summary>Expired, or ends before the last day of the current year: the report offers RenewSubscriptionCommand for it.</summary>
    public required bool CanRenew { get; init; }
    /// <summary>The annual choice applies; otherwise the renewal ends on the last day of the current year.</summary>
    public required bool CanRenewAnnually { get; init; }

    /// <summary>Issue codes joined with ", ", for example "OVERLAP, DESC-DATE".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => LastSubscriptionIssues.Get(i).Code));
}
