using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ActivateTrackingUnit;

public class ActivateTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    //[Display(Name = "InstallerId")] public string InstallerId { get; set; } = string.Empty;
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
}
public class ActivateTrackingUnitCommandHandler : IRequestHandler<ActivateTrackingUnitCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;

    public ActivateTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _subscriptionServices = subscriptionServices;
    }


    public async ValueTask<Result<int>> Handle(ActivateTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(x => x.Subscriptions).ThenInclude(s => s.ServiceLog).FirstAsync(cancellationToken) ?? throw new NotFoundException($"TrackingUnit with id: [{request.Id}] not found.");

        if (!(unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync("Tracking Unit status should be InstalledInactive, InstalledActiveGprs Or InstalledActiveHosting to Activate it.");
        }

        // var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        // var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("تفعيل الوحدة ({0}) بشكل كامل .", unit.SNo),
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.ActivateUnit,
            CustomerId = (int)unit.CustomerId,
            SerDate = request.TsDate,
            Amount = 0.0m,
            IsDeserved = true,
            IsBilled = false,
            Subscriptions = [],
            WialonTasks = []
        };

        var sresult = await _subscriptionServices.ActivateAsync(unit, request.TsDate, price, cancellationToken);

        // if (sresult.Unit.TakenActions.Count() == 0) serviceLog.IsDeserved = false;

        // var sresult = await _subscriptionServices.ActivateAsync(unit, serviceLog, request.TsDate, price, cancellationToken);

        // if (sresult.Unit.TakenActions.Count() == 0) serviceLog.IsDeserved = false;

        if (request.ApplyChangesToDatabase)
        {

           var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog,sresult);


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
                return await Result<int>.FailureAsync("Activate TrackingUnit Faild!");
        }
        else
            return await Result<int>.FailureAsync("Activate TrackingUnit Faild!");

    }
}

