using CleanArchitecture.Blazor.Application.Features.SimCards.DTOs;
using CleanArchitecture.Blazor.Application.Features.SimCards.Specifications;
using CleanArchitecture.Blazor.Application.Features.Subscriptions.Caching;
using CleanArchitecture.Blazor.Application.Features.Subscriptions.DTOs;
using CleanArchitecture.Blazor.Application.Features.Subscriptions.Specifications;
// using CleanArchitecture.Blazor.Application.Features.Subscriptions.Mappers;

namespace CleanArchitecture.Blazor.Application.Features.Subscriptions.Queries.GetById;

public class GetSubscriptionByIdQuery : ICacheableRequest<Result<SubscriptionDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Subscriptions.View;

   public required int Id { get; set; }
   public string CacheKey => SubscriptionCacheKey.GetByIdCacheKey($"{Id}");
    public IEnumerable<string> Tags => SubscriptionCacheKey.Tags;
}

public class GetSubscriptionByIdQueryHandler :
     IRequestHandler<GetSubscriptionByIdQuery, Result<SubscriptionDto>>
{
    //private readonly IApplicationDbContextFactory _dbContextFactory;
    //private readonly IMapper _mapper;
    //public GetSubscriptionByIdQueryHandler(
    //    IApplicationDbContextFactory dbContextFactory,
    //    IMapper mapper
    //)
    //{
    //    _dbContextFactory = dbContextFactory;
    //    _mapper = mapper;
    //}
        private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly TypeAdapterConfig _typeAdapterConfig;
    public GetSubscriptionByIdQueryHandler(
        TypeAdapterConfig typeAdapterConfig,
        IApplicationDbContextFactory dbContextFactory)
    {
        _typeAdapterConfig = typeAdapterConfig;
        _dbContextFactory = dbContextFactory;
    }

    public async ValueTask<Result<SubscriptionDto>> Handle(GetSubscriptionByIdQuery request, CancellationToken cancellationToken)
    {
       await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var data = await context.Subscriptions.ApplySpecification(new SubscriptionByIdSpecification(request.Id))
                              .ProjectToType<SubscriptionDto>(_typeAdapterConfig)
                                  .FirstAsync(cancellationToken) ?? throw new NotFoundException(AppText.Get("Subscription with id: [{0}] not found.", request.Id));
        return await Result<SubscriptionDto>.SuccessAsync(data);

    }
}
