namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>
/// Filters shared by reports that look at past work (service logs, invoices): an optional period used as a
/// date range, a customer (or parent group) and a row status. Checks are always evaluated as of today.
/// </summary>
public abstract class DateRangeReportFilter
{
    /// <summary>Date range to include; null (the default) means all dates.</summary>
    public ReportPeriod? Period { get; set; }
    /// <summary>A parent matches itself and its children; a child matches only itself.</summary>
    public int? CustomerId { get; set; }
    public ReportStatus? Status { get; set; }
    /// <summary>Overrides "today" (tests and comparisons). Null means the server's local date.</summary>
    public DateOnly? Today { get; set; }

    public DateOnly ResolveToday(IDateTime dateTime) => Today ?? DateOnly.FromDateTime(dateTime.Now.ToLocalTime());

    /// <summary>The selected date range, or null for all dates.</summary>
    public (DateOnly From, DateOnly To)? RangeFor(DateOnly today) =>
        Period is { } period ? (ReportPeriods.StartOf(period, today), ReportPeriods.EndOf(period, today)) : null;
}
