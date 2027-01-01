using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Queries;

/// <summary>Builds the SIM Cards Expiry report. Not cached: reports always show live data.</summary>
public sealed class GetSimCardsExpiryReportQuery : SimCardsExpiryReportFilter, IRequest<Result<SimCardsExpiryReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetSimCardsExpiryReportQueryHandler
    : IRequestHandler<GetSimCardsExpiryReportQuery, Result<SimCardsExpiryReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetSimCardsExpiryReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<SimCardsExpiryReportDto>> Handle(GetSimCardsExpiryReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await SimCardsExpiryReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);
        return await Result<SimCardsExpiryReportDto>.SuccessAsync(report);
    }
}
