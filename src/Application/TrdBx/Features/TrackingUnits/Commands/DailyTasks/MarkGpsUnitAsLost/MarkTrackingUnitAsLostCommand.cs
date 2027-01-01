using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Application.Common.Services;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.MarkTrackingUnitAsLost;

public class MarkTrackingUnitAsLostCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.MarkAsLost;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "CreateDeservedServices")] public bool CreateDeservedServices { get; set; } = false;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;

}

public class MarkTrackingUnitAsLostCommandHandler : IRequestHandler<MarkTrackingUnitAsLostCommand, Result<int>>
{
        private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public MarkTrackingUnitAsLostCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(MarkTrackingUnitAsLostCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);


        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(x => x.Subscriptions).ThenInclude(s => s.ServiceLog).FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));


        //var unit = await _context.TrackingUnits.Where(x => x.Id == request.Id).FirstOrDefaultAsync() ?? throw new NotFoundException($"TrackingUnit with id: [{request.Id}] not found.");

        // BLogic DailyTasks: Mark As Lost is allowed for installed units only.
        if (!(unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveGprs
              || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledInactive))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be Installed to mark it as Lost."));
        }

        var asset = await context.TrackedAssets.Where(x => x.Id == (int)unit.TrackedAssetId).FirstAsync();

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("تعيين كمفقود - بتنفيذ اجراء استرجاع الوحدة ({0}) من الأصل ({1}).", unit.SNo, asset.TrackedAssetNo),
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.StatusUpdate,
            CustomerId = (int)unit.CustomerId,
            SerDate = request.TsDate,
            IsDeserved = request.CreateDeservedServices,
            IsBilled = false,
            Amount = 0.0m,
            Subscriptions = new List<Subscription>(),
            WialonTasks = new List<WialonTask>()
        };

        ApplyOutcome result;

        if (unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs)
        {
            serviceLog.Amount = 0.0m;

            var sresult = await _subscriptionServices.DeactivateAsync(unit, request.TsDate, price, cancellationToken);

            result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult);

            asset.IsAvailable = true;

            unit.UnitName = null;
            unit.UStatus = UStatus.Lost;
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
                return await Result<int>.FailureAsync(AppText.Get("Deactivate TrackingUnit Faild!"));
        } 
        else
        {
            asset.IsAvailable = true;

            unit.UnitName = null;
            unit.UStatus = UStatus.Lost;
            unit.TrackedAssetId = null;
            unit.InsMode = InsMode.Null;

            if (unit.IsOnWialon)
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
            // A Lost unit is not on Wialon (LocalStatusVsWialonStatus), so there is nothing to check.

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
                return await Result<int>.FailureAsync(AppText.Get("Replacing Sim Card for TrackingUnit Faild!"));

        }
    }
}

