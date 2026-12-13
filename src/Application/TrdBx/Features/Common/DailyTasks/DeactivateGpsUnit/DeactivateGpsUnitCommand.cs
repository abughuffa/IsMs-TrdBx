using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.DeactivateTrackingUnit;

public class DeactivateTrackingUnitCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")] public int Id { get; set; }
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    //[Display(Name = "InstallerId")] public string InstallerId { get; set; } = string.Empty;
    [Display(Name = "ApplyChangesToDatabase")] public bool ApplyChangesToDatabase { get; set; } = true;
    [Display(Name = "ApplyChangesOnWialon")] public bool ApplyChangesOnWialon { get; set; } = true;

    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
//    private class Mapping : Profile
//    {
//        public Mapping()
//        {
//            CreateMap<TrackingUnitDto, DeactivateTrackingUnitCommand>(MemberList.None)
//                //.ForMember(dest => dest.Id, opt => opt.Ignore())
//                .ForMember(dest => dest.TsDate, opt => opt.Ignore())
//                .ForMember(dest => dest.InstallerId, opt => opt.Ignore())
//                .ForMember(dest => dest.ApplyChangesOnWialon, opt => opt.Ignore());

//            CreateMap<DeactivateTestCase, DeactivateTrackingUnitCommand>(MemberList.None)
//.ForMember(x => x.Id, s => s.MapFrom(y => y.TrackingUnitId));
//            //.ForMember(x => x.InstallerId, s => s.Ignore())
//            //.ForMember(x => x.ApplyChangesOnWialon, s => s.Ignore());
//        }
//    }
}
public class DeactivateTrackingUnitCommandHandler : IRequestHandler<DeactivateTrackingUnitCommand, Result<int>>
{


    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;
    private readonly IWialonService _wialonService;

    public DeactivateTrackingUnitCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IWialonService wialonService, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _wialonService = wialonService;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(DeactivateTrackingUnitCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(x => x.Subscriptions).ThenInclude(s => s.ServiceLog).FirstAsync(cancellationToken: cancellationToken) ?? throw new NotFoundException($"TrackingUnit with id: [{request.Id}] not found.");

        if (!(unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActive))
        {
            return await Result<int>.FailureAsync("Tracking Unit status should be InstalledActive, InstalledActiveGprs Or InstalledActiveHosting to Deactivate it.");
        }

        // var price = await  GetCustomPriceAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        // var serviceNo = await GenerateSerialNoAsync(context, "ServiceLog", request.TsDate);

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);
        

        //if (request.ApplyChangesToDatabase)
        //{
            var serviceLog = new ServiceLog()
            {
                Description = string.Format("إلغاء تفعيل الوحدة ({0}).", unit.SNo),
                ServiceNo = serviceNo,
                ServiceTask = ServiceTask.DeactivateUnit,
                CustomerId = (int)unit.CustomerId,
                //InstallerId = request.InstallerId,
                SerDate = request.TsDate,
                Amount = 0.0m,
                IsDeserved = true,
                IsBilled = false,
                Subscriptions = [],
                WialonTasks = []
            };

        var sresult = await _subscriptionServices.DeactivateAsync(unit, request.TsDate, price, cancellationToken);

        if (sresult.Unit.SubscriptionActions.Count() == 0) serviceLog.IsDeserved = false;


        if (request.ApplyChangesToDatabase)
        {

            var result = await _subscriptionServices.ApplyAsync(context, unit, serviceLog, sresult);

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
                return await Result<int>.FailureAsync("Deactivate TrackingUnit Faild!");
        }
        else
            return await Result<int>.FailureAsync("Deactivate TrackingUnit Faild!");



    }
}

