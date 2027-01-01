using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.SimCards.Caching;
using CleanArchitecture.Blazor.Application.Features.SimCards.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace CleanArchitecture.Blazor.Application.Features.SimCards.Commands.Import;

public class ImportSimCardsCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.SimCards.Import;

    public string FileName { get; set; }
    public byte[] Data { get; set; }
    public string CacheKey => SimCardCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => SimCardCacheKey.Tags;
    public ImportSimCardsCommand(string fileName, byte[] data)
    {
        FileName = fileName;
        Data = data;
    }
}
public record class CreateSimCardsTemplateCommand : IRequest<Result<byte[]>>
{

}

public class ImportSimCardsCommandHandler :
             IRequestHandler<CreateSimCardsTemplateCommand, Result<byte[]>>,
             IRequestHandler<ImportSimCardsCommand, Result<int>>
{


        private readonly IApplicationDbContextFactory _dbContextFactory;
        private readonly IStringLocalizer<ImportSimCardsCommandHandler> _localizer;
        private readonly IExcelService _excelService;
        private readonly SimCardDto _dto = new();
        private readonly IObjectMapper _objectMapper;
        public ImportSimCardsCommandHandler(
            IApplicationDbContextFactory dbContextFactory,
            IObjectMapper objectMapper,
            IExcelService excelService,
            IStringLocalizer<ImportSimCardsCommandHandler> localizer)
        {
            _dbContextFactory = dbContextFactory;
            _localizer = localizer;
            _excelService = excelService;
            _objectMapper = objectMapper;
        }
        #nullable disable warnings
    public async ValueTask<Result<int>> Handle(ImportSimCardsCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var result = await _excelService.ImportAsync(request.Data, mappers: new Dictionary<string, Func<DataRow, SimCardDto, object?>>
            {
                { _localizer[_dto.GetMemberDisplayName(x=>x.Id)], (row, item) => item.Id = int.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.Id)]].ToString()) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.SPackageId)], (row, item) => item.SPackageId = int.Parse(row[_localizer[_dto.GetMemberDisplayName(x=>x.SPackageId)]].ToString()) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)], (row, item) => item.SimCardNo = row[_localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)]].ToString() },
                { _localizer[_dto.GetMemberDisplayName(x=>x.ICCID)], (row, item) => item.ICCID = row[_localizer[_dto.GetMemberDisplayName(x=>x.ICCID)]].ToString() },
                { _localizer[_dto.GetMemberDisplayName(x=>x.SStatus)], (row, item) => item.SStatus = ImportKeys.ParseEnum<SStatus>(row[_localizer[_dto.GetMemberDisplayName(x=>x.SStatus)]]) },
                { _localizer[_dto.GetMemberDisplayName(x=>x.ExDate)], (row, item) => item.ExDate = string.IsNullOrEmpty(row[_localizer[_dto.GetMemberDisplayName(x=>x.ExDate)]].ToString()) ? null : DateOnly.FromDateTime(DateFormats.ParseCell(row[_localizer[_dto.GetMemberDisplayName(x=>x.ExDate)]]))},
                //{ _localizer[_dto.GetMemberDisplayName(x=>x.ExDate)], (row, item) => item.ExDate = (DateOnly.TryParse((row["ExDate"] is null ? null: row["ExDate"].ToString()) , out DateOnly result) ? result : null)},
                { _localizer[_dto.GetMemberDisplayName(x=>x.OldId)], (row, item) => item.OldId = (int.TryParse(row[_localizer[_dto.GetMemberDisplayName(x=>x.OldId)]].ToString(), out int result) == true ? result : null) },
                 { _localizer[_dto.GetMemberDisplayName(x=>x.IsOwned)], (row, item) => item.IsOwned =Convert.ToBoolean(row[_localizer[_dto.GetMemberDisplayName(x=>x.IsOwned)]]) },

            }, _localizer[_dto.GetClassDescription()]);
        if (result.Succeeded && result.Data is not null)
        {
            // Rows already in the database are skipped below; a number repeated in the file refuses the whole file.
            var rows = result.Data.ToList();
            foreach (var dto in rows) dto.SimCardNo = dto.SimCardNo?.Trim();
            var errors = ImportKeys.FindErrors(rows.Select(r => r.SimCardNo).ToList());
            if (errors.Count > 0) return await Result<int>.FailureAsync(errors);

            foreach (var dto in rows)
            {
                var exists = await context.SimCards.AnyAsync(x => x.SimCardNo == dto.SimCardNo, cancellationToken);
                if (!exists)
                {
                    //var item = _mapper.Map<SimCard>(dto);
                    var item = _objectMapper.Map<SimCard>(dto);
                    // add create domain events if this entity implement the IHasDomainEvent interface
                    // item.AddDomainEvent(new ContactCreatedEvent(item));
                    await context.SimCards.AddAsync(item, cancellationToken);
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
    public async ValueTask<Result<byte[]>> Handle(CreateSimCardsTemplateCommand request, CancellationToken cancellationToken)
    {
        var fields = new string[] {
                            _localizer[_dto.GetMemberDisplayName(x=>x.Id)],
_localizer[_dto.GetMemberDisplayName(x=>x.SimCardNo)],
_localizer[_dto.GetMemberDisplayName(x=>x.ICCID)],
_localizer[_dto.GetMemberDisplayName(x=>x.SPackageId)],
_localizer[_dto.GetMemberDisplayName(x=>x.SStatus)],
_localizer[_dto.GetMemberDisplayName(x=>x.ExDate)],
_localizer[_dto.GetMemberDisplayName(x=>x.OldId)],
_localizer[_dto.GetMemberDisplayName(x=>x.IsOwned)],


                };
        var result = await _excelService.CreateTemplateAsync(fields, _localizer[_dto.GetClassDescription()]);
        return await Result<byte[]>.SuccessAsync(result);
    }
}

