using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Recover;

public class RecoverTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; } = false;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
}

public class RecoverTrackingUnitCommandHandler : IRequestHandler<RecoverTrackingUnitCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public RecoverTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(RecoverTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstAsync() ?? throw new NotFoundException($"TrackingUnit with id: [{request.Id}] not found.");

        if (!(unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync("Tracking Unit status should be Installed to Recover it.");
        }

        var asset = await context.TrackedAssets.Where(x => x.Id == (int)unit.TrackedAssetId!).FirstAsync();

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("استرجاع الوحدة ({0}) من الأصل ({1}).", unit.SNo, asset.TrackedAssetNo),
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

            //sresult.Unit.NewStatus = UStatus.Recovered;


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
                            await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken);
                            return await Result<int>.SuccessAsync(unit.Id);
                        }
                
                return await Result<int>.SuccessAsync(unit.Id); 
            }
            else
                return await Result<int>.FailureAsync("Deactivate TrackingUnit Faild!");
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
                    await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken);
                }
                return await Result<int>.SuccessAsync(unit.Id);
            }
            else
                return await Result<int>.FailureAsync("Replacing Sim Card for TrackingUnit Faild!");

        }
  
    }
}

