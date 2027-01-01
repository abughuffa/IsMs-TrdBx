using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Caching;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.DTOs;
// using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Mappers;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Specifications;

namespace CleanArchitecture.Blazor.Application.Features.ServiceLogs.Queries.Export;

public class ExportServiceLogsQuery : ServiceLogAdvancedFilter, ICacheableRequest<Result<byte[]>>, IRequirePermission
{
    public string RequiredPermission => Permissions.ServiceLogs.Export;

      public ServiceLogAdvancedSpecification Specification => new ServiceLogAdvancedSpecification(this);
       public IEnumerable<string> Tags => ServiceLogCacheKey.Tags;
    public override string ToString()
    {
        return
            $"ListView:{ListView}, Search:{Keyword}, IsBilled: {IsBilled}, Client/Customer: {CustomerId}, ServiceTask: {ServiceTask}, SortDirection: {SortDirection}, OrderBy: {OrderBy}, {PageNumber}, {PageSize}";
    }
    public string CacheKey => ServiceLogCacheKey.GetExportCacheKey($"{this}");
}
    
public class ExportServiceLogsQueryHandler :
         IRequestHandler<ExportServiceLogsQuery, Result<byte[]>>
{
    //private readonly IApplicationDbContextFactory _dbContextFactory;
    //private readonly IMapper _mapper;
    //private readonly IExcelService _excelService;
    //private readonly IStringLocalizer<ExportServiceLogsQueryHandler> _localizer;
    //private readonly ServiceLogDto _dto = new() { Desc = string.Empty, InstallerId = string.Empty };
    //public ExportServiceLogsQueryHandler(
    //    IApplicationDbContextFactory dbContextFactory,
    //    IMapper mapper,
    //    IExcelService excelService,
    //    IStringLocalizer<ExportServiceLogsQueryHandler> localizer
    //    )
    //{
    //    _dbContextFactory = dbContextFactory;
    //    _mapper = mapper;
    //    _excelService = excelService;
    //    _localizer = localizer;
    //}

    private readonly TypeAdapterConfig _typeAdapterConfig;
        private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IExcelService _excelService;
    private readonly IStringLocalizer<ExportServiceLogsQueryHandler> _localizer;
    private readonly ServiceLogDto _dto = new();
        public ExportServiceLogsQueryHandler(
            TypeAdapterConfig typeAdapterConfig,
            IApplicationDbContextFactory dbContextFactory,
            IExcelService excelService,
            IStringLocalizer<ExportServiceLogsQueryHandler> localizer
            )
        {
            _typeAdapterConfig = typeAdapterConfig;
            _dbContextFactory = dbContextFactory;
            _excelService = excelService;
            _localizer = localizer;
        }
#nullable disable warnings
    public async ValueTask<Result<byte[]>> Handle(ExportServiceLogsQuery request, CancellationToken cancellationToken)
        {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        //var data = await db.ServiceLogs.ApplySpecification(request.Specification)
        //           .OrderBy($"{request.OrderBy} {request.SortDirection}")
        //           .ProjectTo<ServiceLogDto>(_mapper.ConfigurationProvider)
        //           .AsNoTracking()
        //           .ToListAsync(cancellationToken);

        var data = await context.ServiceLogs.ApplySpecification(request.Specification)
    .OrderBy($"{request.OrderBy} {request.SortDirection}")
    .ProjectToType<ServiceLogDto>(_typeAdapterConfig)
    .AsNoTracking()
    .ToListAsync(cancellationToken);

        var result = await _excelService.ExportAsync(data,
            new Dictionary<string, Func<ServiceLogDto, object?>>()
            {
                     {_localizer[_dto.GetMemberDisplayName(x=>x.Id)],item => item.Id},
{_localizer[_dto.GetMemberDisplayName(x=>x.ServiceNo)],item => item.ServiceNo},
{_localizer[_dto.GetMemberDisplayName(x=>x.ServiceTask)],item => item.ServiceTask},
{_localizer[_dto.GetMemberDisplayName(x=>x.CustomerId)],item => item.CustomerId},
//{_localizer[_dto.GetMemberDescription(x=>x.InstallerId)],item => item.InstallerId},
{_localizer[_dto.GetMemberDisplayName(x=>x.Description)],item => item.Description},

{_localizer[_dto.GetMemberDisplayName(x=>x.SerDate)],item => item.SerDate},
                {_localizer[_dto.GetMemberDisplayName(x=>x.IsDeserved)],item => item.IsDeserved},
                 {_localizer[_dto.GetMemberDisplayName(x=>x.IsBilled)],item => item.IsBilled},
                {_localizer[_dto.GetMemberDisplayName(x=>x.Amount)],item => item.Amount}

            }
            , _localizer[_dto.GetClassDescription()]);

        return await Result<byte[]>.SuccessAsync(result);

        }
}


