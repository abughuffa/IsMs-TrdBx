using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Queries;

/// <summary>Builds the Tickets report. Not cached: reports always show live data.</summary>
public sealed class GetTicketsReportQuery : TicketsReportFilter, IRequest<Result<TicketsReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetTicketsReportQueryHandler
    : IRequestHandler<GetTicketsReportQuery, Result<TicketsReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetTicketsReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<TicketsReportDto>> Handle(
        GetTicketsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await TicketsReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);
        return await Result<TicketsReportDto>.SuccessAsync(report);
    }
}
