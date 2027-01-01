using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Queries;

/// <summary>Builds the Last Subscriptions report and renders it as an Excel workbook.</summary>
public sealed class ExportLastSubscriptionsReportQuery : LastSubscriptionsReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportLastSubscriptionsReportQueryHandler
    : IRequestHandler<ExportLastSubscriptionsReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportLastSubscriptionsReportQueryHandler(
        IApplicationDbContextFactory dbContextFactory, IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportLastSubscriptionsReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var today = LastSubscriptionsReportLoader.ResolveToday(request, _dateTime);
        var report = await LastSubscriptionsReportLoader.LoadAsync(context, request, today, cancellationToken);

        var workbook = LastSubscriptionsWorkbook.Build(report, _dateTime.Now.ToLocalTime());
        var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
        var file = new ReportFile(LastSubscriptionsWorkbook.FileName(report), ReportFile.ExcelContentType, content);
        return await Result<ReportFile>.SuccessAsync(file);
    }
}
