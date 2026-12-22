using CleanArchitecture.Blazor.Application.Common.Models.Reports;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

/// <summary>Renders a <see cref="ReportWorkbook"/> to an .xlsx file.</summary>
public interface IReportExcelService
{
    Task<byte[]> RenderAsync(ReportWorkbook workbook, CancellationToken cancellationToken = default);
}
