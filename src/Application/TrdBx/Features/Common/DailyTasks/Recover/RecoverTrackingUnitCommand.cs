using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Recover;

public class RecoverTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.DailyTasks.RecoverUnit;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; } = false;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;
}

public class RecoverTrackingUnitCommandHandler : IRequestHandler<RecoverTrackingUnitCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public RecoverTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(RecoverTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (!(unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be Installed to Recover it."));
        }

        var asset = await context.TrackedAssets.Where(x => x.Id == (int)unit.TrackedAssetId!).FirstAsync();

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("استرجاع الوحدة ({0}) من الأصل ({1}).", unit.SNo, asset.GetCodeOrNo()),
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.Recover,
            CustomerId = (int)unit.CustomerId,
            SerDate = request.TsDate,
            IsDeserved = request.CreateDeservedServices,
            IsBilled = false,
            Amount = await _subscriptionServices.ServicPriceeResolverAsync(context,ServiceTask.Recover),

            Subscriptions = new List<Subscription>(),
            WialonTasks = new List<WialonTask>()
        };

        ApplyOutcome result;

        if (unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs)
        {
            var sresult = await _subscriptionServices.DeactivateAsync(unit, request.TsDate, price, cancellationToken);


            result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult);

            asset.IsAvailable = true;
            unit.UnitName = null;
            unit.UStatus = UStatus.Recovered;
            unit.TrackedAssetId = null;
            unit.InsMode = InsMode.Null;

            if (result.Status == ApplyStatus.Applied)
            {
                unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

                await context.SaveChangesAsync(cancellationToken);

                if (request.ApplyChangesOnWialon)
                        {
                            return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
                        }
                
                return await Result<int>.SuccessAsync(unit.Id); 
            }
            else
                return await Result<int>.FailureAsync(result.Reason ?? AppText.Get("Recover TrackingUnit Faild!"));
        } 
        else
        {
            // Checked before the status changes to Recovered below (it was checked after, so it never matched).
            if (unit.UStatus == UStatus.InstalledInactive && unit.IsOnWialon)
            {
                serviceLog.WialonTasks.Add(new WialonTask()
                {
                    TrackingUnitId = unit.Id,
                    WialonAPIAction = WialonAPIAction.RemoveFromWialon,
                    Description = string.Format("حذف الوحدة ({0}) من منصة ويلون.", unit.SNo),
                    ExcDate = request.TsDate,
                    IsExecuted = false,
                });
            }

            asset.IsAvailable = true;
            unit.UnitName = null;
            unit.UStatus = UStatus.Recovered;
            unit.TrackedAssetId = null;
            unit.InsMode = InsMode.Null;

            serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));

            context.ServiceLogs.Add(serviceLog);

            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

            if (await context.SaveChangesAsync(cancellationToken) > 0)
            {
                if (request.ApplyChangesOnWialon)
                {
                    return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
                }
                return await Result<int>.SuccessAsync(unit.Id);
            }
            else
                return await Result<int>.FailureAsync(AppText.Get("Recover TrackingUnit Faild!"));

        }
  
    }
}

