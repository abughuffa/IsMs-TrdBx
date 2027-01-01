using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.DeactivateTrackingUnit;

public class DeactivateTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.DailyTasks.DeactivateUnit;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;
}
public class DeactivateTrackingUnitCommandHandler : IRequestHandler<DeactivateTrackingUnitCommand, Result<int>>
{


    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;

    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public DeactivateTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(DeactivateTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(x => x.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync(cancellationToken: cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (!(unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActive))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be InstalledActive, InstalledActiveGprs Or InstalledActiveHosting to Deactivate it."));
        }

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);
        
        var serviceLog = new ServiceLog()
            {
                Description = string.Format("إلغاء تفعيل الوحدة ({0}).", unit.SNo),
                ServiceNo = serviceNo,
                ServiceTask = ServiceTask.DeactivateUnit,
                CustomerId = (int)unit.CustomerId,
                SerDate = request.TsDate,
                Amount = 0.0m,
                IsDeserved = true,
                IsBilled = false,
                Subscriptions = [],
                WialonTasks = []
            };

        var sresult = await _subscriptionServices.DeactivateAsync(unit, request.TsDate, price, cancellationToken);

        if (sresult.Unit.SubscriptionActions.Count() == 0) serviceLog.IsDeserved = false;

        if (request.ApplyChangesToDatabase)
        {
        var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult, cancellationToken);


        if (result.Status == ApplyStatus.Applied)

        {
            if (request.ApplyChangesOnWialon)
                    {
                        return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
                    }
            
            return await Result<int>.SuccessAsync(unit.Id); 
        }
        else
            //return await Result<int>.FailureAsync("Install TrackingUnit Faild!");
            return await Result<int>.FailureAsync(result.Reason ?? AppText.Get("Deactivate TrackingUnit Faild!"));
        }
        else
              return await Result<int>.SuccessAsync(unit.Id); //return report instead

        // if (request.ApplyChangesToDatabase)
        // {
        //     var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult);

        //     if (result.Status == ApplyStatus.Applied)
        //     {
        //         if (request.ApplyChangesOnWialon)
        //                 {
        //                     return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
        //                 }
                
        //         return await Result<int>.SuccessAsync(unit.Id); 
        //     }
        //     else
        //         return await Result<int>.FailureAsync("Deactivate TrackingUnit Faild!");
        // }
        // else
        //     return await Result<int>.FailureAsync("Deactivate TrackingUnit Faild!");



    }
}

