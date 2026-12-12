

// using CleanArchitecture.Blazor.Application.Common.Results;
// using CleanArchitecture.Blazor.Application.Common.Shared;
// using CleanArchitecture.Blazor.Domain.Enums;

// namespace CleanArchitecture.Blazor.Application.Common.Services;

// public sealed class SubscriptionEngine
// {
//     private enum XMode { Single, Dual }

//     // =====================================================================
//     //  Single-unit public entry points
//     // =====================================================================

//     public Task<SubscriptionResult> ActivateAsync(
//         TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//         CPrice cprice, CancellationToken ct)
//         => Task.FromResult(EvaluateActivation(unit, SubPackage.Active, taskDate, cprice,
//                                               mode: XMode.Single, ct));

//     // public Task<SubscriptionResult> ActivateGprsAsync(
//     //     TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//     //     CPrice cprice, CancellationToken ct)
//     //     => Task.FromResult(EvaluateActivation(unit, SubPackage.Active, taskDate, cprice,
//     //                                           mode: XMode.Single, ct));

//     // public Task<SubscriptionResult> ActivateHostingAsync(
//     //     TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//     //     CPrice cprice, CancellationToken ct)
//     //     => Task.FromResult(EvaluateActivation(unit, SubPackage.Active, taskDate, cprice,
//     //                                           mode: XMode.Single, ct));

//     public Task<SubscriptionResult> ActivateGprsAsync(
//         TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//         CPrice cprice, CancellationToken ct)
//         => Task.FromResult(EvaluateActivation(unit, SubPackage.ActiveGprs, taskDate, cprice,
//                                               mode: XMode.Single, ct));

//     public Task<SubscriptionResult> ActivateHostingAsync(
//         TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//         CPrice cprice, CancellationToken ct)
//         => Task.FromResult(EvaluateActivation(unit, SubPackage.ActiveHosting, taskDate, cprice,
//                                               mode: XMode.Single, ct));
//     public Task<SubscriptionResult> DeactivateAsync(
//         TrackingUnit unit, ServiceLog serviceLog, DateOnly taskDate,
//         CPrice cprice, CancellationToken ct)
//         => Task.FromResult(EvaluateDeactivation(unit, taskDate, ct));

//     // =====================================================================
//     //  Activation core
//     // =====================================================================

//     private static SubscriptionResult EvaluateActivation(
//         TrackingUnit unit, SubPackage target, DateOnly taskDate,
//         CPrice cprice, XMode mode, CancellationToken ct)
//     {
//         ct.ThrowIfCancellationRequested();
//         var status = unit.UStatus;

//         if (Packages.IsActive(status) && Packages.FromStatus(status) == target)
//             return Reject($"Unit {unit.Id} is already active on package {Packages.Label(target)}.");

//         if (status is UStatus.New or UStatus.Reserved)
//             return Allow(Packages.StatusOf(target), FirstYearLine(target, taskDate, cprice));

//         var period = Periods.Current(unit, taskDate);

//         if (period is null || BillingCalendar.Relate(period.SeDate, taskDate) != DateRelation.After)
//         {
//             var actions = new List<TakenAction>();

//             if (Packages.IsActive(status)
//                 && period is not null
//                 && BillingCalendar.DaysBetween(period.SeDate, taskDate) > 0)
//             {
//                 actions.Add(AccruedLine(period, taskDate));
//             }

//             actions.Add(PartialLine(target, taskDate, cprice));
//             return AllowActions(Packages.StatusOf(target), actions);
//         }

//         // Settlement line billed flag:
//         //  - merge selected unit: always false
//         //  - single, active -> active:  inherits the old period's billed flag
//         //  - single, inactive -> active: always false
//         var settlementBilled = !mode.Equals(XMode.Dual)
//                                && Packages.IsActive(status)
//                                && period.IsInvoiced();

//         var settlement = new List<TakenAction>
//         {
//             new()
//             {
//                 Type = TakenActionType.UpdateCurrent,
//                 TargetSubscriptionId = period.Id,
//                 SeDate = taskDate,
//                 Description = Descriptions.Truncated(target)
//             },
//             new()
//             {
//                 Type = TakenActionType.CreateNew,
//                 LastPaidFees = Packages.FeesOf(target),
//                 DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
//                 SsDate = taskDate,
//                 SeDate = SettlementEnd(period, taskDate, target, cprice),
//                 Description = Descriptions.FromSettlement(target),
//                 ServiceLogIsBilled = settlementBilled
//             }
//         };
//         return AllowActions(Packages.StatusOf(target), settlement);
//     }
//     private static SubscriptionResult EvaluateActivationx(
//         TrackingUnit unit, SubPackage target, DateOnly taskDate,
//         CPrice cprice, CancellationToken ct)
//     {
//         ct.ThrowIfCancellationRequested();
//         var status = unit.UStatus;

//         if (Packages.IsActive(status) && Packages.FromStatus(status) == target)
//             return Reject($"Unit {unit.Id} is already active on package {Packages.Label(target)}.");

