using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ReassignOwner;

public class ReassignTrackingUnitOwnerCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.ReassignOwner;

    [Display(Name = "Id")] public int Id { get; set; }

    [Display(Name = "CustomerId")] public int? CustomerId { get; set; }

    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;


    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;

}

public class ReassignTrackingUnitOwnerCommandHandler : IRequestHandler<ReassignTrackingUnitOwnerCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonTaskExecutor _wialonTaskExecutor;

    public ReassignTrackingUnitOwnerCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonTaskExecutor wialonTaskExecutor, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonTaskExecutor = wialonTaskExecutor;
       _subscriptionServices = subscriptionServices;
    }

    public async ValueTask<Result<int>> Handle(ReassignTrackingUnitOwnerCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (unit is null)
            return await Result<int>.FailureAsync(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        if (unit.UStatus is UStatus.New or UStatus.Reserved)
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status shouldn't be New or Reserved to procced"));

        if (request.CustomerId is not int newOwnerId || newOwnerId <= 0)
            return await Result<int>.FailureAsync(AppText.Get("Select the new owner of the Tracking Unit."));

        if (unit.CustomerId == newOwnerId)
            return await Result<int>.FailureAsync(AppText.Get("The selected customer already owns this Tracking Unit."));

        var newOwner = await context.Customers.FirstOrDefaultAsync(c => c.Id == newOwnerId, cancellationToken);
        if (newOwner is null)
            return await Result<int>.FailureAsync(AppText.Get("Customer {0} was not found.", newOwnerId));

        // The new owner must be under the same parent account as the current owner.
        if (unit.Customer is not null
            && (unit.Customer.ParentId ?? unit.Customer.Id) != (newOwner.ParentId ?? newOwner.Id))
            return await Result<int>.FailureAsync(
                AppText.Get("The new owner must be under the same parent account as the current owner ({0}).", unit.Customer.Name));

        unit.CustomerId = newOwnerId;
        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

        // BLogic DailyTaskCommands: "Reassign Unit Owner => Switch unitgroup on wialon". The task
        // moves the unit into the new owner's sub group and out of the old one.
        ServiceLog? serviceLog = null;
        if (unit.IsOnWialon)
        {
            var taskDate = DateOnly.FromDateTime(DateTime.Now);
            serviceLog = new ServiceLog()
            {
                Description = string.Format("نقل ملكية الوحدة ({0}) إلى الزبون ({1}).", unit.SNo, newOwner.Name),
                ServiceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, taskDate),
                ServiceTask = ServiceTask.ReassignOwner,
                CustomerId = newOwnerId,
                SerDate = taskDate,
                Amount = 0.0m,
                IsDeserved = false,
                IsBilled = false,
                Subscriptions = [],
                WialonTasks =
                [
                    new WialonTask
                    {
                        TrackingUnitId = unit.Id,
                        WialonAPIAction = WialonAPIAction.SwitchSubUnitGroupOnWialon,
                        Description = string.Format("نقل الوحدة ({0}) إلى مجموعة الزبون ({1}) على منصة ويلون.", unit.SNo, newOwner.Name),
                        ExcDate = taskDate,
                        IsExecuted = false,
                    }
                ]
            };
            serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));
            context.ServiceLogs.Add(serviceLog);
        }

        if (await context.SaveChangesAsync(cancellationToken) <= 0)
            return await Result<int>.FailureAsync(AppText.Get("Reassign Owner of TrackingUnit Faild!"));

        if (serviceLog is null || !request.ApplyChangesOnWialon)
            return await Result<int>.SuccessAsync(unit.Id);

        return (await _wialonTaskExecutor.ExecuteServiceLogTasksAsync(serviceLog.Id, cancellationToken)).ToResult(unit.Id);
    }
}
