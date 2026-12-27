using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;

/// <summary>One report row: a unit on both sides (or one), and the result of the checks.</summary>
public sealed class UnitsVsWialonRowDto
{
    public required string Parent { get => ParentId == 0 ? AppText.Get(field) : field; init; }
    /// <summary>0 when a Wialon-only unit's account belongs to no known parent customer.</summary>
    public required int ParentId { get; init; }
    public string? Customer { get; init; }

    public int? UnitId { get; init; }
    public string? SNo { get; init; }
    public string? LocalName { get; init; }
    public string? ExpectedName { get; init; }
    public UStatus? UnitStatus { get; init; }
    public string? LocalPhone { get; init; }
    public long? LocalWialonId { get; init; }

    public long? WialonId { get; init; }
    public string? WialonUniqueId { get; init; }
    public string? WialonName { get; init; }
    public string? WialonPhone { get; init; }
    public bool? WialonActive { get; init; }
    public long? WialonAccountId { get; init; }
    public long? ExpectedAccountId { get; init; }
    public required UnitMatch Match { get; init; }

    public required ReportStatus Status { get; init; }
    public required IReadOnlyList<UnitsVsWialonIssue> Issues { get; init; }
    /// <summary>Kept untranslated: the report is cached and shared by users with different languages.</summary>
    public required IReadOnlyList<LocalizedText> NoteItems { get; init; }
    public required IReadOnlyList<LocalizedText> Recommendations { get; init; }

    /// <summary>The notes in the current UI culture.</summary>
    public string Notes => LocalizedText.Join(NoteItems);
    /// <summary>The recommendations in the current UI culture.</summary>
    public string Recommendation => LocalizedText.Join(Recommendations);

    /// <summary>Where the unit exists: "Both", "Local only" or "Wialon only".</summary>
    public string Presence => UnitId is null ? "Wialon only" : WialonId is null ? "Local only" : "Both";
    /// <summary>Issue codes joined with ", ".</summary>
    public string IssueCodes => string.Join(", ", Issues.Select(i => UnitsVsWialonIssues.Get(i).Code));
}
