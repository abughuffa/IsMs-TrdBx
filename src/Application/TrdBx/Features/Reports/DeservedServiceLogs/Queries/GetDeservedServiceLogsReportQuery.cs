using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Queries;

/// <summary>Builds the Deserved Service Logs report. Not cached: reports always show live data.</summary>
public sealed class GetDeservedServiceLogsReportQuery : DeservedServiceLogsReportFilter, IRequest<Result<DeservedServiceLogsReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetDeservedServiceLogsReportQueryHandler
    : IRequestHandler<GetDeservedServiceLogsReportQuery, Result<DeservedServiceLogsReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetDeservedServiceLogsReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<DeservedServiceLogsReportDto>> Handle(
        GetDeservedServiceLogsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await DeservedServiceLogsReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);
        return await Result<DeservedServiceLogsReportDto>.SuccessAsync(report);
    }
}
