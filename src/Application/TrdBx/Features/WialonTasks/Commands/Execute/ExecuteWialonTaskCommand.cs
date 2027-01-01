using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ActivateTrackingUnit;
using CleanArchitecture.Blazor.Application.Features.WialonTasks.Caching;
using CleanArchitecture.Blazor.Domain.Enums;


namespace CleanArchitecture.Blazor.Application.Features.WialonTasks.Commands.Execute;

public class ExecuteWialonTaskCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.WialonTasks.Execute;

    public int Id { get; set; }
    public DateOnly ExcDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    /// <summary>False only records the task as done by hand on Wialon; nothing is sent to it.</summary>
    public bool ApplyChangesToWialon { get; set; } = true;
    public string CacheKey => WialonTaskCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => [.. WialonTaskCacheKey.Tags, .. TrackingUnitCacheKey.Tags];
    public ExecuteWialonTaskCommand()
    {

    }
}

public class ExecuteWialonTaskCommandHandler :
             IRequestHandler<ExecuteWialonTaskCommand, Result<int>>

{

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;
    public ExecuteWialonTaskCommandHandler(
        IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor)
    {
        _dbContextFactory = dbContextFactory;
        _wialonTaskExecutor = wialonTaskExecutor;
    }


    public async ValueTask<Result<int>> Handle(ExecuteWialonTaskCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var item = await context.WialonTasks.Where(x => x.Id == request.Id).FirstOrDefaultAsync(cancellationToken);
        if (item == null) return await Result<int>.FailureAsync(AppText.Get("This is Registred Task is not exist!!"));
        if (item.IsExecuted) return await Result<int>.FailureAsync(AppText.Get("This is Registred Task is already executed!"));
        if (item.ExcDate > request.ExcDate) return await Result<int>.FailureAsync(AppText.Get("This is Registred Task is defered!"));

        var oldItems = await context.WialonTasks.Where(x =>
        x.TrackingUnitId == item.TrackingUnitId &&
        x.Id < item.Id &&
        x.IsExecuted == false &&
        !(x.ExcDate > item.ExcDate)).ToListAsync(cancellationToken);

        if (oldItems.Count != 0) return await Result<int>.FailureAsync(AppText.Get("For this unit, Execute the older Wialon Tasks first!"));


        if (request.ApplyChangesToWialon)
        {
            // Call the Wialon API; the executor marks the task executed and updates the unit.
            var report = await _wialonTaskExecutor.ExecuteTaskAsync(item.Id, cancellationToken);
            return report.Succeeded
                ? await Result<int>.SuccessAsync(report.Executed)
                : await Result<int>.FailureAsync(report.Errors);
        }

        // The change was made on Wialon by hand: only record it locally.
        var unit = await context.TrackingUnits.FirstAsync(u => u.Id == item.TrackingUnitId, cancellationToken);

        switch (item.WialonAPIAction)
        {
            case WialonAPIAction.CheckOnWialon:
            case WialonAPIAction.UpdateOnWialon:
            case WialonAPIAction.UpdateUnitPhoneOnWialon:
            case WialonAPIAction.SwitchSubUnitGroupOnWialon:
                break;
            case WialonAPIAction.AddToWialon:
                unit.IsOnWialon = true;
                break;
            case WialonAPIAction.ActivateOnWialon:
                unit.WStatus = WStatus.Active;
                break;
            case WialonAPIAction.DeactivateOnWialon:
                unit.WStatus = WStatus.Inactive;
                break;
            case WialonAPIAction.RemoveFromWialon:
                unit.IsOnWialon = false;
                unit.WStatus = null;
                unit.WUnitId = null;
                break;
            default:
                return await Result<int>.FailureAsync(AppText.Get("This Registred Task has no Wialon action!"));
        }

        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

        item.IsExecuted = true;
        item.ExcDate = request.ExcDate; // the date it was done on Wialon
        item.AddDomainEvent(new WialonTaskUpdatedEvent(item));

        var result = await context.SaveChangesAsync(cancellationToken);
        return await Result<int>.SuccessAsync(result);
    }
}
