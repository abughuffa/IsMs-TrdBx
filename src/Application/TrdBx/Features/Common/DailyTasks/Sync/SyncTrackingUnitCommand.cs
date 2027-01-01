using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Sync;

/// <summary>
/// BLogic DailyTaskCommands "Sync Unit": brings the unit's Wialon object in line with the local
/// record (device, SIM phone, name, account, unit groups and active state). Uses no
/// SubscriptionServices method and is not a billable service.
/// </summary>
public class SyncTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.SyncUnit;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;
    public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;
}

public class SyncTrackingUnitCommandHandler : IRequestHandler<SyncTrackingUnitCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public SyncTrackingUnitCommandHandler(
        IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
        _dbContextFactory = dbContextFactory;
        _wialonTaskExecutor = wialonTaskExecutor;
        _subscriptionServices = subscriptionServices;
    }

    public async ValueTask<Result<int>> Handle(SyncTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (unit is null)
            return await Result<int>.FailureAsync(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        // BLogic LocalStatusVsWialonStatus: only these statuses are on Wialon. InstalledInactive
        // (and every other status) is not, so it cannot be synced.
        if (unit.UStatus is not (UStatus.InstalledActive or UStatus.InstalledActiveGprs or UStatus.InstalledActiveHosting))
            return await Result<int>.FailureAsync(
                AppText.Get("Tracking Unit status should be InstalledActive, InstalledActiveGprs or InstalledActiveHosting to sync it with Wialon."));

        if (unit.CustomerId is not int customerId)
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit {0} has no customer.", unit.SNo));

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("مزامنة بيانات الوحدة ({0}) مع منصة ويلون.", unit.SNo),
            ServiceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate),
            ServiceTask = ServiceTask.SyncUnit,
            CustomerId = customerId,
            SerDate = request.TsDate,
            Amount = 0.0m,
            IsDeserved = false,
            IsBilled = false,
            Subscriptions = [],
            WialonTasks =
            [
                new WialonTask
                {
                    TrackingUnitId = unit.Id,
                    WialonAPIAction = WialonAPIAction.UpdateOnWialon,
                    Description = string.Format("تحديث بيانات الوحدة ({0}) على منصة ويلون.", unit.SNo),
                    ExcDate = request.TsDate,
                    IsExecuted = false,
                },
                // Also set the active state the package needs (ActiveHosting = inactive on Wialon).
                new WialonTask
                {
                    TrackingUnitId = unit.Id,
                    WialonAPIAction = unit.UStatus == UStatus.InstalledActiveHosting
                        ? WialonAPIAction.DeactivateOnWialon
                        : WialonAPIAction.ActivateOnWialon,
                    Description = unit.UStatus == UStatus.InstalledActiveHosting
                        ? string.Format("تعطيل الوحدة ({0}) على منصة ويلون.", unit.SNo)
                        : string.Format("تفعيل الوحدة ({0}) على منصة ويلون.", unit.SNo),
                    ExcDate = request.TsDate,
                    IsExecuted = false,
                }
            ]
        };

        serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));
        context.ServiceLogs.Add(serviceLog);

        if (await context.SaveChangesAsync(cancellationToken) <= 0)
            return await Result<int>.FailureAsync(AppText.Get("Sync TrackingUnit Faild!"));

        if (!request.ApplyChangesOnWialon)
            return await Result<int>.SuccessAsync(unit.Id);

        return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
    }
}
