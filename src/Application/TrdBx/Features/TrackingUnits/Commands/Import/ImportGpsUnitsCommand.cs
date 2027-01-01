using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.DTOs;
// using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Mappers;
using CleanArchitecture.Blazor.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.Import;

public class ImportTrackingUnitsCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.TrackingUnits.Import;

    public string FileName { get; set; }
    public byte[] Data { get; set; }
    public string CacheKey => TrackingUnitCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
    public ImportTrackingUnitsCommand(string fileName, byte[] data)
    {
        FileName = fileName;
        Data = data;
    }
}
public record class CreateTrackingUnitsTemplateCommand : IRequest<Result<byte[]>>
{

}

public class ImportTrackingUnitsCommandHandler :
             IRequestHandler<CreateTrackingUnitsTemplateCommand, Result<byte[]>>,
             IRequestHandler<ImportTrackingUnitsCommand, Result<int>>
{
    //private readonly IApplicationDbContextFactory _dbContextFactory;
    //private readonly IStringLocalizer<ImportTrackingUnitsCommandHandler> _localizer;
    //private readonly IExcelService _excelService;
    //private readonly TrackingUnitDto _dto = new() { SNo = string.Empty };
    //private readonly IMapper _mapper;
    //public ImportTrackingUnitsCommandHandler(
    //    IApplicationDbContextFactory dbContextFactory,
    //    IMapper mapper,
    //    IExcelService excelService,
    //    IStringLocalizer<ImportTrackingUnitsCommandHandler> localizer)
    //{
    //    _dbContextFactory = dbContextFactory;
    //    _localizer = localizer;
    //    _excelService = excelService;
    //    _mapper = mapper;
    //}

    
        private readonly IApplicationDbContextFactory _dbContextFactory;
        private readonly IStringLocalizer<ImportTrackingUnitsCommandHandler> _localizer;
        private readonly IExcelService _excelService;
        private readonly TrackingUnitDto _dto = new();
        private readonly IObjectMapper _objectMapper;
        public ImportTrackingUnitsCommandHandler(
            IApplicationDbContextFactory dbContextFactory,
            IObjectMapper objectMapper,
            IExcelService excelService,
            IStringLocalizer<ImportTrackingUnitsCommandHandler> localizer)
        {
            _dbContextFactory = dbContextFactory;
            _localizer = localizer;
            _excelService = excelService;
            _objectMapper = objectMapper;
        }
        #nullable disable warnings
    public async ValueTask<Result<int>> Handle(ImportTrackingUnitsCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var result = await _excelService.ImportAsync(request.Data, mappers: new Dictionary<string, Func<DataRow, TrackingUnitDto, object?>>
            {
                { _localizer[_dto.GetMemberDisplayName(x=>x.Id)], (row, item) => item.Id = int.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.Id)]].ToString()) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.SNo)], (row, item) => item.SNo = row[_localizer[_dto.GetMemberDisplayName(x=>x.SNo)]].ToString() },
                { _localizer[_dto.GetMemberDisplayName(x=>x.Imei)], (row, item) => item.Imei = row[_localizer[_dto.GetMemberDisplayName(x=>x.Imei)]].ToString() },
                { _localizer[_dto.GetMemberDisplayName(x=>x.UnitName)], (row, item) => item.UnitName = row[_localizer[_dto.GetMemberDisplayName(x=>x.UnitName)]].ToString() != null ? row[_localizer[_dto.GetMemberDisplayName(x=>x.UnitName)]].ToString() : null  },
                { _localizer[_dto.GetMemberDisplayName(x=>x.TrackingUnitModelId)], (row, item) => item.TrackingUnitModelId = int.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.TrackingUnitModelId)]].ToString()) },
                //{ _localizer[_dto.GetMemberDisplayName(x=>x.WryDate)], (row, item) => item.WryDate = row[_localizer[_dto.GetMemberDisplayName(x=>x.WryDate)]].ToString().IsNullOrEmpty() ? null : DateOnly.FromDateTime(DateTime.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.WryDate)]].ToString()))},
                { _localizer[_dto.GetMemberDisplayName(x=>x.WryDate)], (row, item) => item.WryDate = string.IsNullOrEmpty(row[_localizer[_dto.GetMemberDisplayName(x=>x.WryDate)]].ToString()) ? null : DateOnly.FromDateTime(DateFormats.ParseCell(row[_localizer[_dto.GetMemberDisplayName(x=>x.WryDate)]]))},
                { _localizer[_dto.GetMemberDisplayName(x=>x.TrackedAssetId)], (row, item) => item.TrackedAssetId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.TrackedAssetId)]].ToString(), out int result) == true ? result : null) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.SimCardId)], (row, item) => item.SimCardId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.SimCardId)]].ToString(), out int result) == true ? result : null) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.CustomerId)], (row, item) => item.CustomerId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.CustomerId)]].ToString(), out int result) == true ? result : null) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.UStatus)], (row, item) => item.UStatus = ImportKeys.ParseEnum<UStatus>(row[_localizer[_dto.GetMemberDisplayName(x=>x.UStatus)]]) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.IsOnWialon)], (row, item) => item.IsOnWialon =Convert.ToBoolean(row[_localizer[_dto.GetMemberDisplayName(x=>x.IsOnWialon)]]) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.InsMode)], (row, item) => item.InsMode = ImportKeys.ParseEnum<InsMode>(row[_localizer[_dto.GetMemberDisplayName(x=>x.InsMode)]]) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.WStatus)], (row, item) => item.WStatus = row[_localizer[_dto.GetMemberDisplayName(x=>x.WStatus)]]?.ToString()?.Trim() is null or "" or "0" ? default : ImportKeys.ParseEnum<WStatus>(row[_localizer[_dto.GetMemberDisplayName(x=>x.WStatus)]]) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.WUnitId)], (row, item) => item.WUnitId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.WUnitId)]].ToString(), out int result) == true ? result : null) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.OldId)], (row, item) => item.OldId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.OldId)]].ToString(), out int result) == true ? result : null) }
            }, _localizer[_dto.GetClassDescription()]);
        if (result.Succeeded && result.Data is not null)
        {
            // Rows already in the database are skipped below; a number repeated in the file refuses the whole file.
            var rows = result.Data.ToList();
            foreach (var dto in rows) dto.SNo = dto.SNo?.Trim();
            var errors = ImportKeys.FindErrors(rows.Select(r => r.SNo).ToList());
            if (errors.Count > 0) return await Result<int>.FailureAsync(errors);

            foreach (var dto in rows)
            {
                var exists = await context.TrackingUnits.AnyAsync(x => x.SNo == dto.SNo, cancellationToken);
                if (!exists)
                {
                   
                    //var item = _mapper.Map<TrackingUnit>(dto);

                    var item = _objectMapper.Map<TrackingUnit>(dto);
                    if (dto.WStatus == default) item.WStatus = null; // not on Wialon
                    // add create domain events if this entity implement the IHasDomainEvent interface
                    // item.AddDomainEvent(new ContactCreatedEvent(item));
                    await context.TrackingUnits.AddAsync(item, cancellationToken);
                }
            }
            await context.SaveChangesAsync(cancellationToken);
            return await Result<int>.SuccessAsync(rows.Count);
        }
        else
        {
            return await Result<int>.FailureAsync(result.Errors);
        }

    }
    public async ValueTask<Result<byte[]>> Handle(CreateTrackingUnitsTemplateCommand request, CancellationToken cancellationToken)
    {
        var fields = new string[] {
                                      _localizer[_dto.GetMemberDisplayName(x=>x.Id)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.SNo)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.Imei)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.UnitName)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.TrackingUnitModelId)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.WryDate)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.TrackedAssetId)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.SimCardId)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.CustomerId)],
                   _localizer[_dto.GetMemberDisplayName(x=>x.UStatus)],
                    _localizer[_dto.GetMemberDisplayName(x=>x.IsOnWialon)],
                    _localizer[_dto.GetMemberDisplayName(x=>x.InsMode)],
                    _localizer[_dto.GetMemberDisplayName(x=>x.WStatus)],
                     _localizer[_dto.GetMemberDisplayName(x=>x.WUnitId)],
                      _localizer[_dto.GetMemberDisplayName(x=>x.OldId)]


                };
        var result = await _excelService.CreateTemplateAsync(fields, _localizer[_dto.GetClassDescription()]);
        return await Result<byte[]>.SuccessAsync(result);
    }
}

