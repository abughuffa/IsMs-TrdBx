using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Queries;

/// <summary>Builds the SIM Cards Expiry report and renders it as an Excel workbook.</summary>
public sealed class ExportSimCardsExpiryReportQuery : SimCardsExpiryReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportSimCardsExpiryReportQueryHandler
    : IRequestHandler<ExportSimCardsExpiryReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportSimCardsExpiryReportQueryHandler(
        IApplicationDbContextFactory dbContextFactory, IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportSimCardsExpiryReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await SimCardsExpiryReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);

        var workbook = SimCardsExpiryWorkbook.Build(report, _dateTime.Now.ToLocalTime());
        var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
        var file = new ReportFile(SimCardsExpiryWorkbook.FileName(report), ReportFile.ExcelContentType, content);
        return await Result<ReportFile>.SuccessAsync(file);
    }
}
