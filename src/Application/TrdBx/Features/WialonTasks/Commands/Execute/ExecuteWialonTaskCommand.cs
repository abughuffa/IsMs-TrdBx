using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ActivateTrackingUnit;
using CleanArchitecture.Blazor.Application.Features.WialonTasks.Caching;
using CleanArchitecture.Blazor.Domain.Enums;


namespace CleanArchitecture.Blazor.Application.Features.WialonTasks.Commands.Execute;

public class ExecuteWialonTaskCommand : ICacheInvalidatorRequest<Result<int>>
{
    public int Id { get; set; }
    public DateOnly ExcDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    public bool ApplyChangesToWialon { get; set; } = false;
    public string CacheKey => WialonTaskCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => WialonTaskCacheKey.Tags;
    public ExecuteWialonTaskCommand()
    {

    }
}

public class ExecuteWialonTaskCommandHandler :
             IRequestHandler<ExecuteWialonTaskCommand, Result<int>>

{

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialonService;
    public ExecuteWialonTaskCommandHandler(
        IApplicationDbContextFactory dbContextFactory,IWialonService wialonService)
    {
        _dbContextFactory = dbContextFactory;
        _wialonService = wialonService;
    }


    public async ValueTask<Result<int>> Handle(ExecuteWialonTaskCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var item = await context.WialonTasks.Where(x => x.Id == request.Id).FirstOrDefaultAsync(cancellationToken);
        if (item == null) return await Result<int>.FailureAsync("This is Registred Task is not exist!!");
        if (item.IsExecuted) return await Result<int>.FailureAsync("This is Registred Task is already executed!");
        if (item.ExcDate > request.ExcDate) return await Result<int>.FailureAsync("This is Registred Task is defered!");

        var oldItems = await context.WialonTasks.Where(x =>
        x.TrackingUnitId == item.TrackingUnitId &&
        x.Id < item.Id &&
        x.IsExecuted == false &&
        !(x.ExcDate > item.ExcDate)).ToListAsync(cancellationToken);

        if (oldItems.Count != 0) return await Result<int>.FailureAsync("For this unit, Execute the older Wialon Tasks first!");


        //Execute Wialon Task

        var APIExecuationSuccessed = false;

        switch (item.WialonAPIAction)
            {
                case WialonAPIAction.CheckOnWialon:
                    {
                         APIExecuationSuccessed = true;
                    if (request.ApplyChangesToWialon)
                        {
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }
                case WialonAPIAction.AddToWialon:
                    {
                    var unit = context.TrackingUnits.Include(u => u.Customer.Parent)
                        .Include(u=>u.TrackingUnitModel)
                        .Where(u => u.Id == item.TrackingUnitId).FirstAsync().Result;
                    if (request.ApplyChangesToWialon)
                        {
                            APIExecuationSuccessed = await AddToWialon(unit);
                        }
                        else
                        {
                            
                            unit.IsOnWialon = true;
                            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }
                case WialonAPIAction.ActivateOnWialon:
                    {
                    var unit = context.TrackingUnits.Where(u => u.Id == item.TrackingUnitId).FirstAsync().Result;
                    if (request.ApplyChangesToWialon)
                        {
                            APIExecuationSuccessed = await ActivateOnWialon(unit);
                        }
                        else
                        {
                            
                            unit.WStatus = WStatus.Active;
                            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }
                case WialonAPIAction.DeactivateOnWialon:
                    {
                    var unit = context.TrackingUnits.Where(u => u.Id == item.TrackingUnitId).FirstAsync().Result;
                    if (request.ApplyChangesToWialon)
                        {
                            APIExecuationSuccessed = await DeactivateOnWialon(unit);
                        }
                        else
                        {
                            
                            unit.WStatus = WStatus.Inactive;
                            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }
                case WialonAPIAction.RemoveFromWialon:
                    {
                    var unit = context.TrackingUnits.Where(u => u.Id == item.TrackingUnitId).FirstAsync().Result;
                    if (request.ApplyChangesToWialon)
                        {
                            APIExecuationSuccessed = await RemoveFromWialon(unit);
                        }
                        else
                        {
                           
                            unit.IsOnWialon = false;
                            unit.WStatus = null;
                            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }
                case WialonAPIAction.UpdateOnWialon:
                {
                    var unit = context.TrackingUnits.Include(u => u.SimCard).Where(u => u.Id == item.TrackingUnitId).FirstAsync().Result;
                   
                        if (request.ApplyChangesToWialon)
                        {
                            //unit name
                            //unit sno
                            //unit sim
                            APIExecuationSuccessed = await UpdateOnWialon(unit);
                        }
                        else
                        {
                            APIExecuationSuccessed = true;
                        }
                        break;
                    }

                default:
                    {
                        APIExecuationSuccessed = false;
                        break;
                    }
        }

        if (APIExecuationSuccessed)
        {
            item.IsExecuted = true;
            item.AddDomainEvent(new WialonTaskUpdatedEvent(item));


            var result = await context.SaveChangesAsync(cancellationToken);
            return await Result<int>.SuccessAsync(result);
        }
        else
            return await Result<int>.FailureAsync("Wialon API fiald to execute!");



    }


    private async Task<bool> AddToWialon(TrackingUnit unit)
    {
        //var result = _wialonService.CreateUnit((int)unit.Customer.Parent.WUserId,unit.UnitName, unit.TrackingUnitModel.WhwTypeId, "1");

        // if (result is not null) //api results
        // {
            unit.IsOnWialon = true;
            //unit.WUnitId = from result
            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
            return true;
        // }
        // else
        //     return false;
    }
    private async Task<bool> ActivateOnWialon(TrackingUnit unit)
    {

        //var result = _wialonService.ActivateUnit((int)unit.WUnitId, "1");

        // if (result is not null) //api results
        // {
            unit.WStatus = WStatus.Active;
            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
            return true;
        // }
        // else
        //     return false;
    }
    private async Task<bool> DeactivateOnWialon(TrackingUnit unit)
    {
       // var result = _wialonService.ActivateUnit((int)unit.WUnitId, "0");

        // if (result is not null) //api results
        // {
            unit.WStatus = WStatus.Inactive;
            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
            return true;
        // }
        // else
        //     return false;
    }
    private async Task<bool> RemoveFromWialon(TrackingUnit unit)
    {
       // var result = _wialonService.DeleteItem((int)unit.WUnitId);

        // if (result is not null) //api results
        // {
            unit.IsOnWialon = false;
            unit.WStatus = null;
            unit.WUnitId = null;
            unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
            return true;
        // }
        // else
        //     return false;
    }
    private async Task<bool> UpdateOnWialon(TrackingUnit unit)
    {

       //var result = _wialonService.UpdateUnitDeviceTypeUniqueId((int)unit.WUnitId, 1 ,unit.SNo);

       // result = _wialonService.UpdateUnitPhoneNumber((int)unit.WUnitId, unit.SimCard.SimCardNo);

        // if (result is not null) //api results
        // {
            //Database Updated here
            return true;
        // }
        // else
        //     return false;
    }

}

