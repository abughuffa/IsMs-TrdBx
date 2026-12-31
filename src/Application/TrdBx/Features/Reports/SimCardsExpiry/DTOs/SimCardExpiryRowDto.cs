using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;

public enum SimExpiryState
{
    [Display(Name = "Expired")] Expired = 0,
    [Display(Name = "Expiring soon")] ExpiringSoon = 1,
    [Display(Name = "Valid")] Valid = 2,
    [Display(Name = "No expiry date")] NoExpiryDate = 3,
    [Display(Name = "No SIM card")] NoSimCard = 4
}

/// <summary>One report row: an installed unit, its SIM card expiry, and the result of the checks.</summary>
public sealed class SimCardExpiryRowDto : ICustomerRow
{
    public required string Parent { get; init; }
    public required int ParentId { get; init; }
    public required string Customer { get; init; }
    public required int CustomerId { get; init; }
    string ICustomerRow.CustomerName => Customer;

    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public string UnitName { get; init; } = string.Empty;
    public required UStatus UnitStatus { get; init; }

    public int? SimCardId { get; init; }
    public string? SimCardNo { get; init; }
    public DateOnly? ExDate { get; init; }
    public required bool IsOwned { get; init; }
    /// <summary>Days from today to the expiry date; negative when expired; null without a date.</summary>
    public int? DaysLeft { get; init; }
    public required SimExpiryState State { get; init; }

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<SimCardExpiryIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    /// <summary>An expired SIM card owned by the company: RechargeSimCardCommand accepts it.</summary>
    public bool CanRecharge => State == SimExpiryState.Expired && IsOwned && SimCardId is not null;
    public string StateText => State.GetLocalizedName();
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => SimCardExpiryIssues.Get(i).Code));
}
