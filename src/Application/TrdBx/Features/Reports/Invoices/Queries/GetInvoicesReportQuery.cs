using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Queries;

/// <summary>Builds the Invoices report. Not cached: reports always show live data.</summary>
public sealed class GetInvoicesReportQuery : InvoicesReportFilter, IRequest<Result<InvoicesReportDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.View;

}

public sealed class GetInvoicesReportQueryHandler
    : IRequestHandler<GetInvoicesReportQuery, Result<InvoicesReportDto>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;

    public GetInvoicesReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IDateTime dateTime)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
    }

    public async ValueTask<Result<InvoicesReportDto>> Handle(
        GetInvoicesReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await InvoicesReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);
        return await Result<InvoicesReportDto>.SuccessAsync(report);
    }
}
