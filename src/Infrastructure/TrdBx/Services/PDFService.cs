using CleanArchitecture.Blazor.Application.Features.Invoices.DTOs;
using CleanArchitecture.Blazor.Application.Features.XInvoices.Helper;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Document = QuestPDF.Fluent.Document;

namespace CleanArchitecture.Blazor.Infrastructure.Services;

public partial class PDFService : IPDFService
{

    private const int MarginPTs = 56;
    private const string FontFamilyName = "Arial";
    private const string ChFontFamilyName = "Noto Sans Arabic";
    private const float FontSize = 10F;
    private const int MaxCharsPerCell = 80;
    private const int MinCharsPerCell = 10;
    
    public async Task<byte[]> ExportInvoiceAsync(InvoiceDto xinvoice)
    {
        using var stream = new MemoryStream();

        await Task.Run(() =>
        {

           // Console.WriteLine(string.Join("\n", FontManager.GetRegisteredFonts()));
            
            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Margin(10, Unit.Millimetre);
                    page.Size(PageSizes.A4);
                    page.PageColor(Colors.White);
                    page.ContentFromRightToLeft();
                    page.DefaultTextStyle(x => x
                        .FontFamily(ChFontFamilyName)
                        .FontSize(12)
                        .DirectionFromRightToLeft());

                    // Main Header with Table Header
                    page.Header().Column(column =>
                    {
                        // Invoice Information
                        column.Item().Table(invoiceHeaderTable =>
                        {
                            invoiceHeaderTable.ColumnsDefinition(columns =>
                            {               
                                columns.RelativeColumn();
                                columns.ConstantColumn(30, Unit.Millimetre);
                                columns.ConstantColumn(25, Unit.Millimetre);
                            });

                            // Add logo Aligned to left
                            invoiceHeaderTable.Cell().Row(1).Column(2).ColumnSpan(2)
                            .AlignLeft().AlignMiddle()
                            .Height(15, Unit.Millimetre)
                            .Image("TrdBx/Resources/Logos/Invlogo.png") // <-- Replace with your logo path
                            .FitArea();

                            invoiceHeaderTable.Cell().Row(1).Column(1).Text(text =>
                            {
                                text.AlignRight();
                                text.Span(xinvoice.Description)
                                    .SemiBold()
                                    .FontSize(20)
                                    .FontColor(Colors.DeepOrange.Darken1);
                            });

                            //invoiceHeaderTable.Cell().Row(2).Column(1).ColumnSpan(3).PaddingTop(5); /// empty line

                            invoiceHeaderTable.Cell().Row(2).Column(2).Text(text =>
                            {
                                text.AlignRight();
                                text.Span("رقــم الفاتورة: ").FontSize(10);
                            });
                            invoiceHeaderTable.Cell().Row(2).Column(3).Text(text =>
                            {
                                text.AlignLeft();
                                text.Span(xinvoice.InvoiceNo).FontSize(10);
                            });
                            invoiceHeaderTable.Cell().Row(3).Column(2).Text(text =>
                            {
                                text.AlignRight();
                                text.Span("تاريخ الفاتورة: ").FontSize(10);
                                
                            });
                            invoiceHeaderTable.Cell().Row(3).Column(3).Text(text =>
                            {
                                text.AlignLeft();
                                text.Span($"{xinvoice.InvoiceDate:yyyy-MM-dd}").FontSize(10);
                            });

                            invoiceHeaderTable.Cell().Row(4).Column(1).ColumnSpan(3)
                            .Text($"إلــــى // {xinvoice.DisplayCusName}.")
                            .AlignRight()
                            .FontSize(12);

        
                            invoiceHeaderTable.Cell().Row(5).Column(1).ColumnSpan(3).PaddingTop(5).LineHorizontal(1, Unit.Point);
                           // invoiceHeaderTable.Cell().Row(6).Column(1).ColumnSpan(3).PaddingTop(5); /// empty line
                            invoiceHeaderTable.Cell().Row(6).ColumnSpan(3).PaddingTop(10).AlignCenter().Text(text =>
                            {
                                text.CurrentPageNumber();
                                text.Span(" من ");
                                text.TotalPages();
                               // text.AlignCenter();
                                //text.Span($"({text.CurrentPageNumber}) من ({text.TotalPages})");
                            });
                        });

                        // Repeating Table Header - This will appear on every page
                        column.Item().PaddingTop(10).Table(tableHeader =>
                        {
                            tableHeader.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(15, Unit.Millimetre);
                                columns.RelativeColumn();
                                // columns.ConstantColumn(30, Unit.Millimetre);
                                // columns.ConstantColumn(25, Unit.Millimetre);
                                columns.ConstantColumn(25, Unit.Millimetre);
                            });

                            // tableHeader.Cell().ColumnSpan(5).PaddingTop(10).AlignCenter().Text(text =>
                            // {
                            //     text.CurrentPageNumber();
                            //     text.Span(" من ");
                            //     text.TotalPages();
                            //    // text.AlignCenter();
                            //    // text.Span($"({text.CurrentPageNumber}) من ({text.TotalPages})");
                            // });

                           // tableHeader.Cell().ColumnSpan(5).PaddingTop(10); /// empty line
                            // Table Header Row
                            tableHeader.Cell().Element(HeaderCellStyle).Text("ت").FontSize(10).Bold().AlignCenter();
                            tableHeader.Cell().Element(HeaderCellStyle).Text("البيــــــــــــــــــــــــــــــــــــــان").FontSize(10).Bold().AlignRight();
                            tableHeader.Cell().Element(HeaderCellStyle).Text("القيمة").FontSize(10).Bold().AlignCenter();
                        });
                    });

                    page.Content().Column(contentColumn =>
                    {
                        // Create the items table
                        contentColumn.Item().Table(itemsTable =>
                        {
                            itemsTable.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(15, Unit.Millimetre);
                                columns.RelativeColumn();
                                // columns.ConstantColumn(30, Unit.Millimetre);
                                // columns.ConstantColumn(25, Unit.Millimetre);
                                columns.ConstantColumn(25, Unit.Millimetre);
                            });

                            // Add all groups to the main table
                            var reorderedGroups = xinvoice.InvoiceItemGroups!.OrderBy(x => x.SerialIndex).ToList();
                            foreach (var group in reorderedGroups)
                            {
                                AddGroupToTable(itemsTable, group);
                            }
                        });

                        // Totals section - will automatically flow to the last page
                        contentColumn.Item().PaddingTop(20).Table(totalsTable =>
                        {
                            totalsTable.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn();
                                columns.ConstantColumn(30, Unit.Millimetre);
                                columns.ConstantColumn(50, Unit.Millimetre);
                            });
                            AddTotalRow(totalsTable, xinvoice.Total, "المجموع :");
                            AddTotalRow(totalsTable, xinvoice.DiscountAmount, "التخفيض :");
                            AddTotalRow(totalsTable, xinvoice.TaxableAmount, "الاجمالي :");
                            AddTotalRow(totalsTable, xinvoice.TaxAmount, "الضريبة :");
                            AddTotalRow(totalsTable, xinvoice.GrandTotal, "الاجمالي الكلي :");
                            totalsTable.Cell().ColumnSpan(3).PaddingTop(10).Element(CellStyle).Text(ToWord.ConvertToWord(xinvoice.GrandTotal)).AlignCenter().Bold();
                        });
                    });

                    page.Footer().Column(column =>
                    {
                        // Invoice Information
                        column.Item().Table(invoiceFooterTable =>
                        {
                            invoiceFooterTable.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn();
                            });

                            invoiceFooterTable.Cell().PaddingTop(5).LineHorizontal(1, Unit.Point);
                            invoiceFooterTable.Cell().Text(text =>
                            {
                                text.AlignCenter();
                                text.Span("شركة عين النسر للإستشارات وتقنية الأنظمة الأمنية - الدور الرابع - مبنى القرقني الظهرة - طرابلس - ليبيا").Bold().FontSize(8).FontColor(Colors.Grey.Darken2);
                            });
                            invoiceFooterTable.Cell().Text(text =>
                            {
                                text.AlignCenter();
                                text.Span("info@eagleeye.ly").Bold().FontSize(8).FontColor(Colors.Grey.Darken2);
                            });

                            invoiceFooterTable.Cell().Text(text =>
                            {
                                text.Span("الصفحة ");
                                text.CurrentPageNumber();
                                text.Span(" من ");
                                text.TotalPages();
                                // text.Span($"الصفحة ({text.CurrentPageNumber}) من ({text.TotalPages}).");
                            });
                        });
                    });
                });
            })
            .GeneratePdf(stream);
         });
        //return Task.FromResult(stream.ToArray());
        return stream.ToArray();
    }

    // Helper method to add a group to table
    private static void AddGroupToTable(TableDescriptor table, InvoiceItemGroupDto group)
    {
        // Group header
        table.Cell().Element(GroupHeaderCellStyle).Text(group.SerialIndex.ToString()).FontSize(10).Bold().AlignCenter();
        table.Cell().Element(GroupHeaderCellStyle).Text(group.Description).Bold().AlignRight().FontSize(8);
        table.Cell().Element(GroupHeaderCellStyle).Text(group.Amount.ToString("N3")).Bold().AlignCenter().FontSize(8);

        // Group items
        var reorderedItems = group.InvoiceItems!.OrderBy(x => x.SubSerialIndex);
        foreach (var item in reorderedItems)
        {
            // Keep items together with their group header
            table.Cell().Element(CellStyle).Text($"{item.SubSerialIndex}-{group.SerialIndex}").FontSize(10).Bold().AlignCenter();
            table.Cell().Element(CellStyle).Text(item.Description).FontSize(8).AlignRight();
            table.Cell().Element(CellStyle).Text(item.Amount.ToString("N3")).FontSize(8).AlignCenter();
        }

        // Group subtotal
        if (group.InvoiceItems!.Any())
        {
            table.Cell().Element(CellStyle).Text("--").FontSize(8).AlignCenter();
            table.Cell().Element(CellStyle);
            table.Cell().Element(GroupHeaderCellStyle).Text(group.SubTotal.ToString("N3")).Bold().AlignCenter().FontSize(8);
        }
    }

    // Helper method for total rows
    private static void AddTotalRow(TableDescriptor table, decimal amount, string label)
    {
        // Empty cells for the rest of the row
        table.Cell();
        table.Cell().Element(TotalCellStyle).Text(label).FontSize(10).AlignRight().Bold();
        table.Cell().Element(TotalCellStyle).Text($"{amount.ToString("N3")} د.ل").FontSize(10).AlignCenter().Bold();

    }

    // Cell style definitions
    private static IContainer HeaderCellStyle(IContainer container)
    {
        return container.PaddingVertical(3).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Darken1);
    }

    private static IContainer CellStyle(IContainer container)
    {
        return container.PaddingVertical(3).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2);
    }

    private static IContainer GroupHeaderCellStyle(IContainer container)
    {
        return container.PaddingVertical(3).Background(Colors.Grey.Lighten4).BorderTop(0.5f);
    }

    private static IContainer TotalCellStyle(IContainer container)
    {
        return container.PaddingVertical(1).Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Black);
    }
}