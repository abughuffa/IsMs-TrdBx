using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Application.Common.Services;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RecoverSim;

public class RecoverSimCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.DailyTasks.RecoverSim;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;


    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;


}

public class RecoverSimCommandHandler : IRequestHandler<RecoverSimCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;

    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public RecoverSimCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(RecoverSimCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (unit.UStatus == UStatus.InstalledActive || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActiveHosting)
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status shouldn't Installed active to procced"));
        }

        if (unit.SimCardId is null)
        {
            return await Result<int>.FailureAsync(AppText.Get("This Tracking Unit has not a Sim card installed you can recover it"));
        }

        var sim = await context.SimCards.Where(x => x.Id == unit.SimCardId).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("SimCard with id: [{0}] not found.", unit.SimCardId));

        sim.SStatus = SStatus.Recovered;

        sim.AddDomainEvent(new SimCardUpdatedEvent(sim));

        //*****************************
        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var serviceLog = new ServiceLog()
        {
            Description = string.Format("استرجاع شريحة الاتصال ({0}) من الوحدة ({1}).", sim.SimCardNo, unit.SNo),
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.RecoverSimCard,
            CustomerId = (int)unit.CustomerId,
            SerDate = request.TsDate,
            IsDeserved = false,
            IsBilled = false,
            Amount = 0.0m,
            Subscriptions = new List<Subscription>(),
            WialonTasks = new List<WialonTask>()
        };

        if (unit.IsOnWialon)
        serviceLog.WialonTasks.Add(new WialonTask()
                    {
                        TrackingUnitId = unit.Id,
                        WialonAPIAction = WialonAPIAction.UpdateOnWialon,
                        Description = string.Format("حدث بيانات الوحدة ({0}) على منصة ويلون.", unit.SNo),
                        ExcDate = request.TsDate,
                        IsExecuted = false,
                    });
        //*****************************

        serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));

        context.ServiceLogs.Add(serviceLog);
        
        unit.SimCardId = null;
        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

        var result = await context.SaveChangesAsync(cancellationToken);
        if (result > 0)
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

