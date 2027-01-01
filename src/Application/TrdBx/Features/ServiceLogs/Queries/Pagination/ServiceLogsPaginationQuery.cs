using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Caching;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.DTOs;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Specifications;


namespace CleanArchitecture.Blazor.Application.Features.ServiceLogs.Queries.Pagination;

public class ServiceLogsWithPaginationQuery : ServiceLogAdvancedFilter, ICacheableRequest<PaginatedData<ServiceLogDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.ServiceLogs.View;

    public override string ToString()
    {
        return
            $"ListView:{ListView}, Search:{Keyword}, TrackingUnitId:{TrackingUnitId}, IsDeserved: {IsDeserved}, IsBilled: {IsBilled}, Client/Customer: {CustomerId}, ServiceTask: {ServiceTask}, SortDirection: {SortDirection}, OrderBy: {OrderBy}, {PageNumber}, {PageSize}";
    }
    public string CacheKey => ServiceLogCacheKey.GetPaginationCacheKey($"{this}");
    public IEnumerable<string> Tags => ServiceLogCacheKey.Tags;
    public ServiceLogAdvancedSpecification Specification => new ServiceLogAdvancedSpecification(this);
}

public class ServiceLogsWithPaginationQueryHandler :
         IRequestHandler<ServiceLogsWithPaginationQuery, PaginatedData<ServiceLogDto>>
{
             private readonly IApplicationDbContextFactory _dbContextFactory;
        private readonly TypeAdapterConfig _typeAdapterConfig;
        public ServiceLogsWithPaginationQueryHandler(
            TypeAdapterConfig typeAdapterConfig,
            IApplicationDbContextFactory dbContextFactory)
        {
            _typeAdapterConfig = typeAdapterConfig;
            _dbContextFactory = dbContextFactory;
        }

    public async ValueTask<PaginatedData<ServiceLogDto>> Handle(ServiceLogsWithPaginationQuery request, CancellationToken cancellationToken)
    {
        await using var _context = await _dbContextFactory.CreateAsync(cancellationToken);

        var data = await _context.ServiceLogs.Include(s => s.Customer).Include(s => s.Subscriptions).Include(s => s.WialonTasks).OrderBy($"{request.OrderBy} {request.SortDirection}")
                                                  .ProjectToPaginatedDataAsync<ServiceLog, ServiceLogDto>(request.Specification,
                                                                               request.PageNumber,
                                                                               request.PageSize,
                                                                               _typeAdapterConfig,
                                                                               cancellationToken);
        return data;
    }
}
