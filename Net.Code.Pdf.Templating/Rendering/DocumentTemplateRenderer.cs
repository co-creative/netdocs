using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Net.Code.Pdf.Templating.Models;
using PdfSharp.Fonts;

namespace Net.Code.Pdf.Templating.Rendering;

public sealed class DocumentTemplateRenderer : IDocumentTemplateRenderer
{
    private static int _fontSettingsInitialized;

    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(output);
        EnsureFontSettings();

        var document = BuildDocument(spec);
        var renderer = new PdfDocumentRenderer
        {
            Document = document
        };

        if (!string.IsNullOrWhiteSpace(assetBaseDirectory))
        {
            renderer.WorkingDirectory = assetBaseDirectory;
        }

        renderer.RenderDocument();
        renderer.PdfDocument.Save(output, closeStream: false);
    }

    private static void EnsureFontSettings()
    {
        if (Interlocked.Exchange(ref _fontSettingsInitialized, 1) == 1)
        {
            return;
        }

        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        GlobalFontSettings.UseWindowsFontsUnderWsl2 = true;
    }

    private static Document BuildDocument(DocumentTemplateSpec spec)
    {
        var document = new Document();
        document.Info.Title = string.IsNullOrWhiteSpace(spec.DocumentTitle)
            ? "Generated Document"
            : spec.DocumentTitle;

        ConfigureStyles(document, spec.Theme);

        var section = document.AddSection();
        ConfigurePage(section, spec.Page);
        RenderHeader(section, spec.Theme);

        var accent = ResolveAccentColor(spec.Theme?.AccentColor);
        foreach (var block in spec.Blocks)
        {
            RenderBlock(section, block, accent);
        }

        RenderFooter(section, spec.Theme);
        return document;
    }

    private static void ConfigureStyles(Document document, DocumentThemeSpec? theme)
    {
        var normal = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("MigraDoc normal style was not found.");

        normal.Font.Name = string.IsNullOrWhiteSpace(theme?.FontName) ? "Arial" : theme.FontName;
        normal.Font.Size = theme?.FontSize is > 0 ? theme.FontSize.Value : 10;
    }

    private static void ConfigurePage(Section section, DocumentPageSpec? page)
    {
        if (page?.Size is not null)
        {
            section.PageSetup.PageFormat = page.Size.Equals("Letter", StringComparison.OrdinalIgnoreCase)
                ? PageFormat.Letter
                : PageFormat.A4;
        }
        else
        {
            section.PageSetup.PageFormat = PageFormat.A4;
        }

        section.PageSetup.TopMargin = Unit.FromCentimeter(page?.MarginTopCm ?? 1.8);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(page?.MarginBottomCm ?? 1.8);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(page?.MarginLeftCm ?? 1.8);
        section.PageSetup.RightMargin = Unit.FromCentimeter(page?.MarginRightCm ?? 1.8);
    }

    private static void RenderHeader(Section section, DocumentThemeSpec? theme)
    {
        if (string.IsNullOrWhiteSpace(theme?.HeaderText))
        {
            return;
        }

        var paragraph = section.Headers.Primary.AddParagraph(theme.HeaderText);
        paragraph.Format.Alignment = ParagraphAlignment.Center;
        paragraph.Format.Font.Size = 9;
        paragraph.Format.Font.Color = Colors.Gray;
    }

    private static void RenderFooter(Section section, DocumentThemeSpec? theme)
    {
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.Format.Font.Size = 9;
        footer.Format.Font.Color = Colors.Gray;

        if (!string.IsNullOrWhiteSpace(theme?.FooterText))
        {
            footer.AddText(theme.FooterText);
            footer.AddLineBreak();
        }

        footer.AddText("Page ");
        footer.AddPageField();
        footer.AddText(" of ");
        footer.AddNumPagesField();
    }

    private static void RenderBlock(Section section, DocumentBlockSpec block, Color accent)
    {
        if (block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase))
        {
            RenderHeading(section, block);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase))
        {
            RenderParagraph(section, block);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.KeyValues, StringComparison.OrdinalIgnoreCase))
        {
            RenderKeyValues(section, block);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Table, StringComparison.OrdinalIgnoreCase))
        {
            RenderTable(section, block, accent);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Image, StringComparison.OrdinalIgnoreCase))
        {
            RenderImage(section, block);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Divider, StringComparison.OrdinalIgnoreCase))
        {
            RenderDivider(section, accent);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.Spacer, StringComparison.OrdinalIgnoreCase))
        {
            RenderSpacer(section, block);
            return;
        }

        if (block.Type.Equals(DocumentBlockTypes.PageBreak, StringComparison.OrdinalIgnoreCase))
        {
            section.AddPageBreak();
            return;
        }

        throw new InvalidOperationException($"Unsupported block type '{block.Type}'.");
    }

    private static void RenderHeading(Section section, DocumentBlockSpec block)
    {
        var heading = section.AddParagraph(block.Text ?? string.Empty);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = block.Level switch
        {
            2 => 14,
            3 => 12,
            _ => 18
        };
        heading.Format.SpaceAfter = Unit.FromCentimeter(0.25);
        heading.Format.Alignment = ResolveAlignment(block.Alignment);
    }

    private static void RenderParagraph(Section section, DocumentBlockSpec block)
    {
        var paragraph = section.AddParagraph(block.Text ?? string.Empty);
        paragraph.Format.SpaceAfter = Unit.FromCentimeter(0.15);
        paragraph.Format.Alignment = ResolveAlignment(block.Alignment);
    }

    private static void RenderKeyValues(Section section, DocumentBlockSpec block)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.AddColumn(Unit.FromCentimeter(4.4));
        table.AddColumn(Unit.FromCentimeter(11.2));

        foreach (var item in block.Items ?? [])
        {
            var row = table.AddRow();
            row.Cells[0].AddParagraph(item.Key ?? string.Empty).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(item.Value ?? string.Empty);
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.2);
    }

    private static void RenderTable(Section section, DocumentBlockSpec block, Color accent)
    {
        var columns = block.Columns ?? throw new InvalidOperationException("Table columns are required.");
        var rows = block.Rows ?? throw new InvalidOperationException("Table rows are required.");
        var widths = ResolveColumnWidths(columns, section);

        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Rows.LeftIndent = 0;

        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = accent;
        header.Format.Font.Color = Colors.White;
        header.Format.Font.Bold = true;
        header.TopPadding = Unit.FromCentimeter(0.12);
        header.BottomPadding = Unit.FromCentimeter(0.12);

        for (var i = 0; i < columns.Count; i++)
        {
            var headerParagraph = header.Cells[i].AddParagraph(columns[i].Header ?? string.Empty);
            headerParagraph.Format.Alignment = ResolveAlignment(columns[i].Align);
        }

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = table.AddRow();
            row.TopPadding = Unit.FromCentimeter(0.1);
            row.BottomPadding = Unit.FromCentimeter(0.1);

            if (block.Zebra == true && rowIndex % 2 == 1)
            {
                row.Shading.Color = Color.FromRgb(248, 248, 248);
            }

            for (var colIndex = 0; colIndex < columns.Count; colIndex++)
            {
                var paragraph = row.Cells[colIndex].AddParagraph(rows[rowIndex][colIndex]);
                paragraph.Format.Alignment = ResolveAlignment(columns[colIndex].Align);
            }
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.2);
    }

    private static void RenderImage(Section section, DocumentBlockSpec block)
    {
        var paragraph = section.AddParagraph();
        var image = paragraph.AddImage(block.ImagePath ?? string.Empty);
        image.LockAspectRatio = block.KeepAspectRatio ?? true;

        if (block.WidthCm is > 0)
        {
            image.Width = Unit.FromCentimeter(block.WidthCm.Value);
        }

        paragraph.Format.SpaceAfter = Unit.FromCentimeter(0.2);
    }

    private static void RenderDivider(Section section, Color accent)
    {
        var divider = section.AddParagraph();
        divider.Format.SpaceBefore = Unit.FromCentimeter(0.1);
        divider.Format.SpaceAfter = Unit.FromCentimeter(0.2);
        divider.Format.Borders.Bottom.Width = 1;
        divider.Format.Borders.Bottom.Color = accent;
    }

    private static void RenderSpacer(Section section, DocumentBlockSpec block)
    {
        var spacer = section.AddParagraph();
        spacer.Format.SpaceAfter = Unit.FromCentimeter(block.SpacingCm ?? 0.2);
    }

    private static ParagraphAlignment ResolveAlignment(string? alignment)
    {
        if (alignment?.Equals("Center", StringComparison.OrdinalIgnoreCase) == true)
        {
            return ParagraphAlignment.Center;
        }

        if (alignment?.Equals("Right", StringComparison.OrdinalIgnoreCase) == true)
        {
            return ParagraphAlignment.Right;
        }

        return ParagraphAlignment.Left;
    }

    private static IReadOnlyList<double> ResolveColumnWidths(
        IReadOnlyList<DocumentTableColumnSpec> columns,
        Section section)
    {
        var totalAvailable = section.PageSetup.PageWidth.Centimeter
            - section.PageSetup.LeftMargin.Centimeter
            - section.PageSetup.RightMargin.Centimeter;

        var fixedWidthTotal = 0d;
        var autoCount = 0;

        foreach (var column in columns)
        {
            if (column.WidthCm is double widthCm && widthCm > 0)
            {
                fixedWidthTotal += widthCm;
            }
            else
            {
                autoCount++;
            }
        }

        var widths = new double[columns.Count];
        var remaining = totalAvailable - fixedWidthTotal;
        var autoWidth = autoCount > 0 ? Math.Max(1.5, remaining / autoCount) : 0;

        for (var i = 0; i < columns.Count; i++)
        {
            widths[i] = columns[i].WidthCm is double widthCm && widthCm > 0 ? widthCm : autoWidth;
        }

        var widthTotal = widths.Sum();
        if (widthTotal > totalAvailable)
        {
            var scale = totalAvailable / widthTotal;
            for (var i = 0; i < widths.Length; i++)
            {
                widths[i] *= scale;
            }
        }

        return widths;
    }

    private static Color ResolveAccentColor(string? raw)
    {
        if (!string.IsNullOrWhiteSpace(raw) && TryParseHexColor(raw, out var color))
        {
            return color;
        }

        return Color.FromRgb(17, 85, 143);
    }

    private static bool TryParseHexColor(string raw, out Color color)
    {
        if (raw.Length == 7 &&
            raw[0] == '#' &&
            byte.TryParse(raw.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(raw.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(raw.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            color = Color.FromRgb(r, g, b);
            return true;
        }

        color = Colors.DarkBlue;
        return false;
    }
}
