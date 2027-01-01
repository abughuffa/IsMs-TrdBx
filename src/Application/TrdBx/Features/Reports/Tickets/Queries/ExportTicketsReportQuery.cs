using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Queries;

/// <summary>Builds the Tickets report and renders it as an Excel workbook.</summary>
public sealed class ExportTicketsReportQuery : TicketsReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportTicketsReportQueryHandler
    : IRequestHandler<ExportTicketsReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportTicketsReportQueryHandler(
        IApplicationDbContextFactory dbContextFactory, IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportTicketsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await TicketsReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);

        var workbook = TicketsWorkbook.Build(report, _dateTime.Now.ToLocalTime());
        var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
        var file = new ReportFile(TicketsWorkbook.FileName(report), ReportFile.ExcelContentType, content);
        return await Result<ReportFile>.SuccessAsync(file);
    }
}
