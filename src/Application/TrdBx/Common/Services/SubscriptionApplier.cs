using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;


public enum ApplyStatus
{
    Applied,
    Rejected,
    /// <summary>Another task saved the same rows first. Re-run the task against fresh data.</summary>
    Conflict
}

public sealed record ApplyOutcome(ApplyStatus Status, string? Reason)
{   public static ApplyOutcome Applied() => new(ApplyStatus.Applied, null);
    public static ApplyOutcome Rejected(string? reason) => new(ApplyStatus.Rejected, reason);
    public static ApplyOutcome Conflict(string reason) => new(ApplyStatus.Conflict, reason);
}

/// <summary>
/// Writes a plan produced by <see cref="SubscriptionEngine"/>. One save, so the status, the
/// ended line, the credit and the new period all land together or not at all.
/// </summary>
/// <remarks>
/// Both the unit and the log must belong to this context. When the save loses a race the unit's
/// concurrency stamp rejects it, this returns <see cref="ApplyStatus.Conflict"/>, and the caller
/// re-reads the unit and runs the task again. Never reuse the context after a conflict.
/// </remarks>
public partial class SubscriptionServices 
{
    // private readonly IApplicationDbContext _cnx;

    // public SubscriptionApplier(IApplicationDbContext cnx) => _cnx = cnx;

    public async Task<ApplyOutcome> ApplyAsync(IApplicationDbContext cnx,
        TrackingUnit unit, ServiceLog log, SubscriptionResult result, CancellationToken cancellationToken = default)
    {
        if (!result.IsAllowed)
            return ApplyOutcome.Rejected(result.RejectReason);

        unit.UStatus = result.Unit.NewStatus;
        Apply(cnx, unit, log, result.Unit.SubscriptionActions,result.Unit.WialonTaskActions);

        return await SaveAsync(cnx,cancellationToken);
    }



      public async Task<ApplyOutcome> ApplyMergeAsync(IApplicationDbContext cnx,
        TrackingUnit replaced, TrackingUnit selected, ServiceLog log, ReplacementResult result,
        CancellationToken cancellationToken = default)
    {
        // A rejected merge carries no unit records (ReplacementResult.Rejected), so check for
        // null before reading IsAllowed.
        if (result.ReplacedUnit is null || result.SelectedUnit is null
            || !result.ReplacedUnit.IsAllowed || !result.SelectedUnit.IsAllowed)
            return ApplyOutcome.Rejected(result.RejectReason ?? AppText.Get("The merge was rejected."));

        replaced.UStatus = result.ReplacedUnit.NewStatus;
        Apply(cnx,replaced, log, result.ReplacedUnit.SubscriptionActions,result.ReplacedUnit.WialonTaskActions);

        selected.UStatus = result.SelectedUnit.NewStatus;
        Apply(cnx, selected, log, result.SelectedUnit.SubscriptionActions,result.SelectedUnit.WialonTaskActions);

        return await SaveAsync(cnx,cancellationToken);
    }

    private void Apply(IApplicationDbContext cnx,TrackingUnit unit, ServiceLog log, IEnumerable<SubscriptionAction> actions,IEnumerable<WialonTaskAction> wactions)
    {
        if (log.Id == 0)
            cnx.ServiceLogs.Add(log);

        foreach (var action in actions)
        {
            switch (action.Type)
            {
                case TakenActionType.Delete:
                    DeletePeriod(cnx, unit, action);
                    break;

                case TakenActionType.UpdateCurrent:
                    EndPeriod(unit, action);
                    break;

                case TakenActionType.CreateNew:
                case TakenActionType.Credit:
                    log.IsBilled = action.ServiceLogIsBilled;
                    unit.Subscriptions.Add(NewLine(unit, log, action));
                    break;
            }
        }

          foreach (var action in wactions)
        {
            switch (action.Type)
            {
                case TakenActionType.Delete:
                    break;

                case TakenActionType.UpdateCurrent:
                    break;

                case TakenActionType.CreateNew:
                case TakenActionType.Credit:
                    unit.WialonTasks.Add(NewTask(unit, log, action));
                    break;
            }
        }
    }

    private static void DeletePeriod(IApplicationDbContext cnx, TrackingUnit unit, SubscriptionAction action)
    {
        var period = unit.Subscriptions.Find(s => s.Id == action.SubscriptionId)
            ?? throw new InvalidOperationException(
                $"Action deletes subscription {action.SubscriptionId}, which unit {unit.Id} does not have.");

        // The unit -> subscription relationship is Restrict, so taking the period out of the
        // collection alone would fail on save: delete the row itself.
        unit.Subscriptions.Remove(period);
        cnx.Subscriptions.Remove(period);
    }

    private static void EndPeriod(TrackingUnit unit, SubscriptionAction action)
    {
        var period = unit.Subscriptions.FirstOrDefault(s => s.Id == action.TargetSubscriptionId)
            ?? throw new InvalidOperationException(
                $"Action targets subscription {action.TargetSubscriptionId}, which unit {unit.Id} does not have.");

        if (action.SeDate is { } seDate)
        {
            period.SeDate = seDate;
            // The period now stops on the task date, the day the next one starts.
            period.EndDateIncluded = false;
        }

        if (action.DescriptionKey is { } key)
        {
            period.DescriptionKey = key;
            period.Description = SubscriptionDescriptions.Render(key, period.SsDate, period.SeDate);
        }
    }

      private static WialonTask NewTask(TrackingUnit unit, ServiceLog log, WialonTaskAction action) => new()
    {
        TrackingUnitId = unit.Id,
        ServiceLog = log,
        WialonAPIAction = action.WialonAPIAction,
        IsExecuted = false,
        Description = action.Description ?? string.Empty,
    };
    /// <summary>
    /// A credit line is a subscription with a negative daily fee, so it lands in the same ledger
    /// as the charge it gives back and <c>Amount</c> comes out negative on its own.
    /// </summary>
    /// 
    private static Subscription NewLine(TrackingUnit unit, ServiceLog log, SubscriptionAction action)
    {
        var ssDate = action.SsDate ?? throw new InvalidOperationException("A created line needs a start date.");
        var seDate = action.SeDate ?? throw new InvalidOperationException("A created line needs an end date.");

        return new Subscription
        {
            TrackingUnitId = unit.Id,
            ServiceLog = log,
            LastPaidFees = action.LastPaidFees ?? SubPackageFees.FullFees,
            SsDate = ssDate,
            SeDate = seDate,
            DailyFees = action.DailyFee ?? 0m,
            DescriptionKey = action.DescriptionKey,
            Description = action.DescriptionKey is { } key
                ? SubscriptionDescriptions.Render(key, ssDate, seDate)
                : string.Empty,
        };
    }


    private async Task<ApplyOutcome> SaveAsync(IApplicationDbContext cnx, CancellationToken cancellationToken)
    {
        try
        {
            await cnx.SaveChangesAsync(cancellationToken);
            return ApplyOutcome.Applied();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApplyOutcome.Conflict(AppText.Get("The unit was changed by another task. Re-run the task."));
        }
    }
}