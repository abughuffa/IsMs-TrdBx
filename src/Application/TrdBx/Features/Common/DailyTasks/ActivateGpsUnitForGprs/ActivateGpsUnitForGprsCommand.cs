using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ActivateTrackingUnitForGprs;

public class ActivateTrackingUnitForGprsCommand :  ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    //[Display(Name = "InstallerId")] public string InstallerId { get; set; } = string.Empty;
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;

}

public class ActivateTrackingUnitForGprsCommandHandler : IRequestHandler<ActivateTrackingUnitForGprsCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;

    public ActivateTrackingUnitForGprsCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(ActivateTrackingUnitForGprsCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(x => x.Subscriptions).ThenInclude(s => s.ServiceLog).FirstAsync(cancellationToken) ?? throw new NotFoundException($"TrackingUnit with id: [{request.Id}] not found.");

        if (!(unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync("Tracking Unit status should be InstalledInactive, InstalledActive Or InstalledActiveHosting to Activate it for Gprs.");
        }

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);


        // var price = await GetCustomPriceAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        // var serviceNo = await GenerateSerialNoAsync(context, "ServiceLog", request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("تفعيل الوحدة ({0}) للتمديد .", unit.SNo),
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.ActivateUnitForGprs,
            CustomerId = (int)unit.CustomerId,
            SerDate = request.TsDate,
            Amount = 0.0m,
            IsDeserved = true,
            IsBilled = false,
            Subscriptions = [],
            WialonTasks = []
        };

        // await ActivateGprsAsync(unit, serviceLog, request.TsDate, price, cancellationToken);

        // if (serviceLog.Subscriptions.Count == 0) serviceLog.IsDeserved = false;

        var sresult = await _subscriptionServices.ActivateGprsAsync(unit, request.TsDate, price, cancellationToken);

        if (sresult.Unit.SubscriptionActions.Count() == 0) serviceLog.IsDeserved = false;

        // serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));

        // context.ServiceLogs.Add(serviceLog);

        // unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

        if (request.ApplyChangesToDatabase)
        {
            var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog,sresult);

            // serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));

            // context.ServiceLogs.Add(serviceLog);

            // unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

            // var result = await context.SaveChangesAsync(cancellationToken);

            if (result.Status == ApplyStatus.Applied)
            {
                if (request.ApplyChangesOnWialon)
                        {
                            //ExcuteRegistredTasks Here
                            return await Result<int>.SuccessAsync(unit.Id);
                        }
                
                return await Result<int>.SuccessAsync(unit.Id); 
            }
            else
                return await Result<int>.FailureAsync("Activate For Gprs TrackingUnit Faild!");
        }
        else
            return await Result<int>.FailureAsync("Activate For Gprs TrackingUnit Faild!");






    }
}

