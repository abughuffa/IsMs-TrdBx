using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Replace;

public class ReplaceTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.DailyTasks.ReplaceUnit;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "SUnitId")] public int SUnitId { get; set; }
    [Display(Name = "SimCardId")] public int SimCardId { get; set; } = 0;
    [Display(Name = "CustomerId")] public int CustomerId { get; set; }
    [Display(Name = "SubPackage")] public SubPackage SubPackage { get; set; } = SubPackage.Active;
    [Display(Name = "InsMode")] public InsMode InsMode { get; set; }
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; }
    [Display(Name = "IsTampred")] public bool IsTampred { get; set; }
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;

    

}

public class ReplaceTrackingUnitCommandHandler : IRequestHandler<ReplaceTrackingUnitCommand, Result<int>>
{
  private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public ReplaceTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }



    public async ValueTask<Result<int>> Handle(ReplaceTrackingUnitCommand request, CancellationToken cancellationToken)
    {
         await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var runit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (!(runit.UStatus == UStatus.InstalledActive || runit.UStatus == UStatus.InstalledActiveHosting || runit.UStatus == UStatus.InstalledActiveGprs || runit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be Installed to procced"));
        }

        var sunit = await context.TrackingUnits.Where(x => x.Id == request.SUnitId).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.SUnitId));

        if (!(sunit.UStatus == UStatus.New || sunit.UStatus == UStatus.Reserved || sunit.UStatus == UStatus.Used))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be New/Reserved or used to procced"));
        }

        if (sunit.UStatus == UStatus.New || sunit.UStatus == UStatus.Reserved)
        {
            sunit.Subscriptions = new List<Subscription>();
        }

        sunit.CustomerId = request.CustomerId;

        var sim = await context.SimCards.FindAsync(new object[] { request.SimCardId }, cancellationToken) ?? throw new NotFoundException(AppText.Get("SimCard with id: [{0}] not found.", request.SimCardId));

        var asset = await context.TrackedAssets.FindAsync(new object[] { runit.TrackedAssetId! }, cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackedAsset with id: [{0}] not found.", runit.TrackedAssetId));

        var sprice = await _subscriptionServices.PriceResolverForCustomerAsync(context, request.CustomerId!, sunit.TrackingUnitModelId);

        var rprice = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)runit.CustomerId!, runit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);


        List<CPrice> prices = new() { rprice, sprice };

        var tampred = request.IsTampred;  //IsTampred
        var replacedWarrenty = runit.WryDate < request.TsDate; //Replaced Unit Warrenty
        var selectedWarrenty = sunit.WryDate is null ? true : sunit.WryDate <= request.TsDate ? true : false; //Selected Unit Warrenty

        var isDeserved = !replacedWarrenty || selectedWarrenty;
        var newReplacedWarrenty = replacedWarrenty && selectedWarrenty;
        var newSelectedWarrenty = !tampred && replacedWarrenty && selectedWarrenty;

        //var serviceNo = await GenerateSerialNoAsync(context, "ServiceLog", request.TsDate);

        var serviceLog = new ServiceLog()
        {
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.Replace,
            CustomerId = request.CustomerId,
            SerDate = request.TsDate,
            IsDeserved = isDeserved,
            IsBilled = false,
            Subscriptions = new List<Subscription>(),
            WialonTasks = new List<WialonTask>()
        };

        switch (sunit.UStatus)
        {
            case UStatus.Used:
                {
                    serviceLog.Description = string.Format("استبدال الوحدة ({0}) بالوحدة المستعملة ({1}) للأصل ({2})", runit.SNo, sunit.SNo, asset.GetCodeOrNo());
                    serviceLog.Amount = await _subscriptionServices.ServicPriceeResolverAsync(context, ServiceTask.Replace);

                    sunit.WryDate = newSelectedWarrenty ? request.TsDate : sunit.WryDate;

                    if (sunit.SimCardId != null && sim.Id != sunit.SimCardId)
                    {
                        var oldSimCard = context.SimCards.Where(a => a.Id == (int)sunit.SimCardId).FirstOrDefault();
                        oldSimCard!.SStatus = SStatus.Recovered; //Set as Recovered
                        oldSimCard.AddDomainEvent(new SimCardUpdatedEvent(oldSimCard));
                    }

                    break;
                }
            case UStatus.Reserved:
            case UStatus.New:
                {
                    serviceLog.Description = string.Format("استبدال الوحدة ({0}) بالوحدة الجديدة ({1}) للأصل ({2})", runit.SNo, sunit.SNo, asset.GetCodeOrNo());
                    sunit.WryDate = newSelectedWarrenty ? request.TsDate : request.TsDate.AddYears(1);

                    serviceLog.Amount = sprice.Price;
                    break;
                }
        }


        var rresult = await _subscriptionServices.MergeSubscriptionsAsync(runit,sunit, request.TsDate, prices, request.SubPackage, cancellationToken);

        if (runit.SimCardId != null && sim.Id == runit.SimCardId)
        {
            runit.SimCardId = null;
        }

        runit.UnitName = null;
        runit.TrackedAssetId = null;
        runit.InsMode = InsMode.Null;
        runit.WryDate = newReplacedWarrenty ? request.TsDate : runit.WryDate;
        runit.AddDomainEvent(new TrackingUnitUpdatedEvent(runit));

        sim.SStatus = SStatus.Installed;
        sim.AddDomainEvent(new SimCardUpdatedEvent(sim));

        sunit.UnitName = asset.GetCodeOrNo();
        sunit.TrackedAssetId = asset.Id;
        sunit.SimCardId = request.SimCardId;
        sunit.InsMode = request.InsMode;
        sunit.AddDomainEvent(new TrackingUnitUpdatedEvent(sunit));



        // var result = await _subscriptionServices.ApplyMergeAsync(context, runit, sunit, serviceLog, rresult, cancellationToken);



        // if (result.Status == ApplyStatus.Applied)

        // {
        //     if (request.ApplyChangesOnWialon)
        //             {
        //                 return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(sunit.Id);
        //             }
            
        //     return await Result<int>.SuccessAsync(sunit.Id); 
        // }
        // else
        //     return await Result<int>.FailureAsync(result.Reason ?? "Replace TrackingUnit Faild!");


         if (request.ApplyChangesToDatabase)
        {
        var result = await _subscriptionServices.ApplyMergeAsync(context, runit, sunit, serviceLog, rresult, cancellationToken);


        if (result.Status == ApplyStatus.Applied)

        {
            if (request.ApplyChangesOnWialon)
                    {
                        return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(sunit.Id);
                    }
            
            return await Result<int>.SuccessAsync(sunit.Id); 
        }
        else
            return await Result<int>.FailureAsync(result.Reason ?? AppText.Get("Replace TrackingUnit Faild!"));
            
        }
        else
         return await Result<int>.SuccessAsync(sunit.Id); //return report instead

    }
}

