using CleanArchitecture.Blazor.Application.Features.SimCards.Caching;
using CleanArchitecture.Blazor.Application.Features.SimCards.DTOs;
// using CleanArchitecture.Blazor.Application.Features.SimCards.Mappers;
using CleanArchitecture.Blazor.Application.Features.SimCards.Specifications;

namespace CleanArchitecture.Blazor.Application.Features.SimCards.Queries.Export;

public class ExportSimCardsQuery : SimCardAdvancedFilter, ICacheableRequest<Result<byte[]>>, IRequirePermission
{
    public string RequiredPermission => Permissions.SimCards.Export;

      public SimCardAdvancedSpecification Specification => new SimCardAdvancedSpecification(this);
       public IEnumerable<string> Tags => SimCardCacheKey.Tags;
    public override string ToString()
    {
        return $"Listview:{ListView}:-{LocalTimezoneOffset.TotalHours}, Search:{Keyword}, {OrderBy}, {SortDirection}";
    }
    public string CacheKey => SimCardCacheKey.GetExportCacheKey($"{this}");

}
    
public class ExportSimCardsQueryHandler :
         IRequestHandler<ExportSimCardsQuery, Result<byte[]>>
{
    //private readonly IApplicationDbContextFactory _dbContextFactory;
    //private readonly IMapper _mapper;
    //private readonly IExcelService _excelService;
    //private readonly IStringLocalizer<ExportSimCardsQueryHandler> _localizer;
    //private readonly SimCardDto _dto = new() { SimCardNo = string.Empty };
    //public ExportSimCardsQueryHandler(
    //    IApplicationDbContextFactory dbContextFactory,
    //    IMapper mapper,
    //    IExcelService excelService,
    //    IStringLocalizer<ExportSimCardsQueryHandler> localizer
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
    private readonly IStringLocalizer<ExportSimCardsQueryHandler> _localizer;
    private readonly SimCardDto _dto = new();
        public ExportSimCardsQueryHandler(
            TypeAdapterConfig typeAdapterConfig,
            IApplicationDbContextFactory dbContextFactory,
            IExcelService excelService,
            IStringLocalizer<ExportSimCardsQueryHandler> localizer
            )
        {
            _typeAdapterConfig = typeAdapterConfig;
            _dbContextFactory = dbContextFactory;
            _excelService = excelService;
            _localizer = localizer;
        }
#nullable disable warnings
    public async ValueTask<Result<byte[]>> Handle(ExportSimCardsQuery request, CancellationToken cancellationToken)
        {


        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        //var data = await db.SimCards.ApplySpecification(request.Specification)
        //           .OrderBy($"{request.OrderBy} {request.SortDirection}")
        //           .ProjectTo<SimCardDto>(_mapper.ConfigurationProvider)
        //           .AsNoTracking()
        //           .ToListAsync(cancellationToken);

        var data = await context.SimCards.ApplySpecification(request.Specification)
    .OrderBy($"{request.OrderBy} {request.SortDirection}")
    .ProjectToType<SimCardDto>(_typeAdapterConfig)
    .AsNoTracking()
    .ToListAsync(cancellationToken);

        var result = await _excelService.ExportAsync(data, new Dictionary<string, Func<SimCardDto, object?>>()
            {
                   {_localizer[_dto.GetMemberDisplayName(x=>x.Id)],item => item.Id},
                    {_localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)],item => item.SimCardNo},
{_localizer[_dto.GetMemberDisplayName(x=>x.ICCID)],item => item.ICCID},
{_localizer[_dto.GetMemberDisplayName(x=>x.SPackageId)],item => item.SPackageId},
{_localizer[_dto.GetMemberDisplayName(x=>x.SStatus)],item => item.SStatus},
{_localizer[_dto.GetMemberDisplayName(x=>x.ExDate)],item => item.ExDate},
 {_localizer[_dto.GetMemberDisplayName(x=>x.OldId)],item => item.OldId},
  {_localizer[_dto.GetMemberDisplayName(x=>x.IsOwned)],item => item.IsOwned},

                    }
                    , _localizer[_dto.GetClassDescription()]);

        return await Result<byte[]>.SuccessAsync(result);

        }
}
