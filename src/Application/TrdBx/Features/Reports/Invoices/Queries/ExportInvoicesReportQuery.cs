using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Export;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Queries;

/// <summary>Builds the Invoices report and renders it as an Excel workbook.</summary>
public sealed class ExportInvoicesReportQuery : InvoicesReportFilter, IRequest<Result<ReportFile>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.Export;

}

public sealed class ExportInvoicesReportQueryHandler
    : IRequestHandler<ExportInvoicesReportQuery, Result<ReportFile>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IDateTime _dateTime;
    private readonly IReportExcelService _reportExcelService;

    public ExportInvoicesReportQueryHandler(
        IApplicationDbContextFactory dbContextFactory, IDateTime dateTime, IReportExcelService reportExcelService)
    {
        _dbContextFactory = dbContextFactory;
        _dateTime = dateTime;
        _reportExcelService = reportExcelService;
    }

    public async ValueTask<Result<ReportFile>> Handle(ExportInvoicesReportQuery request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var report = await InvoicesReportLoader.LoadAsync(context, request, request.ResolveToday(_dateTime), cancellationToken);

        var workbook = InvoicesWorkbook.Build(report, _dateTime.Now.ToLocalTime());
        var content = await _reportExcelService.RenderAsync(workbook, cancellationToken);
        var file = new ReportFile(InvoicesWorkbook.FileName(report), ReportFile.ExcelContentType, content);
        return await Result<ReportFile>.SuccessAsync(file);
    }
}
