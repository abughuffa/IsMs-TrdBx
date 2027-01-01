using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Queries;

/// <summary>Builds the Units vs Wialon report and renders it as an Excel workbook.</summary>
public sealed class ExportUnitsVsWialonReportQuery : UnitsVsWialonReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportUnitsVsWialonReportQueryHandler
    : IRequestHandler<ExportUnitsVsWialonReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportUnitsVsWialonReportQueryHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon,
        IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportUnitsVsWialonReportQuery request, CancellationToken cancellationToken)
    {
        try
        {
            await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
            var report = await UnitsVsWialonReportLoader.LoadAsync(context, _wialon, request, _dateTime.Now.ToLocalTime(), cancellationToken);

            var workbook = UnitsVsWialonWorkbook.Build(report);
            var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
            var file = new ReportFile(UnitsVsWialonWorkbook.FileName(report), ReportFile.ExcelContentType, content);
            return await Result<ReportFile>.SuccessAsync(file);
        }
        catch (WialonApiException ex)
        {
            return await Result<ReportFile>.FailureAsync(AppText.Get("Reading Wialon failed: {0}", ex.Message));
        }
    }
}
