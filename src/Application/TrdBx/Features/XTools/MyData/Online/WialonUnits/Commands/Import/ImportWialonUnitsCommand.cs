// // using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.WialonUnits.Mappers;
// using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.WialonUnits.Caching;
// using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.WialonUnits.DTOs;
// using CleanArchitecture.Blazor.Domain.Enums;

// namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.WialonUnits.Commands.Import;

// public class ImportWialonUnitsCommand : ICacheInvalidatorRequest<Result<int>>
// {
//     // public string FileName { get; set; }
//     // public byte[] Data { get; set; }
//     // public string CacheKey => WialonUnitCacheKey.GetAllCacheKey;
//     // public IEnumerable<string> Tags => WialonUnitCacheKey.Tags;
//     // public ImportWialonUnitsCommand(string fileName, byte[] data)
//     // {
//     //     FileName = fileName;
//     //     Data = data;
//     // }
//     public string FileName { get; set; }
//     public byte[] Data { get; set; }

//      public IEnumerable<string> Tags => WialonUnitCacheKey.Tags;
//     public ImportWialonUnitsCommand(string fileName, byte[] data)
//     {
//         FileName = fileName;
//         Data = data;
//     }
// }
// public record class CreateWialonUnitsTemplateCommand : IRequest<Result<byte[]>>
// {

// }

// public class ImportWialonUnitsCommandHandler :
//              IRequestHandler<CreateWialonUnitsTemplateCommand, Result<byte[]>>,
//              IRequestHandler<ImportWialonUnitsCommand, Result<int>>
// {
//         private readonly IApplicationDbContextFactory _dbContextFactory;
//         private readonly IStringLocalizer<ImportWialonUnitsCommandHandler> _localizer;
//         private readonly IExcelService _excelService;
//         private readonly WialonUnitDto _dto = new();
//         private readonly IObjectMapper _objectMapper;
//         public ImportWialonUnitsCommandHandler(
//             IApplicationDbContextFactory dbContextFactory,
//             IObjectMapper objectMapper,
//             IExcelService excelService,
//             IStringLocalizer<ImportWialonUnitsCommandHandler> localizer)
//         {
//             _dbContextFactory = dbContextFactory;
//             _localizer = localizer;
//             _excelService = excelService;
//             _objectMapper = objectMapper;
//         }
//         #nullable disable warnings
//     public async ValueTask<Result<int>> Handle(ImportWialonUnitsCommand request, CancellationToken cancellationToken)
//     {

//         await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

//         var result = await _excelService.ImportAsync(request.Data, mappers: new Dictionary<string, Func<DataRow, WialonUnitDto, object?>>




//          {
//             { _localizer[_dto.GetMemberDisplayName(x=>x.UnitName)], (row, item) => item.UnitName = row["Name"].ToString() },
//                 { _localizer[_dto.GetMemberDisplayName(x=>x.Account)], (row, item) => item.Account = row["Account"].ToString() },
//                 { _localizer[_dto.GetMemberDisplayName(x=>x.UnitSNo)], (row, item) => item.UnitSNo = row["UID"].ToString() },
//                 { _localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)], (row, item) => item.SimCardNo = row["Phone"].ToString().StartsWith("+218") ? row["Phone"].ToString().Substring(4) : row[_localizer["Phone"]].ToString() },
//                // { _localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)], (row, item) => item.Deactivation = string.IsNullOrEmpty(row[_localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)]].ToString()) ? null : DateTime.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)]].ToString())  },
//                // { _localizer[_dto.GetMemberDisplayName(x=>x.StatusOnWialon)], (row, item) => item.StatusOnWialon = string.IsNullOrEmpty(row[_localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)]].ToString()) ? "Active" : "Inactive"  }
//                 { _localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)], (row, item) => item.Deactivation = string.IsNullOrEmpty(row["Deactivation"].ToString()) ? null : DateFormats.ParseCell(row["Deactivation"])  },
//                 { _localizer[_dto.GetMemberDisplayName(x=>x.StatusOnWialon)], (row, item) => item.StatusOnWialon = string.IsNullOrEmpty(row["Deactivation"].ToString()) ? WStatus.Active : WStatus.Inactive  }
//             }, _localizer[_dto.GetClassDescription()]);


//         if (result.Succeeded && result.Data is not null)

//         {
//             foreach (var dto in result.Data)
//             {
//                 var exists = await context.WialonUnits.AnyAsync(x => x.UnitSNo == dto.UnitSNo, cancellationToken);
//                 if (!exists)
//                 {
//                     //var item = _mapper.Map<WialonUnit>(dto);
//                    var item = _objectMapper.Map<WialonUnit>(dto);
//                     // add create domain events if this entity implement the IHasDomainEvent interface
//                     // item.AddDomainEvent(new WialonUnitCreatedEvent(item));
//                     await context.WialonUnits.AddAsync(item, cancellationToken);
//                 }
//             }
//             await context.SaveChangesAsync(cancellationToken);
//             return await Result<int>.SuccessAsync(result.Data.Count());
//         }
//         else
//         {
//             return await Result<int>.FailureAsync(result.Errors);
//         }
//     }
//     public async ValueTask<Result<byte[]>> Handle(CreateWialonUnitsTemplateCommand request, CancellationToken cancellationToken)
//     {
//         // TODO: Implement ImportWialonUnitsCommandHandler method 
//         var fields = new string[] {
//                    // TODO: Define the fields that should be generate in the template, for example:
//                     _localizer[_dto.GetMemberDisplayName(x=>x.UnitName)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.Account)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.UnitSNo)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.Deactivation)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.StatusOnWialon)],
//                     _localizer[_dto.GetMemberDisplayName(x=>x.Note)],
//                      };
//         var result = await _excelService.CreateTemplateAsync(fields, "WialonUnits");
//         return await Result<byte[]>.SuccessAsync(result);
//     }
// }