//         if (status is UStatus.New or UStatus.Reserved)
//             return Allow(Packages.StatusOf(target), FirstYearLine(target, taskDate, cprice));

//         var period = Periods.Current(unit, taskDate);

//         if (period is null || BillingCalendar.Relate(period.SeDate, taskDate) != DateRelation.After)
//         {
//             var actions = new List<TakenAction>();

//             // An active unit switching package still owes the lapsed tail of its
//             // current package, whether or not that old period was billed. The
//             // accrued line itself is always unbilled.
//             if (Packages.IsActive(status)
//                 && period is not null
//                 && BillingCalendar.DaysBetween(period.SeDate, taskDate) > 0)
//             {
//                 actions.Add(AccruedLine(period, taskDate));
//             }

//             actions.Add(PartialLine(target, taskDate, cprice));
//             return AllowActions(Packages.StatusOf(target), actions);
//         }

//         // SeDate > taskDate: truncate the current period, then create a settlement
//         // line. The settlement line inherits the old period's billed flag.
//         var settlement = new List<TakenAction>
//         {
//             new()
//             {
//                 Type = TakenActionType.UpdateCurrent,
//                 TargetSubscriptionId = period.Id,
//                 SeDate = taskDate,
//                 Description = Descriptions.Truncated(target)
//             },
//             new()
//             {
//                 Type = TakenActionType.CreateNew,
//                 LastPaidFees = Packages.FeesOf(target),
//                 DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
//                 SsDate = taskDate,
//                 SeDate = SettlementEnd(period, taskDate, target, cprice),
//                 Description = Descriptions.FromSettlement(target),
//                 ServiceLogIsBilled = period.IsInvoiced()
//             }
//         };
//         return AllowActions(Packages.StatusOf(target), settlement);
//     }

//   private static SubscriptionResult EvaluateDeactivation(
//         TrackingUnit unit, DateOnly taskDate, CancellationToken ct)
//     {
//         ct.ThrowIfCancellationRequested();

//         if (!Packages.IsActive(unit.UStatus))
//             return Reject($"Unit {unit.Id} is not active; nothing to deactivate.");

//         var actions = DeactivationActions(unit, taskDate, XMode.Single);

//         // Single-unit GPRS-only deactivation never truncates (matrix rows 101/105).
//         if (unit.UStatus == UStatus.InstalledActiveGprs)
//             actions.RemoveAll(a => a.Type == TakenActionType.UpdateCurrent);

//         return AllowActions(UStatus.InstalledInactive, actions);
//     }
//         // =====================================================================
//     //  Deactivation core
//     // =====================================================================

//     private static List<TakenAction> DeactivationActions(
//         TrackingUnit unit, DateOnly taskDate, XMode mode)
//     {
//         var actions = new List<TakenAction>();
//         var period = Periods.Current(unit, taskDate);
//         if (period is null) return actions;

//         var rel = BillingCalendar.Relate(period.SeDate, taskDate);
//         var billed = period.IsInvoiced();
//         var tailDays = BillingCalendar.DaysBetween(period.SeDate, taskDate);

//         switch (rel)
//         {
//             // Expired tail. Single Deactivate always accrues the owed tail (the old
//             // period's billed flag decides only whether the old log stays billed;
//             // the accrued line is always unbilled). A merge replaced unit does not
//             // invoice the tail.
//             case DateRelation.Before when mode == XMode.Single && tailDays > 0:
//                 actions.Add(AccruedLine(period, taskDate));
//                 break;

//             case DateRelation.Before:
//                 break;

//             case DateRelation.On:
//                 break;

//             case DateRelation.After when mode == XMode.Single:
//                 if (!billed)
//                 {
//                     actions.Add(new TakenAction
//                     {
//                         Type = TakenActionType.UpdateCurrent,
//                         TargetSubscriptionId = period.Id,
//                         SeDate = taskDate,
//                         Description = Descriptions.Truncated(Packages.FromFees(period.LastPaidFees))
//                     });
//                 }
//                 break;

//             case DateRelation.After when mode == XMode.Dual:
//                 if (!billed)
//                 {
//                     actions.Add(new TakenAction
//                     {
//                         Type = TakenActionType.Delete,
//                         SubscriptionId = period.Id
//                     });
//                 }
//                 else
//                 {
//                     actions.Add(new TakenAction
//                     {
//                         Type = TakenActionType.UpdateCurrent,
//                         TargetSubscriptionId = period.Id,
//                         SeDate = taskDate,
//                         Description = Descriptions.Truncated(Packages.FromFees(period.LastPaidFees))
//                     });
//                 }
//                 break;
//         }

//         return actions;
//     }

//     public Task<ReplacementResult> MergeSubscriptionsAsync(
//         TrackingUnit ru, TrackingUnit su, ServiceLog serviceLog, DateOnly taskDate,
//         List<CPrice> cprices, SubPackage targetPackage, CancellationToken ct)
//     {
//         ct.ThrowIfCancellationRequested();

