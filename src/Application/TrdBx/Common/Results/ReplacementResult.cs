
namespace CleanArchitecture.Blazor.Application.Common.Results;



public sealed class ReplacementResult
{
    public bool IsReplacementAllowed =>
        ReplacedUnit is { IsAllowed: true } && SelectedUnit is { IsAllowed: true };

    public UnitRecord? ReplacedUnit { get; init; }
    public UnitRecord? SelectedUnit { get; init; }
    public string? RejectReason { get; init; }

    public static ReplacementResult Rejected(string reason) =>
        new() { RejectReason = reason };
}

