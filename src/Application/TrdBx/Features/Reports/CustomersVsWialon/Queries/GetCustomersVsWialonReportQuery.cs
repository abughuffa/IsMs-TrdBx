using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;

/// <summary>Builds the Customers vs Wialon report from live Wialon data. Not cached: reports always show live data.</summary>
public sealed class GetCustomersVsWialonReportQuery : CustomersVsWialonReportFilter, IRequest<Result<CustomersVsWialonReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetCustomersVsWialonReportQueryHandler
    : IRequestHandler<GetCustomersVsWialonReportQuery, Result<CustomersVsWialonReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly IDateTime _dateTime;

    public GetCustomersVsWialonReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<CustomersVsWialonReportDto>> Handle(GetCustomersVsWialonReportQuery request, CancellationToken cancellationToken)
    {
        try
        {
            await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
            var report = await CustomersVsWialonReportLoader.LoadAsync(context, _wialon, request, _dateTime.Now.ToLocalTime(), cancellationToken);
            return await Result<CustomersVsWialonReportDto>.SuccessAsync(report);
        }
        catch (WialonApiException ex)
        {
            return await Result<CustomersVsWialonReportDto>.FailureAsync(AppText.Get("Reading Wialon failed: {0}", ex.Message));
        }
    }
}
