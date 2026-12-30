using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

/// <summary>One report row: a customer and its Wialon user (or one of them), and the result of the checks.</summary>
public sealed class CustomersVsWialonRowDto
{
    public required string Parent { get => ParentId == 0 ? AppText.Get(field) : field; init; }
    /// <summary>0 when a Wialon-only user's account belongs to no known parent customer.</summary>
    public required int ParentId { get; init; }

    public int? CustomerId { get; init; }
    public string? Customer { get; init; }
    public BillingPlan? BillingPlan { get; init; }
    public bool? IsAvailable { get; init; }
    public string? LocalUserName { get; init; }
    public string? LocalAccount { get; init; }
    public string? ExpectedGroupName { get; init; }
    public long? LocalUserId { get; init; }
    public long? LocalGroupId { get; init; }
    public long? ExpectedAccountId { get; init; }

    public long? WialonUserId { get; init; }
    public string? WialonUserName { get; init; }
    public long? WialonAccountId { get; init; }
    public string? WialonAccount { get; init; }
    public long? WialonGroupId { get; init; }
    public string? WialonGroupName { get; init; }
    public required CustomerMatch UserMatch { get; init; }
    public required CustomerMatch GroupMatch { get; init; }

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<CustomersVsWialonIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    /// <summary>Where the customer exists: "Both", "Local only" or "Wialon only".</summary>
    public string Presence => CustomerId is null ? "Wialon only" : WialonUserId is null ? "Local only" : "Both";
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => CustomersVsWialonIssues.Get(i).Code));

    /// <summary>The user name or a stored Wialon id differs from Wialon: UpdateCustomersFromWialonCommand fixes it.</summary>
    public bool CanUpdateFromWialon =>
        CustomerId is not null && WialonUserId is not null
        && (Issues.Contains(CustomersVsWialonIssue.UserName) || Issues.Contains(CustomersVsWialonIssue.WialonIdLink));

    /// <summary>Only local, but Wialon ids are still stored: ClearCustomerWialonIdsCommand removes them.</summary>
    public bool CanClearWialonIds =>
        CustomerId is not null && WialonUserId is null && (LocalUserId is not null || LocalGroupId is not null);
}
