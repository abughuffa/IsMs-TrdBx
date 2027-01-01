using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Queries;

/// <summary>Builds the Last Subscriptions report. Not cached: reports always show live data.</summary>
public sealed class GetLastSubscriptionsReportQuery : LastSubscriptionsReportFilter, IRequest<Result<LastSubscriptionsReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetLastSubscriptionsReportQueryHandler
    : IRequestHandler<GetLastSubscriptionsReportQuery, Result<LastSubscriptionsReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetLastSubscriptionsReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<LastSubscriptionsReportDto>> Handle(
        GetLastSubscriptionsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var today = LastSubscriptionsReportLoader.ResolveToday(request, _dateTime);
        var report = await LastSubscriptionsReportLoader.LoadAsync(context, request, today, cancellationToken);
        return await Result<LastSubscriptionsReportDto>.SuccessAsync(report);
    }
}
