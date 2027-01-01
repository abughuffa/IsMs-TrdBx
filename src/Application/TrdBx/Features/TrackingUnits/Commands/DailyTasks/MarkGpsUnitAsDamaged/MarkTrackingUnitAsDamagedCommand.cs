using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Common.Services;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.MarkTrackingUnitAsDamaged;

public class MarkTrackingUnitAsDamagedCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.MarkAsDamaged;

    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;

    //private class Mapping : Profile
    //{
    //    public Mapping()
    //    {
    //        CreateMap<TrackingUnitDto, MarkTrackingUnitAsDamagedCommand>(MemberList.None)
    //            //.ForMember(dest => dest.Id, opt => opt.Ignore())
    //            .ForMember(dest => dest.TsDate, opt => opt.Ignore());
    //    }
    //}

}

public class MarkTrackingUnitAsDamagedCommandHandler : IRequestHandler<MarkTrackingUnitAsDamagedCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;

    public MarkTrackingUnitAsDamagedCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(MarkTrackingUnitAsDamagedCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).FirstOrDefaultAsync() ?? throw new NotFoundException(AppText.Get("TrackingUnit with id: [{0}] not found.", request.Id));

        // BLogic DailyTasks: Mark As Damaged is allowed for New, Reserved and Recovered units,
        // and produces no WialonTasks (a unit in these statuses is not on Wialon).
        if (!(unit.UStatus == UStatus.New || unit.UStatus == UStatus.Reserved || unit.UStatus == UStatus.Recovered))
        {
            return await Result<int>.FailureAsync(AppText.Get("Tracking Unit status should be New, Reserved or Recovered to procced"));
        }

        unit.UStatus = UStatus.Damaged;

        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));

        var result = await context.SaveChangesAsync(cancellationToken);

        if (result > 0)
            return await Result<int>.SuccessAsync(unit.Id);
        else
            return await Result<int>.FailureAsync(AppText.Get("MarkTrackingUnitAsDamaged Faild!"));
    }
}

