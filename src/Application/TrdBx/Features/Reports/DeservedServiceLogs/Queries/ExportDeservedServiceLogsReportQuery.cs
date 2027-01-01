using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Queries;

/// <summary>Builds the Deserved Service Logs report and renders it as an Excel workbook.</summary>
public sealed class ExportDeservedServiceLogsReportQuery : DeservedServiceLogsReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportDeservedServiceLogsReportQueryHandler
    : IRequestHandler<ExportDeservedServiceLogsReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportDeservedServiceLogsReportQueryHandler(
        IApplicationDbContextFactory dbContextFactory, IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportDeservedServiceLogsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await DeservedServiceLogsReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);

        var workbook = DeservedServiceLogsWorkbook.Build(report, _dateTime.Now.ToLocalTime());
        var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
        var file = new ReportFile(DeservedServiceLogsWorkbook.FileName(report), ReportFile.ExcelContentType, content);
        return await Result<ReportFile>.SuccessAsync(file);
    }
}
