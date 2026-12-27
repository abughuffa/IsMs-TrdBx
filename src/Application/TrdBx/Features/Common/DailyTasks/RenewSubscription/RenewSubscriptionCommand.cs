using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;


namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;

public class RenewSubscriptionCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")]  public int Id { get; set; }
    public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "CreateAnnualSub")] public bool CreateAnnualSub { get; set; } = false;
}
public class RenewSubscriptionCommandHandler : IRequestHandler<RenewSubscriptionCommand, Result<int>>
{
   private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;


    public RenewSubscriptionCommandHandler(
       IApplicationDbContextFactory dbContextFactory, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
       _subscriptionServices = subscriptionServices;
    }
    public async ValueTask<Result<int>> Handle(RenewSubscriptionCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var unit = await context.TrackingUnits.Where(x => x.Id == request.Id).Include(u => u.TrackedAsset).Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).FirstAsync(cancellationToken);

        if (!(unit.UStatus == UStatus.InstalledActiveHosting || unit.UStatus == UStatus.InstalledActiveGprs || unit.UStatus == UStatus.InstalledActive))
        {
            return await Result<int>.FailureAsync(AppText.Get("StatusControlException"));
        }

        if (!(unit.Subscriptions?.OrderBy(x => x.Id).LastOrDefault()?.SeDate < DateOnly.FromDateTime(new DateTime(request.TsDate.Year, 12, 31))))
        {
            //throw new Exception("Tracking Unit Subscription End date should be less than current period end date to Renew it.");
            return await Result<int>.FailureAsync(AppText.Get("Selected unit Subscription greater than current period end date"));
        }

        var price = await _subscriptionServices.PriceResolverForCustomerAsync(context, (int)unit.CustomerId!, unit.TrackingUnitModelId);

        var serviceNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate);

        var currentSubscription = unit.Subscriptions?.OrderBy(x => x.Id).LastOrDefault();

        var startDate = currentSubscription!.SeDate.AddDays(1);

        var endDate = BillingCalendar.RenewalEnd(currentSubscription.SeDate, request.TsDate, request.CreateAnnualSub);

        var caseCode = request.CreateAnnualSub == true ? 101 : 100;

            if (endDate > currentSubscription.SeDate)
            {
                var serviceLog = new ServiceLog()
                {
                    Description = $"تجديد اشتراك الوحدة ({unit.SNo}) بالمركبة ({unit.UnitName}).",
                    ServiceNo = serviceNo,
                    ServiceTask = ServiceTask.RenewUnitSub,
                    CustomerId = (int)unit.CustomerId,
                    SerDate = request.TsDate,
                    Amount = 0.0m,
                    IsDeserved = true,
                    IsBilled = false,
                };

                switch (unit.UStatus)
                {
                    case UStatus.InstalledActiveGprs:
                        {
                            serviceLog.Subscriptions = [ new() {
                                    CaseCode = caseCode,
                                    LastPaidFees = SubPackageFees.GprsFees,
                                    DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.ActiveGprs),
                                    Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.ActiveGprs), startDate, endDate),
                                    TrackingUnitId = unit.Id,
                                    SsDate = startDate,
                                    SeDate = endDate,
                                    EndDateIncluded = true,
                                    DailyFees = BillingCalendar.RenewalRate(price.Gprs, startDate, endDate, request.CreateAnnualSub)
                                }];
                            serviceLog.WialonTasks = [];
                            break;
                        }
                    case UStatus.InstalledActiveHosting:
                        {
                            serviceLog.Subscriptions = [ new() {
                                    LastPaidFees = SubPackageFees.HostFees,
                                    DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.ActiveHosting),
                                    Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.ActiveHosting), startDate, endDate),
                                    TrackingUnitId = unit.Id,
                                    SsDate = startDate,
                                    SeDate = endDate,
                                    EndDateIncluded = true,
                                    DailyFees = BillingCalendar.RenewalRate(price.Host, startDate, endDate, request.CreateAnnualSub)
                                }];
                            serviceLog.WialonTasks = [];
                            break;
                        }
                    case UStatus.InstalledActive:
                        {
                            serviceLog.Subscriptions = [ new() {
                                    LastPaidFees = SubPackageFees.FullFees,
                                    DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.Active),
                                    Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.Active), startDate, endDate),
                                    TrackingUnitId = unit.Id,
                                    SsDate = startDate,
                                    SeDate = endDate,
                                    EndDateIncluded = true,
                                    DailyFees = BillingCalendar.RenewalRate(price.Gprs + price.Host, startDate, endDate, request.CreateAnnualSub)
                                }];
                            serviceLog.WialonTasks = [];
                            break;
                        }
                    default:
                        {
                            return await Result<int>.FailureAsync(AppText.Get("Renew Subscription Faild"));
                        }
                }

                serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));

                context.ServiceLogs.Add(serviceLog);
            


        var result = await context.SaveChangesAsync(cancellationToken);

        if (result > 0)
        {
            return await Result<int>.SuccessAsync(result);
        }
        else
            return await Result<int>.FailureAsync(AppText.Get("Renew Subscription Faild"));



    }
    else
    return await Result<int>.FailureAsync(AppText.Get("Renew Subscription Faild"));
}
}