//         if (cprices is null || cprices.Count < 2)
//             return Task.FromResult(ReplacementResult.Rejected(
//                 "Two price records are required: replaced then selected."));

//         // Replaced unit must be one of the four outgoing statuses.
//         if (ru.UStatus is not (UStatus.InstalledActiveGprs
//                              or UStatus.InstalledActiveHosting
//                              or UStatus.InstalledActive
//                              or UStatus.InstalledInactive))
//             return Task.FromResult(ReplacementResult.Rejected(
//                 $"Replaced unit {ru.Id} has status {ru.UStatus}, which cannot be replaced."));

//         // Selected unit must be New, Reserved, or Used.
//         if (su.UStatus is not (UStatus.New or UStatus.Reserved or UStatus.Used))
//             return Task.FromResult(ReplacementResult.Rejected(
//                 $"Selected unit {su.Id} has status {su.UStatus}, which cannot take a new package."));

//         //var selectedOutcome = EvaluateActivation(su, targetPackage, taskDate, cprices[1], ct);
//          var selectedOutcome = EvaluateActivation(su, targetPackage, taskDate, cprices[1],
//                                                  mode: XMode.Dual, ct);
//         if (!selectedOutcome.IsAllowed)
//             return Task.FromResult(ReplacementResult.Rejected(
//                 selectedOutcome.RejectReason ?? "Selected unit cannot take the target package."));

//         var replacedRecord = new UnitRecord
//         {
//             IsAllowed = true,
//             NewStatus = UStatus.Recovered,
//             TakenActions = DeactivationActions(ru, taskDate, XMode.Dual)
//         };

//         return Task.FromResult(new ReplacementResult
//         {
//             ReplacedUnit = replacedRecord,
//             SelectedUnit = selectedOutcome.Unit
//         });
//     }

  

  



//     // =====================================================================
//     //  Merge (replacement)
//     // =====================================================================


//     // =====================================================================
//     //  Line builders
//     // =====================================================================

//     private static TakenAction FirstYearLine(SubPackage target, DateOnly taskDate, CPrice cprice) => new()
//     {
//         Type = TakenActionType.CreateNew,
//         LastPaidFees = Packages.FeesOf(target),
//         DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
//         SsDate = taskDate,
//         SeDate = taskDate.AddYears(1),
//         Description = Descriptions.FirstYear(target),
//         ServiceLogIsBilled = false
//     };

//     private static TakenAction PartialLine(SubPackage target, DateOnly taskDate, CPrice cprice) => new()
//     {
//         Type = TakenActionType.CreateNew,
//         LastPaidFees = Packages.FeesOf(target),
//         DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
//         SsDate = taskDate,
//         SeDate = BillingCalendar.LastDayOfYear(taskDate),
//         Description = Descriptions.Partial(target),
//         ServiceLogIsBilled = false
//     };

//     private static TakenAction AccruedLine(Subscription period, DateOnly taskDate) => new()
//     {
//         Type = TakenActionType.CreateNew,
//         LastPaidFees = period.LastPaidFees,
//         DailyFee = period.DailyFees,
//         SsDate = period.SeDate,
//         SeDate = taskDate,
//         Description = Descriptions.Accrued(Packages.FromFees(period.LastPaidFees)),
//         ServiceLogIsBilled = false
//     };

//     private static DateOnly SettlementEnd(
//         Subscription period, DateOnly taskDate, SubPackage target, CPrice cprice)
//     {
//         var daily = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year);
//         if (daily <= 0)
//             return BillingCalendar.LastDayOfYear(taskDate);

//         var unusedDays = BillingCalendar.DaysBetween(taskDate, period.SeDate);
//         if (unusedDays <= 0)
//             return taskDate;

//         var credit = unusedDays * period.DailyFees;
//         var daysCovered = (int)Math.Floor(credit / daily);
//         if (daysCovered < 1)
//             daysCovered = 1;

//         return taskDate.AddDays(daysCovered);
//     }

//     private static decimal FeeFor(SubPackage p, CPrice cprice) => Packages.FeeFor(cprice, p);

//     // =====================================================================
//     //  Result helpers
//     // =====================================================================

//     private static SubscriptionResult Reject(string reason) => new()
//     {
//         Unit = new UnitRecord { IsAllowed = false },
//         RejectReason = reason
//     };

//     private static SubscriptionResult Allow(UStatus newStatus, TakenAction action) => new()
//     {
//         Unit = new UnitRecord
//         {
//             IsAllowed = true,
//             NewStatus = newStatus,
//             TakenActions = new List<TakenAction> { action }
//         }
//     };

//     private static SubscriptionResult AllowActions(UStatus newStatus, List<TakenAction> actions) => new()
//     {
//         Unit = new UnitRecord
//         {
//             IsAllowed = true,
//             NewStatus = newStatus,
//             TakenActions = actions
//         }
//     };
// }