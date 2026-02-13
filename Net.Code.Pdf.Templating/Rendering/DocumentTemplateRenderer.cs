using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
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
        GlobalFontSettings.FallbackFontResolver = CenturyGothicFallbackFontResolver.Instance;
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
        if (HasAbsolutePosition(block))
        {
            var frame = AddPositionedFrame(section, block);
            var heading = frame.AddParagraph();
            AddTextWithLineBreaks(heading, block.Text ?? string.Empty);
            ApplyHeadingFont(heading, block);
            heading.Format.Alignment = ResolveAlignment(block.Alignment);
            return;
        }

        var flowHeading = section.AddParagraph();
        AddTextWithLineBreaks(flowHeading, block.Text ?? string.Empty);
        ApplyHeadingFont(flowHeading, block);
        flowHeading.Format.SpaceAfter = Unit.FromCentimeter(0.25);
        flowHeading.Format.Alignment = ResolveAlignment(block.Alignment);
    }

    private static void RenderParagraph(Section section, DocumentBlockSpec block)
    {
        if (HasAbsolutePosition(block))
        {
            var frame = AddPositionedFrame(section, block);
            var paragraph = frame.AddParagraph();
            AddTextWithLineBreaks(paragraph, block.Text ?? string.Empty);
            ApplyParagraphFont(paragraph, block);
            paragraph.Format.Alignment = ResolveAlignment(block.Alignment);
            return;
        }

        var flowParagraph = section.AddParagraph();
        AddTextWithLineBreaks(flowParagraph, block.Text ?? string.Empty);
        ApplyParagraphFont(flowParagraph, block);
        flowParagraph.Format.SpaceAfter = Unit.FromCentimeter(0.15);
        flowParagraph.Format.Alignment = ResolveAlignment(block.Alignment);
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
        if (HasAbsolutePosition(block))
        {
            var frame = AddPositionedFrame(section, block);
            var paragraph = frame.AddParagraph();
            paragraph.Format.Alignment = ResolveAlignment(block.Alignment);

            var positionedImage = paragraph.AddImage(block.ImagePath ?? string.Empty);
            positionedImage.LockAspectRatio = block.KeepAspectRatio ?? true;

            if (block.WidthCm is > 0)
            {
                positionedImage.Width = Unit.FromCentimeter(block.WidthCm.Value);
            }

            if (block.HeightCm is > 0)
            {
                positionedImage.Height = Unit.FromCentimeter(block.HeightCm.Value);
            }

            return;
        }

        var flowParagraph = section.AddParagraph();
        flowParagraph.Format.Alignment = ResolveAlignment(block.Alignment);
        var image = flowParagraph.AddImage(block.ImagePath ?? string.Empty);
        image.LockAspectRatio = block.KeepAspectRatio ?? true;

        if (block.WidthCm is > 0)
        {
            image.Width = Unit.FromCentimeter(block.WidthCm.Value);
        }

        if (block.HeightCm is > 0)
        {
            image.Height = Unit.FromCentimeter(block.HeightCm.Value);
        }

        flowParagraph.Format.SpaceAfter = Unit.FromCentimeter(0.2);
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

    private static TextFrame AddPositionedFrame(Section section, DocumentBlockSpec block)
    {
        if (block.LeftCm is not { } leftCm || block.TopCm is not { } topCm)
        {
            throw new InvalidOperationException("Positioned frame requires both leftCm and topCm.");
        }

        var frame = section.AddTextFrame();
        frame.RelativeHorizontal = RelativeHorizontal.Page;
        frame.RelativeVertical = RelativeVertical.Page;
        frame.Left = Unit.FromCentimeter(leftCm);
        frame.Top = Unit.FromCentimeter(topCm);

        var widthCm = block.WidthCm is > 0
            ? block.WidthCm.Value
            : Math.Max(1.0, section.PageSetup.PageWidth.Centimeter - leftCm - section.PageSetup.RightMargin.Centimeter);
        frame.Width = Unit.FromCentimeter(widthCm);

        if (block.HeightCm is > 0)
        {
            frame.Height = Unit.FromCentimeter(block.HeightCm.Value);
        }

        var paddingCm = block.PaddingCm ?? 0;
        frame.MarginLeft = Unit.FromCentimeter(paddingCm);
        frame.MarginRight = Unit.FromCentimeter(paddingCm);
        frame.MarginTop = Unit.FromCentimeter(paddingCm);
        frame.MarginBottom = Unit.FromCentimeter(paddingCm);

        if (block.Border == true)
        {
            frame.LineFormat.Width = Unit.FromPoint(0.5);
            frame.LineFormat.Color = Colors.Black;
        }
        else
        {
            frame.LineFormat.Visible = false;
        }

        frame.WrapFormat.Style = WrapStyle.Through;
        return frame;
    }

    private static void AddTextWithLineBreaks(Paragraph paragraph, string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            if (!string.IsNullOrEmpty(lines[i]))
            {
                paragraph.AddText(lines[i]);
            }

            if (i < lines.Length - 1)
            {
                paragraph.AddLineBreak();
            }
        }
    }

    private static bool HasAbsolutePosition(DocumentBlockSpec block)
    {
        return block.LeftCm.HasValue && block.TopCm.HasValue;
    }

    private static void ApplyHeadingFont(Paragraph heading, DocumentBlockSpec block)
    {
        heading.Format.Font.Size = block.FontSize ?? block.Level switch
        {
            2 => 14,
            3 => 12,
            _ => 18
        };
        heading.Format.Font.Bold = block.Bold ?? true;

        if (block.Italic.HasValue)
        {
            heading.Format.Font.Italic = block.Italic.Value;
        }
    }

    private static void ApplyParagraphFont(Paragraph paragraph, DocumentBlockSpec block)
    {
        if (block.FontSize is > 0)
        {
            paragraph.Format.Font.Size = block.FontSize.Value;
        }

        if (block.Bold.HasValue)
        {
            paragraph.Format.Font.Bold = block.Bold.Value;
        }

        if (block.Italic.HasValue)
        {
            paragraph.Format.Font.Italic = block.Italic.Value;
        }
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

        if (alignment?.Equals("Justify", StringComparison.OrdinalIgnoreCase) == true)
        {
            return ParagraphAlignment.Justify;
        }

        return ParagraphAlignment.Left;
    }

    private static IReadOnlyList<double> ResolveColumnWidths(
        IReadOnlyList<DocumentTableColumnSpec> columns,
        Section section)
    {
        var pageWidthCm = ResolvePageWidthCm(section.PageSetup);
        var totalAvailable = pageWidthCm
            - section.PageSetup.LeftMargin.Centimeter
            - section.PageSetup.RightMargin.Centimeter;
        totalAvailable = Math.Max(1.5, totalAvailable);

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

    private static double ResolvePageWidthCm(PageSetup pageSetup)
    {
        var explicitWidthCm = pageSetup.PageWidth.Centimeter;
        if (explicitWidthCm > 0)
        {
            return explicitWidthCm;
        }

        var (portraitWidthCm, portraitHeightCm) = pageSetup.PageFormat switch
        {
            PageFormat.Letter => (21.59, 27.94),
            _ => (21.0, 29.7)
        };

        return pageSetup.Orientation == Orientation.Landscape
            ? portraitHeightCm
            : portraitWidthCm;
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

    private sealed class CenturyGothicFallbackFontResolver : IFontResolver
    {
        public static CenturyGothicFallbackFontResolver Instance { get; } = new();

        private const string FamilyCenturyGothic = "Century Gothic";
        private const string FamilyCenturyGothicCompact = "CenturyGothic";

        private const string FaceRegular = "CenturyGothic#Regular";
        private const string FaceBold = "CenturyGothic#Bold";
        private const string FaceItalic = "CenturyGothic#Italic";
        private const string FaceBoldItalic = "CenturyGothic#BoldItalic";

        private static readonly Lazy<IReadOnlyDictionary<string, byte[]>> FontData = new(LoadFontData);

        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
        {
            if (!familyName.Equals(FamilyCenturyGothic, StringComparison.OrdinalIgnoreCase) &&
                !familyName.Equals(FamilyCenturyGothicCompact, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var faceName = (bold, italic) switch
            {
                (true, true) => FaceBoldItalic,
                (true, false) => FaceBold,
                (false, true) => FaceItalic,
                _ => FaceRegular
            };

            return new FontResolverInfo(faceName);
        }

        public byte[]? GetFont(string faceName)
        {
            if (FontData.Value.TryGetValue(faceName, out var bytes))
            {
                return bytes;
            }

            return null;
        }

        private static IReadOnlyDictionary<string, byte[]> LoadFontData()
        {
            var fonts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var fontsDirectory = Path.Combine(windowsDirectory, "Fonts");

            AddFontIfExists(fonts, FaceRegular, Path.Combine(fontsDirectory, "GOTHIC.TTF"));
            AddFontIfExists(fonts, FaceBold, Path.Combine(fontsDirectory, "GOTHICB.TTF"));
            AddFontIfExists(fonts, FaceItalic, Path.Combine(fontsDirectory, "GOTHICI.TTF"));
            AddFontIfExists(fonts, FaceBoldItalic, Path.Combine(fontsDirectory, "GOTHICBI.TTF"));

            if (fonts.TryGetValue(FaceRegular, out var regularBytes))
            {
                fonts.TryAdd(FaceBold, regularBytes);
                fonts.TryAdd(FaceItalic, regularBytes);
                fonts.TryAdd(FaceBoldItalic, regularBytes);
            }

            return fonts;
        }

        private static void AddFontIfExists(IDictionary<string, byte[]> fonts, string faceName, string path)
        {
            if (File.Exists(path))
            {
                fonts[faceName] = File.ReadAllBytes(path);
            }
        }
    }
}
