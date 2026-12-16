

using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;

public partial class SubscriptionServices : ISubscriptionServices
{
    private enum XMode { Single, Dual }

    // =====================================================================
    //  Single-unit public entry points
    // =====================================================================

    public Task<SubscriptionResult> ActivateAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct)
        => Task.FromResult(EvaluateActivation(unit, SubPackage.Active, taskDate, cprice,
                                              mode: XMode.Single, ct));
    public Task<SubscriptionResult> ActivateGprsAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct)
        => Task.FromResult(EvaluateActivation(unit, SubPackage.ActiveGprs, taskDate, cprice,
                                              mode: XMode.Single, ct));
    public Task<SubscriptionResult> ActivateHostingAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct)
        => Task.FromResult(EvaluateActivation(unit, SubPackage.ActiveHosting, taskDate, cprice,
                                              mode: XMode.Single, ct));
    public Task<SubscriptionResult> DeactivateAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct)
        => Task.FromResult(EvaluateDeactivation(unit, taskDate, ct));

    // =====================================================================
    //  Dual-unit public entry point (Merge)
    // =====================================================================
    public async Task<ReplacementResult> MergeSubscriptionsAsync(
    TrackingUnit ru, TrackingUnit su, DateOnly taskDate,
    List<CPrice> cprices, SubPackage targetPackage, CancellationToken ct)
{
    ct.ThrowIfCancellationRequested();

    if (cprices is null || cprices.Count < 2)
        return ReplacementResult.Rejected(
            "Two price records are required: replaced then selected.");

    if (ru.UStatus is not (UStatus.InstalledActiveGprs
                         or UStatus.InstalledActiveHosting
                         or UStatus.InstalledActive
                         or UStatus.InstalledInactive))

        return ReplacementResult.Rejected(
            $"Replaced unit {ru.Id} has status {ru.UStatus}, which cannot be replaced.");

    if (su.UStatus is not (UStatus.New or UStatus.Reserved or UStatus.Used))
        return ReplacementResult.Rejected(
            $"Selected unit {su.Id} has status {su.UStatus}, which cannot take a new package.");

    // BLogic formula.txt / Merge matrix: the paid days the replaced unit still has
    // ("Calculate by RuSeDate, RuDailyFees & Su...fee") move to the selected unit.
    var selectedOutcome = EvaluateActivation(su, targetPackage, taskDate, cprices[1],
                                             mode: XMode.Dual, ct, carriedCredit: CarriedCredit(ru, taskDate));

    if (!selectedOutcome.IsAllowed)
        return ReplacementResult.Rejected(
            selectedOutcome.RejectReason ?? "Selected unit cannot take the target package.");

    var sw_actions = SelectedUnitWialonTask(ru, su,targetPackage);

    selectedOutcome.Unit.WialonTaskActions = sw_actions;

    var replacedRecord = new UnitRecord
    {
        IsAllowed = true,
        NewStatus = UStatus.Recovered,
        SubscriptionActions = DeactivationActions(ru, taskDate, XMode.Dual),
        WialonTaskActions = ReplacedUnitWialonTask(ru,su)
    };

    return new ReplacementResult
    {
        ReplacedUnit = replacedRecord,
        SelectedUnit = selectedOutcome.Unit
    };
}

  
    // =====================================================================
    //  Activation core
    // =====================================================================
        private static SubscriptionResult EvaluateActivation(
        TrackingUnit unit, SubPackage target, DateOnly taskDate,
        CPrice cprice, XMode mode, CancellationToken ct, decimal carriedCredit = 0m)
    {
        ct.ThrowIfCancellationRequested();
        var status = unit.UStatus;

        if (Packages.IsActive(status) && Packages.FromStatus(status) == target)
            return Reject($"Unit {unit.Id} is already active on package {Packages.Label(target)}.");

        var wactions = WialonTaskActionOf(unit, target, mode);

        if (status is UStatus.New or UStatus.Reserved)
        {
          var sactions = new List<SubscriptionAction> {WithCarriedCredit(FirstYearLine(target, taskDate, cprice), taskDate, carriedCredit)};
          return AllowActions(Packages.StatusOf(target),sactions , wactions);
        }
            

        var period = Periods.Current(unit, taskDate);

        if (period is null || BillingCalendar.Relate(period.SeDate, taskDate) != DateRelation.After)
        {
            var sactions = new List<SubscriptionAction>();

            // An active unit first pays for the days between its period end and the task date.
            if (Packages.IsActive(status)
                && period is not null
                && BillingCalendar.DaysBetween(period.SeDate, taskDate) > 0)
            {
                sactions.Add(AccruedLine(period, taskDate));
            }

            // Then the new package runs from the task date to the end of the year
            // (BLogic method matrices: "Create new subscription record ... LastDayOf TaskDate").
            sactions.Add(WithCarriedCredit(PartialLine(target, taskDate, cprice), taskDate, carriedCredit));

            return AllowActions(Packages.StatusOf(target), sactions, wactions);
        }

        // Settlement line billed flag:
        //  - merge selected unit: always false
        //  - single, active -> active:  inherits the old period's billed flag
        //  - single, inactive -> active: always false
        var settlementBilled = !mode.Equals(XMode.Dual)
                               && Packages.IsActive(status)
                               && period.IsInvoiced();

        var settlement = new List<SubscriptionAction>
        {
            new()
            {
                Type = TakenActionType.UpdateCurrent,
                TargetSubscriptionId = period.Id,
                SeDate = taskDate,
                Description = Descriptions.Truncated(target)
            },
            new()
            {
                Type = TakenActionType.CreateNew,
                LastPaidFees = Packages.FeesOf(target),
                DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
                SsDate = taskDate,
                SeDate = SettlementEnd(period, taskDate, target, cprice, carriedCredit),
                Description = Descriptions.FromSettlement(target),
                ServiceLogIsBilled = settlementBilled
            }
        };

        return  AllowActions(Packages.StatusOf(target), settlement, wactions);
    }

    // private static SubscriptionResult EvaluateActivation(
    //     TrackingUnit unit, SubPackage target, DateOnly taskDate,
    //     CPrice cprice, XMode mode, CancellationToken ct)
    // {
    //     ct.ThrowIfCancellationRequested();
    //     var status = unit.UStatus;

    //     if (Packages.IsActive(status) && Packages.FromStatus(status) == target)
    //         return Reject($"Unit {unit.Id} is already active on package {Packages.Label(target)}.");

    //     if (status is UStatus.New or UStatus.Reserved)
    //         return Allow(Packages.StatusOf(target), FirstYearLine(target, taskDate, cprice));

    //     var period = Periods.Current(unit, taskDate);

    //     if (period is null || BillingCalendar.Relate(period.SeDate, taskDate) != DateRelation.After)
    //     {
    //         var actions = new List<SubscriptionAction>();

    //         if (Packages.IsActive(status)
    //             && period is not null
    //             && BillingCalendar.DaysBetween(period.SeDate, taskDate) > 0)
    //         {
    //             actions.Add(AccruedLine(period, taskDate));
    //         }

    //         actions.Add(PartialLine(target, taskDate, cprice));
    //         return AllowActions(Packages.StatusOf(target), actions);
    //     }

    //     // Settlement line billed flag:
    //     //  - merge selected unit: always false
    //     //  - single, active -> active:  inherits the old period's billed flag
    //     //  - single, inactive -> active: always false
    //     var settlementBilled = !mode.Equals(XMode.Dual)
    //                            && Packages.IsActive(status)
    //                            && period.IsInvoiced();

    //     var settlement = new List<TakenAction>
    //     {
    //         new()
    //         {
    //             Type = TakenActionType.UpdateCurrent,
    //             TargetSubscriptionId = period.Id,
    //             SeDate = taskDate,
    //             Description = Descriptions.Truncated(target)
    //         },
    //         new()
    //         {
    //             Type = TakenActionType.CreateNew,
    //             LastPaidFees = Packages.FeesOf(target),
    //             DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
    //             SsDate = taskDate,
    //             SeDate = SettlementEnd(period, taskDate, target, cprice),
    //             Description = Descriptions.FromSettlement(target),
    //             ServiceLogIsBilled = settlementBilled
    //         }
    //     };


    //     //if (mode == XMode.Single)  AddSingleModeActivationWialonTask(unit, serviceLog, target);
    //     return AllowActions(Packages.StatusOf(target), settlement);
    // }

    // =====================================================================
    //  Deactivation core
    // =====================================================================
    
 

 
    private static SubscriptionResult EvaluateDeactivation(
        TrackingUnit unit, DateOnly taskDate, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!Packages.IsActive(unit.UStatus))
            return Reject($"Unit {unit.Id} is not active; nothing to deactivate.");

        // Same for every package (GPRS included): an unbilled period that runs past the task
        // date is ended on the task date; a billed one is left as it is.
        var sactions = DeactivationActions(unit, taskDate, XMode.Single);

        // BLogic SubscriptionServices: "DeactivateAsync: If unit Exist => Remove unit from wialon".
        // An InstalledInactive (and a Recovered or Lost) unit is not on Wialon.
        var wactions = new List<WialonTaskAction>();
        if (unit.IsOnWialon)
            wactions.Add(RemoveTask(unit));

        return AllowActions(UStatus.InstalledInactive, sactions, wactions);
    }
    
   
    private static List<SubscriptionAction> DeactivationActions(
        TrackingUnit unit, DateOnly taskDate, XMode mode)
    {
        var sactions = new List<SubscriptionAction>();
        var period = Periods.Current(unit, taskDate);
        if (period is null) return sactions;

        var rel = BillingCalendar.Relate(period.SeDate, taskDate);
        var billed = period.IsInvoiced();
        var tailDays = BillingCalendar.DaysBetween(period.SeDate, taskDate);

        switch (rel)
        {
            // Expired tail. Single Deactivate always accrues the owed tail (the old
            // period's billed flag decides only whether the old log stays billed;
            // the accrued line is always unbilled). A merge replaced unit does not
            // invoice the tail.
            case DateRelation.Before when mode == XMode.Single && tailDays > 0:
                sactions.Add(AccruedLine(period, taskDate));
                break;

            case DateRelation.Before:
                break;

            case DateRelation.On:
                break;

            case DateRelation.After when mode == XMode.Single:
                if (!billed)
                {
                    sactions.Add(new SubscriptionAction
                    {
                        Type = TakenActionType.UpdateCurrent,
                        TargetSubscriptionId = period.Id,
                        SeDate = taskDate,
                        Description = Descriptions.Truncated(Packages.FromFees(period.LastPaidFees))
                    });
                }
                break;

            case DateRelation.After when mode == XMode.Dual:
                if (!billed)
                {
                    sactions.Add(new SubscriptionAction
                    {
                        Type = TakenActionType.Delete,
                        SubscriptionId = period.Id
                    });
                }
                else
                {
                    sactions.Add(new SubscriptionAction
                    {
                        Type = TakenActionType.UpdateCurrent,
                        TargetSubscriptionId = period.Id,
                        SeDate = taskDate,
                        Description = Descriptions.Truncated(Packages.FromFees(period.LastPaidFees))
                    });
                }
                break;
        }

        return sactions;
    }


    private static SubscriptionAction FirstYearLine(SubPackage target, DateOnly taskDate, CPrice cprice) => new()
    {
        Type = TakenActionType.CreateNew,
        LastPaidFees = Packages.FeesOf(target),
        DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
        SsDate = taskDate,
        SeDate = taskDate.AddYears(1),
        Description = Descriptions.FirstYear(target),
        ServiceLogIsBilled = false
    };


    private static SubscriptionAction PartialLine(SubPackage target, DateOnly taskDate, CPrice cprice) => new()
    {
        Type = TakenActionType.CreateNew,
        LastPaidFees = Packages.FeesOf(target),
        DailyFee = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year),
        SsDate = taskDate,
        SeDate = BillingCalendar.LastDayOfYear(taskDate),
        Description = Descriptions.Partial(target),
        ServiceLogIsBilled = false
    };


    private static SubscriptionAction AccruedLine(Subscription period, DateOnly taskDate) => new()
    {
        Type = TakenActionType.CreateNew,
        LastPaidFees = period.LastPaidFees,
        DailyFee = period.DailyFees,
        SsDate = period.SeDate,
        SeDate = taskDate,
        Description = Descriptions.Accrued(Packages.FromFees(period.LastPaidFees)),
        ServiceLogIsBilled = false
    };

    /// <summary>
    /// BLogic formula.txt: the unit's unused paid value (remaining days x its daily fee), plus any
    /// value carried from a replaced unit, converted into days of the target package.
    /// </summary>
    private static DateOnly SettlementEnd(
        Subscription period, DateOnly taskDate, SubPackage target, CPrice cprice, decimal carriedCredit = 0m)
    {
        var daily = BillingCalendar.DailyRate(FeeFor(target, cprice), taskDate.Year);
        if (daily <= 0)
            return BillingCalendar.LastDayOfYear(taskDate);

        var unusedDays = BillingCalendar.DaysBetween(taskDate, period.SeDate);
        if (unusedDays <= 0 && carriedCredit <= 0)
            return taskDate;

        var credit = Math.Max(unusedDays, 0) * period.DailyFees + carriedCredit;
        return CreditEnd(taskDate, credit, daily);
    }

    /// <summary>TaskDate + credit / daily fee, rounded down to whole days, at least one day.</summary>
    private static DateOnly CreditEnd(DateOnly taskDate, decimal credit, decimal daily)
    {
        var daysCovered = (int)Math.Floor(credit / daily);
        if (daysCovered < 1)
            daysCovered = 1;

        return taskDate.AddDays(daysCovered);
    }

    /// <summary>
    /// Value a replaced unit hands to its replacement: only a billed (paid) period that runs past
    /// the task date carries over; an unbilled one is deleted and carries nothing.
    /// </summary>
    private static decimal CarriedCredit(TrackingUnit replaced, DateOnly taskDate)
    {
        var period = Periods.Current(replaced, taskDate);
        if (period is null
            || BillingCalendar.Relate(period.SeDate, taskDate) != DateRelation.After
            || !period.IsInvoiced())
            return 0m;

        return BillingCalendar.DaysBetween(taskDate, period.SeDate) * period.DailyFees;
    }

    /// <summary>A new line whose end date is set by a carried credit instead of its usual end.</summary>
    private static SubscriptionAction WithCarriedCredit(SubscriptionAction line, DateOnly taskDate, decimal carriedCredit)
    {
        if (carriedCredit <= 0 || line.DailyFee is not decimal daily || daily <= 0)
            return line;

        return new SubscriptionAction
        {
            Type = line.Type,
            SubscriptionId = line.SubscriptionId,
            LastPaidFees = line.LastPaidFees,
            DailyFee = line.DailyFee,
            SsDate = line.SsDate,
            SeDate = CreditEnd(taskDate, carriedCredit, daily),
            Description = line.Description,
            ServiceLogIsBilled = line.ServiceLogIsBilled,
            TargetSubscriptionId = line.TargetSubscriptionId
        };
    }

    private static decimal FeeFor(SubPackage p, CPrice cprice) => Packages.FeeFor(cprice, p);

    // =====================================================================
    //  Result helpers
    // =====================================================================

    private static SubscriptionResult Reject(string reason) => new()
    {
        Unit = new UnitRecord { IsAllowed = false },
        RejectReason = reason
    };


    private static SubscriptionResult AllowActions(UStatus newStatus, List<SubscriptionAction> sactions, List<WialonTaskAction> wactions) => new()
    {
        Unit = new UnitRecord
        {
            IsAllowed = true,
            NewStatus = newStatus,
            SubscriptionActions = sactions,
            WialonTaskActions = wactions
        }
    };



    private static  List<WialonTaskAction> WialonTaskActionOf(TrackingUnit unit, SubPackage subPackage,XMode mode)
    {
        var result = new List<WialonTaskAction>();


        if (mode == XMode.Single)
        {
            if (!unit.IsOnWialon)
            {
                result.Add(new WialonTaskAction
                    {
                        Type = TakenActionType.CreateNew,
                        WialonAPIAction = WialonAPIAction.AddToWialon,
                        Description = $"تسجيل الوحدة ({unit.SNo}) على منصة ويلون."
                    });
            } else
                    result.Add(new WialonTaskAction
                    {
                        Type = TakenActionType.CreateNew,
                        WialonAPIAction = WialonAPIAction.CheckOnWialon,
                        Description = $"تحقق من بيانات الوحدة ({unit.SNo}) على منصة ويلون."
                    });

                result.Add(WialonStateTask(unit, subPackage));
                return result;
        }
        else
        
       
                    return result;
    }

    private static List<WialonTaskAction>  SelectedUnitWialonTask(TrackingUnit runit,TrackingUnit sunit,SubPackage subPackage)
    {
       var result = new List<WialonTaskAction>();

            if (!runit.IsOnWialon && !sunit.IsOnWialon)
                {
                    result.Add(new WialonTaskAction
                    {
                        Type = TakenActionType.CreateNew,
                        WialonAPIAction = WialonAPIAction.AddToWialon,
                        Description = $"تسجيل الوحدة ({sunit.SNo}) على منصة ويلون."
                    });

                } else if (!runit.IsOnWialon && sunit.IsOnWialon)
                        {
                            result.Add(new WialonTaskAction
                            {
                                Type = TakenActionType.CreateNew,
                                WialonAPIAction = WialonAPIAction.UpdateOnWialon,
                                Description = $"تحديث بيانات الوحدة ({sunit.SNo}) على منصة ويلون."
                            });

                            } else if (runit.IsOnWialon && !sunit.IsOnWialon)
                                    {
                                       result.Add(new WialonTaskAction
                                            {
                                                Type = TakenActionType.CreateNew,
                                                WialonAPIAction = WialonAPIAction.CheckOnWialon,
                                                Description = $"تحقق من بيانات الوحدة ({sunit.SNo}) على منصة ويلون."
                                            });
                                    }
                                    else if (runit.IsOnWialon && sunit.IsOnWialon)
                                            {
                                                result.Add(new WialonTaskAction
                                                {
                                                    Type = TakenActionType.CreateNew,
                                                    WialonAPIAction = WialonAPIAction.RemoveFromWialon,
                                                    Description = $"احذف بيانات الوحدة ({sunit.SNo}) بمن منصة ويلون."
                                                });
                                            }
        result.Add(WialonStateTask(sunit, subPackage));
        return result;
    }

    private static List<WialonTaskAction> ReplacedUnitWialonTask(TrackingUnit runit,TrackingUnit sunit)
    {
        var result = new List<WialonTaskAction>();
            if (runit.IsOnWialon)
                {
                 result.Add(new WialonTaskAction
                                    {
                                        Type = TakenActionType.CreateNew,
                                        WialonAPIAction = WialonAPIAction.UpdateOnWialon,
                                        Description = $"تحديث بيانات الوحدة ({runit.SNo}) ببيانات الوحدة ({sunit.SNo}) على منصة ويلون."
                                    });
                                    return result;
                 } 
            else
                return result;
    }

    // =====================================================================
    //  Transfer within the same package
    // =====================================================================

    /// <summary>
    /// Transfer of an active unit that keeps its package. Activating the same package is
    /// "Not Allowed / Nothing to do" in the method matrices, so the subscriptions stay as they
    /// are; only Wialon is brought in line with the unit's new asset, SIM and customer.
    /// </summary>
    public Task<SubscriptionResult> KeepPackageAsync(TrackingUnit unit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!Packages.IsActive(unit.UStatus))
            return Task.FromResult(Reject($"Unit {unit.Id} is not active, so it has no package to keep."));

        var package = Packages.FromStatus(unit.UStatus);
        var wactions = new List<WialonTaskAction>
        {
            unit.IsOnWialon
                ? new WialonTaskAction
                {
                    Type = TakenActionType.CreateNew,
                    WialonAPIAction = WialonAPIAction.UpdateOnWialon,
                    Description = $"تحديث بيانات الوحدة ({unit.SNo}) على منصة ويلون."
                }
                : new WialonTaskAction
                {
                    Type = TakenActionType.CreateNew,
                    WialonAPIAction = WialonAPIAction.AddToWialon,
                    Description = $"تسجيل الوحدة ({unit.SNo}) على منصة ويلون."
                },
            WialonStateTask(unit, package)
        };

        return Task.FromResult(AllowActions(unit.UStatus, new List<SubscriptionAction>(), wactions));
    }

    // =====================================================================
    //  Wialon task helpers
    // =====================================================================

    /// <summary>
    /// BLogic LocalStatusVsWialonStatus: Active and ActiveGprs units are active on Wialon,
    /// ActiveHosting units are kept on Wialon but inactive.
    /// </summary>
    private static WialonTaskAction WialonStateTask(TrackingUnit unit, SubPackage package) => package switch
    {
        SubPackage.Active or SubPackage.ActiveGprs => new WialonTaskAction
        {
            Type = TakenActionType.CreateNew,
            WialonAPIAction = WialonAPIAction.ActivateOnWialon,
            Description = $"تفعيل الوحدة ({unit.SNo}) على منصة ويلون."
        },
        SubPackage.ActiveHosting => new WialonTaskAction
        {
            Type = TakenActionType.CreateNew,
            WialonAPIAction = WialonAPIAction.DeactivateOnWialon,
            Description = $"تعطيل الوحدة ({unit.SNo}) على منصة ويلون."
        },
        _ => throw new ArgumentOutOfRangeException(nameof(package), package, null)
    };

    private static WialonTaskAction RemoveTask(TrackingUnit unit) => new()
    {
        Type = TakenActionType.CreateNew,
        WialonAPIAction = WialonAPIAction.RemoveFromWialon,
        Description = $"حذف الوحدة ({unit.SNo}) من منصة ويلون."
    };
}
 
    
