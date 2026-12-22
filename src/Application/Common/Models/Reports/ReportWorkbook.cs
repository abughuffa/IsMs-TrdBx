namespace CleanArchitecture.Blazor.Application.Common.Models.Reports;

/// <summary>
/// A report workbook described without any spreadsheet library, so report layouts can live in the
/// Application layer and be rendered by Infrastructure (<see cref="Interfaces.IReportExcelService"/>).
/// Rows and columns are 1-based. Formulas are written without the leading "=".
/// </summary>
public sealed class ReportWorkbook
{
    public string FontName { get; init; } = "Arial";
    public double FontSize { get; init; } = 10;
    public List<ReportSheet> Sheets { get; } = [];

    public ReportSheet AddSheet(string name)
    {
        var sheet = new ReportSheet(name);
        Sheets.Add(sheet);
        return sheet;
    }
}

public sealed class ReportSheet
{
    public ReportSheet(string name) => Name = name;

    public string Name { get; }
    public Dictionary<int, double> ColumnWidths { get; } = [];
    public Dictionary<int, double> RowHeights { get; } = [];
    public List<ReportCell> Cells { get; } = [];
    public List<ReportMerge> Merges { get; } = [];
    public ReportTable? Table { get; set; }
    public int FreezeRows { get; set; }
    public int FreezeColumns { get; set; }

    public ReportSheet Value(int row, int column, object? value, ReportCellStyle? style = null)
    {
        Cells.Add(new ReportCell(row, column, value, null, style ?? ReportCellStyle.Body));
        return this;
    }

    public ReportSheet Formula(int row, int column, string formula, ReportCellStyle? style = null)
    {
        Cells.Add(new ReportCell(row, column, null, formula, style ?? ReportCellStyle.Body));
        return this;
    }

    public ReportSheet Width(int column, double width)
    {
        ColumnWidths[column] = width;
        return this;
    }

    /// <summary>Reference to a whole column range on this sheet, for example 'Last Subscriptions'!$A$2:$A$992.</summary>
    public string ColumnRange(int column, int firstRow, int lastRow)
    {
        var letter = ColumnLetter(column);
        return $"'{Name.Replace("'", "''")}'!${letter}${firstRow}:${letter}${lastRow}";
    }

    public static string ColumnLetter(int column)
    {
        var letters = string.Empty;
        while (column > 0)
        {
            var mod = (column - 1) % 26;
            letters = (char)('A' + mod) + letters;
            column = (column - 1) / 26;
        }
        return letters;
    }
}

public sealed record ReportCell(int Row, int Column, object? Value, string? Formula, ReportCellStyle Style);

public sealed record ReportMerge(int Row, int FirstColumn, int LastColumn);

/// <summary>An Excel table over a range whose first row holds the headers.</summary>
public sealed record ReportTable(string Name, int HeaderRow, int FirstColumn, int LastRow, int LastColumn);

public sealed record ReportCellStyle
{
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public double? FontSize { get; init; }
    /// <summary>RGB hex without "#", for example "FFFFFF".</summary>
    public string? FontColor { get; init; }
    /// <summary>RGB hex background fill without "#", for example "1F4E78".</summary>
    public string? Fill { get; init; }
    public string? NumberFormat { get; init; }
    public bool Wrap { get; init; }
    public bool Border { get; init; }
    public bool Center { get; init; }
    /// <summary>Store the value as text (for example long serial numbers).</summary>
    public bool Text { get; init; }

    public static readonly ReportCellStyle Body = new();
    public static readonly ReportCellStyle Bold10 = new() { Bold = true };
    public static readonly ReportCellStyle Title = new() { Bold = true, FontSize = 14 };
    public static readonly ReportCellStyle Small = new() { Italic = true, FontSize = 9 };
    public static readonly ReportCellStyle Header = new()
    {
        Bold = true, FontColor = "FFFFFF", Fill = "1F4E78", Border = true, Wrap = true, Center = true
    };
    public static readonly ReportCellStyle Grid = new() { Border = true, Wrap = true };
}

/// <summary>A generated report file ready to download.</summary>
public sealed record ReportFile(string FileName, string ContentType, byte[] Content)
{
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}
