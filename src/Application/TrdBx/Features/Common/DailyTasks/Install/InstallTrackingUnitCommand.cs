using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.MarkTrackingUnitAsDamaged;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Install;

public class InstallTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.DailyTasks.InstallUnit;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "SimCardId")] public int SimCardId { get; set; }
    [Display(Name = "TrackedAssetId")] public int TrackedAssetId { get; set; }
    [Display(Name = "CustomerId")] public int CustomerId { get; set; }
    [Display(Name = "SubPackage")] public SubPackage SubPackage { get; set; } = SubPackage.Active;
    [Display(Name = "InsMode")] public InsMode InsMode { get; set; } = InsMode.Advanced;
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; } = true;
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;




}

public class InstallTrackingUnitCommandHandler : IRequestHandler<InstallTrackingUnitCommand, Result<int>>
{
  private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public InstallTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(InstallTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).Where(x => x.Id == request.Id).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (!(unit.UStatus == UStatus.New || unit.UStatus == UStatus.Reserved || unit.UStatus == UStatus.Used))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be New, Reserved or used to procced"));
        }

        if (unit.UStatus == UStatus.New || unit.UStatus == UStatus.Reserved)
        {
            unit.Subscriptions = new List<Subscription>();
        }

        var sim = await context.SimCards.FindAsync(new object[] { request.SimCardId }, cancellationToken) ?? throw new NotFoundException(AppText.Get("SimCard with id: [{0}] not found.", request.SimCardId));

        var asset = await context.TrackedAssets.FindAsync(new object[] { request.TrackedAssetId }, cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackedAsset with id: [{0}] not found.", request.TrackedAssetId));

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)request.CustomerId, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);


        var serviceLog = new ServiceLog()
        {
            ServiceNo = serviceNo,
            CustomerId = (int)request.CustomerId,
            SerDate = request.TsDate,
            IsBilled = false,
            Subscriptions = [],
            WialonTasks = []
        };

        switch (unit.UStatus)
        {
            case UStatus.Used:
                {
                    serviceLog.ServiceTask = ServiceTask.ReInstall;
                    serviceLog.Description = string.Format("إعادة تركيب الوحدة المستعملة ({0}) في الأصل ({1}).", unit.SNo, asset.GetCodeOrNo());
                    serviceLog.IsDeserved = request.CreateDeservedServices;
                    serviceLog.Amount = await _subscriptionServices.ServicPriceeResolverAsync(context,ServiceTask.ReInstall);

                    unit.CustomerId = request.CustomerId;

                    if (unit.SimCardId != null && sim.Id != unit.SimCardId)
                    {
                        var oldSimCard = context.SimCards.Where(a => a.Id == (int)unit.SimCardId).First();
                        oldSimCard.SStatus = SStatus.Recovered; //Set as Recovered
                        oldSimCard.AddDomainEvent(new SimCardUpdatedEvent(oldSimCard));
                    }
                    break;
                }
            case UStatus.New:
            case UStatus.Reserved:
                {
                    serviceLog.ServiceTask = ServiceTask.Install;
                    serviceLog.Description = string.Format("تركيب الوحدة الجديدة ({0}) في الأصل ({1}).", unit.SNo, asset.GetCodeOrNo());
                    serviceLog.IsDeserved = true;

                    serviceLog.Amount = price.Price;

                    unit.WryDate = request.TsDate.AddYears(1);
                    unit.CustomerId = request.CustomerId;
                    break;
                }
        }

        sim.SStatus = SStatus.Installed;
        sim.AddDomainEvent(new SimCardUpdatedEvent(sim));

        asset.IsAvailable = false;
        asset.AddDomainEvent(new TrackedAssetUpdatedEvent(asset));

        unit.UnitName = asset.GetCodeOrNo();
        unit.TrackedAssetId = request.TrackedAssetId;
        unit.SimCardId = request.SimCardId;
        unit.InsMode = request.InsMode;



        var sresult = request.SubPackage switch
        {
            SubPackage.Active        => await _subscriptionServices.ActivateAsync(unit, request.TsDate, price, cancellationToken),
            SubPackage.ActiveHosting => await _subscriptionServices.ActivateHostingAsync(unit, request.TsDate, price, cancellationToken),
            SubPackage.ActiveGprs    => await _subscriptionServices.ActivateGprsAsync(unit, request.TsDate, price, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(request.SubPackage))
        };


        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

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
            return await Result<int>.FailureAsync(result.Reason ?? AppText.Get("Install TrackingUnit Faild!"));
        }
        else
              return await Result<int>.SuccessAsync(unit.Id); //return report instead
    }
}
