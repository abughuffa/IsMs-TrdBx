using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;


namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Transfer;

public class TransferTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "SimCardId")] public int SimCardId { get; set; }
    [Display(Name = "TrackedAssetId")] public int TrackedAssetId { get; set; }
    [Display(Name = "CustomerId")] public int CustomerId { get; set; }
    [Display(Name = "SubPackage")] public SubPackage SubPackage { get; set; } = SubPackage.Active;
    [Display(Name = "InsMode")] public InsMode InsMode { get; set; }
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; } = true;
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;

}

public class TransferTrackingUnitCommandHandler : IRequestHandler<TransferTrackingUnitCommand, Result<int>>
{


    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public TransferTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(TransferTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        // BLogic DailyTasks: Transfer is allowed for every installed status.
        if (!(unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveGprs
              || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be Installed to Transfer it"));
        }

        var sim = await context.SimCards.FindAsync(new object[] { request.SimCardId }, cancellationToken) ?? throw new NotFoundException(AppText.Get("SimCard with id: [{0}] not found.", request.SimCardId));

        var asset = await context.TrackedAssets.FindAsync(new object[] { request.TrackedAssetId }, cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackedAsset with id: [{0}] not found.", request.TrackedAssetId));

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, request.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.Transfer,
            CustomerId = request.CustomerId,
            SerDate = request.TsDate,
            IsBilled = false,
            Amount = await _subscriptionServices.ServicPriceeResolverAsync(context,ServiceTask.Check),

            Subscriptions = [],
            WialonTasks = []
        };

        if (unit.SimCardId != null && sim.Id != unit.SimCardId)
        {
            var oldSimCard = context.SimCards.Where(a => a.Id == (int)unit.SimCardId).FirstOrDefault();
            oldSimCard!.SStatus = SStatus.Recovered; //Set as Recovered
            oldSimCard.AddDomainEvent(new SimCardUpdatedEvent(oldSimCard));

            sim.SStatus = SStatus.Installed; //Set as Installed
            sim.AddDomainEvent(new SimCardUpdatedEvent(sim));
        }


        var oasset = context.TrackedAssets.Where(a => a.Id == (int)unit.TrackedAssetId!).FirstOrDefault();

        oasset!.IsAvailable = true;

        oasset.AddDomainEvent(new TrackedAssetUpdatedEvent(oasset));

        serviceLog.Description = string.Format("نقل الوحدة ({0}) من الاصل ({1}) إلى الاصل ({2}).", unit.SNo, oasset.TrackedAssetNo, asset.TrackedAssetNo);
        serviceLog.IsDeserved = request.CreateDeservedServices;


        asset.IsAvailable = false;
        asset.AddDomainEvent(new TrackedAssetUpdatedEvent(asset));

        unit.UnitName = asset.TrackedAssetCode;
        unit.CustomerId = request.CustomerId;
        unit.TrackedAssetId = request.TrackedAssetId;
        unit.SimCardId = request.SimCardId;
        unit.InsMode = request.InsMode;

        // Keeping the same package is "Not Allowed / Nothing to do" for the Activate methods,
        // so it must not go through them: the subscriptions stay, only Wialon is updated.
        var keepsPackage = unit.UStatus == Packages.StatusOf(request.SubPackage);

        var sresult = keepsPackage
            ? await _subscriptionServices.KeepPackageAsync(unit, cancellationToken)
            : request.SubPackage switch
        {
            SubPackage.Active        => await _subscriptionServices.ActivateAsync(unit, request.TsDate, price, cancellationToken),
            SubPackage.ActiveHosting => await _subscriptionServices.ActivateHostingAsync(unit, request.TsDate, price, cancellationToken),
            SubPackage.ActiveGprs    => await _subscriptionServices.ActivateGprsAsync(unit, request.TsDate, price, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(request.SubPackage))
        };


        //var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult, cancellationToken);


        // if (result.Status == ApplyStatus.Applied)

        // {
        //     if (request.ApplyChangesOnWialon)
        //             {
        //                 return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
        //             }
            
        //     return await Result<int>.SuccessAsync(unit.Id); 
        // }
        // else
        //     return await Result<int>.FailureAsync(result.Reason ?? "Transfer TrackingUnit Faild!");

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
            return await Result<int>.FailureAsync(result.Reason ?? AppText.Get("Transfer TrackingUnit Faild!"));
        }
        else
              return await Result<int>.SuccessAsync(unit.Id); //return report instead

    }
}

