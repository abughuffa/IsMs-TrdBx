using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Queries;

/// <summary>Builds the Units vs Wialon report from live Wialon data. Not cached: reports always show live data.</summary>
public sealed class GetUnitsVsWialonReportQuery : UnitsVsWialonReportFilter, IRequest<Result<UnitsVsWialonReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetUnitsVsWialonReportQueryHandler
    : IRequestHandler<GetUnitsVsWialonReportQuery, Result<UnitsVsWialonReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly IDateTime _dateTime;

    public GetUnitsVsWialonReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<UnitsVsWialonReportDto>> Handle(GetUnitsVsWialonReportQuery request, CancellationToken cancellationToken)
    {
        try
        {
            await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
            var report = await UnitsVsWialonReportLoader.LoadAsync(context, _wialon, request, _dateTime.Now.ToLocalTime(), cancellationToken);
            return await Result<UnitsVsWialonReportDto>.SuccessAsync(report);
        }
        catch (WialonApiException ex)
        {
            return await Result<UnitsVsWialonReportDto>.FailureAsync(AppText.Get("Reading Wialon failed: {0}", ex.Message));
        }
    }
}
