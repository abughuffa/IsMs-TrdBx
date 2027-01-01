using CleanArchitecture.Blazor.Application.Features.TrackedAssets.Caching;
using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Common.Services;

namespace CleanArchitecture.Blazor.Application.Features.TrackedAssets.Commands.Create;

public class CreateTrackedAssetCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackedAssets.Create;

    [Display(Name = "Id")]
    public int Id { get; set; }
    [Display(Name = "TrackedAssetCode")]
    public string? TrackedAssetCode { get; set; }
    [Display(Name = "VinSerNo")]
    public string? VinSerNo { get; set; }
    [Display(Name = "PlateNo")]
    public string? PlateNo { get; set; }
    [Display(Name = "TrackedAssetDesc")]
    public string? TrackedAssetDesc { get; set; }
    public string CacheKey => TrackedAssetCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => TrackedAssetCacheKey.Tags;


}

public class CreateTrackedAssetCommandHandler : IRequestHandler<CreateTrackedAssetCommand, Result<int>>
{

    private readonly IApplicationDbContextFactory _dbContextFactory;

    private readonly IObjectMapper _objectMapper;

    private readonly ISubscriptionServices _subscriptionServices;


    public CreateTrackedAssetCommandHandler(
       IApplicationDbContextFactory dbContextFactory, IObjectMapper objectMapper, ISubscriptionServices subscriptionServices)
    {
       _dbContextFactory = dbContextFactory;
         _objectMapper = objectMapper;
       _subscriptionServices = subscriptionServices;
    }

    public async ValueTask<Result<int>> Handle(CreateTrackedAssetCommand request, CancellationToken cancellationToken)
    {

        //await using var _context = await _dbContextFactory.CreateAsync(cancellationToken);
        //var item = _mapper.Map<TrackedAsset>(request);

             await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var item = _objectMapper.Map<TrackedAsset>(request);


        item.TrackedAssetNo = await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.TrackedAsset,null);

        TrackedAssetIdentifiers.Normalize(item);
        item.TrackedAssetCode ??= item.PlateNo ?? item.VinSerNo;
        var taken = await TrackedAssetIdentifiers.FindTakenAsync(context, [item], cancellationToken);
        if (taken.Count > 0) return await Result<int>.FailureAsync(taken);
        // raise a create domain event


        try
        {
            item.AddDomainEvent(new TrackedAssetCreatedEvent(item));
            context.TrackedAssets.Add(item);

            await context.SaveChangesAsync(cancellationToken);
            return await Result<int>.SuccessAsync(item.Id);
        }
        catch(Exception EX) when (EX is not DbUpdateException) // DbExceptionHandler explains those
        {
            return await Result<int>.FailureAsync(EX.Message);
        }



    }
}
