using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>
/// An SVG file converted to a PDF form XObject: vector paths, solid colours and shading patterns for gradients,
/// with a box of the SVG's natural size in points (CSS pixels at 96 per inch). Every element is drawn with its own
/// <c>q … cm … Q</c>, so the form's content stays in form space, where its patterns live too. Opacity that applies
/// to more than one paint (a group, or a shape with fill and stroke) is drawn as a transparency group.
/// <see cref="Create"/> does all the parsing and checking, so validation rejects what rendering would.
/// </summary>
internal sealed class SvgImage : IPaintedXObject
{
    public const double PointsPerPixel = 0.75;

    private readonly byte[] _content;
    private readonly Converter _converter;
    private readonly Viewport _viewport;

    private SvgImage(string contentHash, Viewport viewport, byte[] content, Converter converter, SvgDocument document)
    {
        ContentHash = contentHash;
        BoxWidth = viewport.WidthPoints;
        BoxHeight = viewport.HeightPoints;
        _viewport = viewport;
        _content = content;
        _converter = converter;
        Document = document;
    }

    public string ContentHash { get; }

    public double BoxWidth { get; }

    public double BoxHeight { get; }

    /// <summary>The parsed drawing (only the supported elements), for the SVG pages.</summary>
    public SvgDocument Document { get; }

    /// <summary>Whether the drawing has text, which <see cref="Write(PdfWriter, ISvgFontWriter)"/> writes.</summary>
    public bool HasText => Document.HasText;

    /// <summary>
    /// The runs of each <c>text</c> element (with the style it was drawn in), laid out with the fonts given to
    /// <see cref="Create"/>; empty without them.
    /// </summary>
    public IReadOnlyDictionary<(SvgElement Text, SvgStyle Style), IReadOnlyList<SvgTextRun>> TextRuns => _converter.TextRuns;

    /// <summary>
    /// Parses and converts an SVG file; throws <see cref="InvalidOperationException"/> naming <paramref name="label"/>.
    /// With <paramref name="fonts"/> its text is laid out in the document's fonts; without, only checked.
    /// </summary>
    public static SvgImage Create(byte[] svg, string label, ISvgFonts? fonts = null)
    {
        try
        {
            var document = SvgDocument.Parse(svg);
            var viewport = Viewport.Of(document.Root);
            var converter = new Converter(document, viewport, fonts, null, null);
            var content = new PdfContentBuilder();
            converter.RenderRoot(content);
            return new SvgImage(PdfImage.HashOf(svg), viewport, content.ToArray(), converter, document);
        }
        catch (SvgException ex)
        {
            throw Failure(label, ex);
        }
    }

    private static InvalidOperationException Failure(string label, SvgException ex)
    {
        var where = ex.Line > 0 ? $" (line {ex.Line} of the SVG)" : string.Empty;
        return new InvalidOperationException($"{label} is not a supported SVG image: {ex.Message}{where}.", ex);
    }

    public PdfReference Write(PdfWriter writer) => Write(writer, _converter, _content);

    /// <summary>
    /// Writes the image with its text shown in the painter's fonts: the drawing is converted again, with the runs
    /// laid out by <see cref="Create"/>, so the glyphs it uses are in the document's subsets.
    /// </summary>
    public PdfReference Write(PdfWriter writer, ISvgFontWriter fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        if (!HasText)
        {
            return Write(writer);
        }

        var converter = new Converter(Document, _viewport, null, fonts, _converter.TextRuns);
        var content = new PdfContentBuilder();
        converter.RenderRoot(content);
        return Write(writer, converter, content.ToArray());
    }

    private PdfReference Write(PdfWriter writer, Converter converter, byte[] formContent)
    {
        ArgumentNullException.ThrowIfNull(writer);
        PdfDictionary? fontResources = null;
        if (converter.Fonts.Count > 0)
        {
            fontResources = new PdfDictionary();
            foreach (var (name, reference) in converter.Fonts)
            {
                fontResources[name] = reference;
            }
        }

        // Graphics states and patterns are shared by every form; the XObjects differ: a group (numbered after the
        // groups nested in it) lists only the groups before it, so no form refers to itself.
        PdfReference? states = null;
        if (converter.GraphicsStates.Count > 0)
        {
            var dictionary = new PdfDictionary();
            foreach (var (name, fillAlpha, strokeAlpha) in converter.GraphicsStates)
            {
                dictionary[name] = new PdfDictionary { ["Type"] = PdfName.Of("ExtGState"), ["ca"] = fillAlpha, ["CA"] = strokeAlpha };
            }

            states = writer.Add(dictionary);
        }

        PdfReference? patterns = null;
        if (converter.Patterns.Count > 0)
        {
            var dictionary = new PdfDictionary();
            foreach (var (name, pattern) in converter.Patterns)
            {
                dictionary[name] = pattern;
            }

            patterns = writer.Add(dictionary);
        }

        var groups = new PdfDictionary();
        foreach (var (name, content) in converter.Groups)
        {
            var reference = writer.Add(Form(content, Resources(states, patterns, groups, fontResources), transparencyGroup: true));
            var next = new PdfDictionary();
            foreach (var (key, value) in groups)
            {
                next[key] = value;
            }

            next[name] = reference;
            groups = next;
        }

        return writer.Add(Form(formContent, Resources(states, patterns, groups, fontResources), transparencyGroup: false));
    }

    private static PdfDictionary Resources(PdfReference? states, PdfReference? patterns, PdfDictionary groups, PdfDictionary? fonts)
    {
        var resources = new PdfDictionary();
        if (fonts is not null)
        {
            resources["Font"] = fonts;
        }

        if (states is not null)
        {
            resources["ExtGState"] = states;
        }

        if (patterns is not null)
        {
            resources["Pattern"] = patterns;
        }

        if (groups.Count > 0)
        {
            resources["XObject"] = groups;
        }

        return resources;
    }

    private PdfStream Form(byte[] content, PdfDictionary resources, bool transparencyGroup)
    {
        var dictionary = new PdfDictionary
        {
            ["Type"] = PdfName.Of("XObject"),
            ["Subtype"] = PdfName.Of("Form"),
            ["BBox"] = PdfArray.Of(0, 0, BoxWidth, BoxHeight),
            ["Resources"] = resources,
        };

        if (transparencyGroup)
        {
            dictionary["Group"] = new PdfDictionary { ["Type"] = PdfName.Of("Group"), ["S"] = PdfName.Of("Transparency") };
        }

        return new PdfStream(dictionary, content);
    }

    /// <summary>The viewport in pixels and points, the <c>viewBox</c>, and the matrix from user units to form space.</summary>
    private sealed record Viewport(double WidthPoints, double HeightPoints, double ViewWidth, double ViewHeight, SvgMatrix ToForm)
    {
        public double Diagonal => Math.Sqrt(((ViewWidth * ViewWidth) + (ViewHeight * ViewHeight)) / 2);

        public static Viewport Of(SvgElement root)
        {
            var line = root.Line;
            double[]? viewBox = null;
            if (root["viewBox"] is { } viewBoxText)
            {
                viewBox = SvgNumbers.List(viewBoxText, "viewBox", line);
                if (viewBox.Length != 4 || viewBox[2] <= 0 || viewBox[3] <= 0)
                {
                    throw new SvgException($"viewBox=\"{viewBoxText}\" must be four numbers with a positive width and height", line);
                }
            }

            // A missing or percentage width/height means: the size the viewBox gives.
            double? Size(string name) => root[name] is { } text && !text.Trim().EndsWith('%') ? SvgNumbers.Length(text, name, line, 0) : null;
            var width = Size("width");
            var height = Size("height");

            double viewportWidth, viewportHeight;
            if (width is { } w && height is { } h)
            {
                (viewportWidth, viewportHeight) = (w, h);
            }
            else if (viewBox is not null)
            {
                (viewportWidth, viewportHeight) = (width, height) switch
                {
                    ({ } onlyWidth, null) => (onlyWidth, onlyWidth * viewBox[3] / viewBox[2]),
                    (null, { } onlyHeight) => (onlyHeight * viewBox[2] / viewBox[3], onlyHeight),
                    _ => (viewBox[2], viewBox[3]),
                };
            }
            else
            {
                throw new SvgException("the <svg> element needs a width and a height, or a viewBox, to have a size", line);
            }

            if (viewportWidth <= 0 || viewportHeight <= 0)
            {
                throw new SvgException("the <svg> element's width and height must be positive", line);
            }

            // 200 inches, the largest PDF page: anything bigger is a mistake (or a viewBox of almost no width).
            const double MaxPixels = 200 * 96;
            if (viewportWidth > MaxPixels || viewportHeight > MaxPixels)
            {
                throw new SvgException(string.Create(CultureInfo.InvariantCulture, $"the <svg> element is {viewportWidth:0.##} x {viewportHeight:0.##} pixels; at most {MaxPixels} (200 inches) each way is supported"), line);
            }

            viewBox ??= [0, 0, viewportWidth, viewportHeight];
            var toViewport = ViewBoxTransform(root["preserveAspectRatio"], viewBox, viewportWidth, viewportHeight, line);
            var heightPoints = viewportHeight * PointsPerPixel;
            var toForm = toViewport
                .Then(SvgMatrix.Scale(PointsPerPixel, -PointsPerPixel))
                .Then(SvgMatrix.Translate(0, heightPoints));
            return new Viewport(viewportWidth * PointsPerPixel, heightPoints, viewBox[2], viewBox[3], toForm);
        }

        private static SvgMatrix ViewBoxTransform(string? preserve, double[] viewBox, double width, double height, int line)
        {
            var parts = (preserve ?? "xMidYMid meet").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0] == "defer")
            {
                parts = parts[1..];
            }

            var align = parts.Length > 0 ? parts[0] : "xMidYMid";
            var slice = parts.Length > 1 && parts[1] == "slice";
            var scaleX = width / viewBox[2];
            var scaleY = height / viewBox[3];
            if (align == "none")
            {
                return SvgMatrix.Translate(-viewBox[0], -viewBox[1]).Then(SvgMatrix.Scale(scaleX, scaleY));
            }

            if (align.Length != 8 || !align.StartsWith('x') || align[4] != 'Y')
            {
                throw new SvgException($"preserveAspectRatio=\"{preserve}\" is not valid", line);
            }

            double Fraction(string position) => position switch
            {
                "Min" => 0,
                "Mid" => 0.5,
                "Max" => 1,
                _ => throw new SvgException($"preserveAspectRatio=\"{preserve}\" is not valid", line),
            };

            var scale = slice ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
            var offsetX = Fraction(align[1..4]) * (width - (viewBox[2] * scale));
            var offsetY = Fraction(align[5..8]) * (height - (viewBox[3] * scale));
            return SvgMatrix.Translate(-viewBox[0], -viewBox[1])
                .Then(SvgMatrix.Scale(scale, scale))
                .Then(SvgMatrix.Translate(offsetX, offsetY));
        }
    }

    /// <summary>A resolved paint: a solid colour or a pattern resource, with its alpha.</summary>
    private readonly record struct Paint(SvgColor Color, string? Pattern, double Alpha);

    /// <summary>Walks the element tree and writes content, collecting the graphics states, patterns and groups.</summary>
    private sealed class Converter(
        SvgDocument document,
        Viewport viewport,
        ISvgFonts? fonts,
        ISvgFontWriter? fontWriter,
        IReadOnlyDictionary<(SvgElement, SvgStyle), IReadOnlyList<SvgTextRun>>? laidOut)
    {
        private readonly SvgBudget _budget = new();
        private readonly Dictionary<(SvgElement, SvgStyle), IReadOnlyList<SvgTextRun>> _textRuns = [];

        /// <summary>The runs of each text element laid out in this conversion (with fonts).</summary>
        public IReadOnlyDictionary<(SvgElement Text, SvgStyle Style), IReadOnlyList<SvgTextRun>> TextRuns => laidOut ?? _textRuns;

        /// <summary>The fonts the text was shown in (with a font writer), by resource name.</summary>
        public SortedDictionary<string, PdfReference> Fonts { get; } = new(StringComparer.Ordinal);
        private readonly Dictionary<(double, double), string> _statesByAlpha = [];
        private readonly HashSet<SvgElement> _useStack = [];

        public List<(string Name, double FillAlpha, double StrokeAlpha)> GraphicsStates { get; } = [];

        public List<(string Name, PdfDictionary Pattern)> Patterns { get; } = [];

        public List<(string Name, byte[] Content)> Groups { get; } = [];

        public void RenderRoot(PdfContentBuilder content) => Render(document.Root, new SvgStyle(), viewport.ToForm, content, useDepth: 0);

        private void Render(SvgElement element, SvgStyle parentStyle, SvgMatrix parentMatrix, PdfContentBuilder content, int useDepth)
        {
            if (element.Name is "defs" or "linearGradient" or "radialGradient" or "stop"
                || element["display"]?.Trim() == "none")
            {
                return;
            }

            _budget.AddElement(element.Line);
            var style = parentStyle.Apply(element, viewport.Diagonal);
            var matrix = element["transform"] is { } transform
                ? SvgTransforms.Parse(transform, element.Line).Then(parentMatrix)
                : parentMatrix;
            if (!matrix.IsFinite)
            {
                throw new SvgException($"the transforms of <{element.Name}> scale or move it out of range", element.Line);
            }

            if (matrix.IsSingular)
            {
                // A transform that flattens the element to a line or a point: SVG doesn't draw it.
                return;
            }

            var opacity = element["opacity"] is { } opacityText
                ? Math.Clamp(SvgNumbers.Fraction(opacityText, "opacity", element.Line), 0, 1)
                : 1;
            if (opacity == 0)
            {
                return;
            }

            switch (element.Name)
            {
                case "svg" or "g":
                    InGroup(opacity, content, target =>
                    {
                        foreach (var child in element.Children)
                        {
                            Render(child, style, matrix, target, useDepth);
                        }
                    });
                    break;
                case "use":
                    RenderUse(element, style, matrix, opacity, content, useDepth);
                    break;
                case "text":
                    RenderText(element, style, matrix, opacity, content);
                    break;
                default:
                    if (Shape(element) is { IsEmpty: false } path)
                    {
                        PaintPath(path, element, style, matrix, opacity, content);
                    }

                    break;
            }
        }

        private void RenderText(SvgElement element, SvgStyle style, SvgMatrix matrix, double opacity, PdfContentBuilder content)
        {
            var pieces = SvgText.Pieces(element, style, viewport.ViewWidth, viewport.ViewHeight, viewport.Diagonal)
                .Where(piece => piece.Style.FontSize > 0)
                .ToArray();
            if (pieces.Length == 0)
            {
                return;
            }

            foreach (var piece in pieces)
            {
                _budget.AddPathCommand(piece.Line);
            }

            if (fonts is not null && !_textRuns.ContainsKey((element, style)))
            {
                _textRuns[(element, style)] = SvgText.Layout(pieces, fonts);
            }

            if (fontWriter is null || !TextRuns.TryGetValue((element, style), out var runs))
            {
                return;
            }

            // The runs of one style together: a <tspan> may have its own colours.
            var parts = new List<(List<SvgTextRun> Runs, Paint? Fill, Paint? Stroke)>();
            foreach (var run in runs.Where(run => run.Style.Visible))
            {
                if (parts.Count > 0 && parts[^1].Runs[^1].Style == run.Style)
                {
                    parts[^1].Runs.Add(run);
                    continue;
                }

                var fill = TextPaint(run.Style.Fill, run.Style);
                var stroke = run.Style.StrokeWidth <= 0 ? null : TextPaint(run.Style.Stroke, run.Style);
                if (fill is not null || stroke is not null)
                {
                    parts.Add(([run], fill, stroke));
                }
            }

            if (opacity < 1 && parts.Any(part => part.Fill is not null && part.Stroke is not null))
            {
                InGroup(opacity, content, group => parts.ForEach(part => DrawText(part.Runs, part.Runs[0].Style, matrix, part.Fill, part.Stroke, group)));
                return;
            }

            foreach (var (drawn, fill, stroke) in parts)
            {
                DrawText(
                    drawn,
                    drawn[0].Style,
                    matrix,
                    fill is { } f ? f with { Alpha = f.Alpha * opacity } : null,
                    stroke is { } s ? s with { Alpha = s.Alpha * opacity } : null,
                    content);
            }
        }

        private static Paint? TextPaint(SvgPaint paint, SvgStyle style) => paint.Kind switch
        {
            SvgPaintKind.None => null,
            SvgPaintKind.CurrentColor => new Paint(style.Color, null, style.Color.Alpha),
            _ => new Paint(paint.Color, null, paint.Color.Alpha),
        };

        // The runs as text in the element's user space; the text matrix flips y back so the glyphs stand upright.
        private void DrawText(IReadOnlyList<SvgTextRun> runs, SvgStyle style, SvgMatrix matrix, Paint? fill, Paint? stroke, PdfContentBuilder content)
        {
            var fillAlpha = fill?.Alpha * style.FillOpacity ?? 1;
            var strokeAlpha = stroke?.Alpha * style.StrokeOpacity ?? 1;
            content.SaveState().Transform(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F);
            if (fillAlpha < 1 || strokeAlpha < 1)
            {
                content.SetGraphicsState(GraphicsState(fillAlpha, strokeAlpha));
            }

            if (fill is { } f)
            {
                content.SetFillColor(f.Color.R / 255d, f.Color.G / 255d, f.Color.B / 255d);
            }

            if (stroke is { } s)
            {
                content.SetStrokeColor(s.Color.R / 255d, s.Color.G / 255d, s.Color.B / 255d)
                    .SetLineWidth(style.StrokeWidth)
                    .SetLineStyle(style.LineCap, style.LineJoin, style.MiterLimit);
            }

            content.BeginText();
            if (stroke is not null)
            {
                content.SetTextRenderingMode(fill is null ? 1 : 2);
            }

            foreach (var run in runs)
            {
                var (name, reference) = fontWriter!.Use(run.Face);
                Fonts[name] = reference;
                content.SetFont(name, run.FontSize).SetTextMatrix(1, 0, 0, -1, run.X, run.Y);
                fontWriter.Show(content, run.Face, run.Text);
            }

            content.EndText().RestoreState();
        }

        private void RenderUse(SvgElement use, SvgStyle style, SvgMatrix matrix, double opacity, PdfContentBuilder content, int useDepth)
        {
            var line = use.Line;
            var target = Reference(use["href"], "<use>", line);
            if (target.Name is "linearGradient" or "radialGradient" or "stop")
            {
                return;
            }

            if (useDepth >= SvgBudget.MaxUseDepth)
            {
                throw new SvgException($"<use> references are nested more than {SvgBudget.MaxUseDepth} deep", line);
            }

            if (!_useStack.Add(target))
            {
                throw new SvgException($"<use href=\"{use["href"]}\"> refers to itself (a reference cycle)", line);
            }

            var x = use["x"] is { } xText ? SvgNumbers.Length(xText, "x", line, viewport.ViewWidth) : 0;
            var y = use["y"] is { } yText ? SvgNumbers.Length(yText, "y", line, viewport.ViewHeight) : 0;
            var placed = SvgMatrix.Translate(x, y).Then(matrix);
            InGroup(opacity, content, inner => Render(target, style, placed, inner, useDepth + 1));
            _useStack.Remove(target);
        }

        // Draws directly, or (opacity below 1) into a transparency group painted with that opacity.
        private void InGroup(double opacity, PdfContentBuilder content, Action<PdfContentBuilder> draw)
        {
            if (opacity >= 1)
            {
                draw(content);
                return;
            }

            var group = new PdfContentBuilder();
            draw(group);
            var name = $"Fm{Groups.Count + 1}";
            Groups.Add((name, group.ToArray()));
            content.SaveState()
                .SetGraphicsState(GraphicsState(opacity, opacity))
                .PaintXObject(name)
                .RestoreState();
        }

        private SvgPath? Shape(SvgElement element)
        {
            var line = element.Line;
            double X(string name, double fallback = 0) => element[name] is { } text ? SvgNumbers.Length(text, name, line, viewport.ViewWidth) : fallback;
            double Y(string name, double fallback = 0) => element[name] is { } text ? SvgNumbers.Length(text, name, line, viewport.ViewHeight) : fallback;
            double D(string name) => element[name] is { } text ? SvgNumbers.Length(text, name, line, viewport.Diagonal) : 0;

            switch (element.Name)
            {
                case "path":
                    return element["d"] is { Length: > 0 } data ? PathData(data, line) : null;
                case "rect":
                    {
                        var (width, height) = (X("width"), Y("height"));
                        if (width <= 0 || height <= 0)
                        {
                            return null;
                        }

                        var rx = element["rx"] is not null ? X("rx") : element["ry"] is not null ? Y("ry") : 0;
                        var ry = element["ry"] is not null ? Y("ry") : rx;
                        _budget.AddPathCommand(line);
                        return SvgPath.Rectangle(X("x"), Y("y"), width, height, rx, ry);
                    }

                case "circle":
                    {
                        var r = D("r");
                        _budget.AddPathCommand(line);
                        return r > 0 ? SvgPath.Ellipse(X("cx"), Y("cy"), r, r) : null;
                    }

                case "ellipse":
                    {
                        var (rx, ry) = (X("rx"), Y("ry"));
                        _budget.AddPathCommand(line);
                        return rx > 0 && ry > 0 ? SvgPath.Ellipse(X("cx"), Y("cy"), rx, ry) : null;
                    }

                case "line":
                    {
                        _budget.AddPathCommand(line);
                        var path = new SvgPath();
                        path.MoveTo(X("x1"), Y("y1"));
                        path.LineTo(X("x2"), Y("y2"));
                        return path;
                    }

                case "polyline" or "polygon":
                    return element["points"] is { } points ? SvgPath.Polyline(points, element.Name == "polygon", line, _budget) : null;
                default:
                    return null;
            }
        }

        private SvgPath PathData(string data, int line)
        {
            try
            {
                return SvgPath.Parse(data, line, _budget);
            }
            catch (SvgException ex)
            {
                var shown = data.Length <= 40 ? data : data[..40] + "…";
                throw new SvgException($"<path d=\"{shown}\">: {ex.Message}", line);
            }
        }

        private void PaintPath(SvgPath path, SvgElement element, SvgStyle style, SvgMatrix matrix, double opacity, PdfContentBuilder content)
        {
            if (!style.Visible)
            {
                return;
            }

            var fill = Resolve(style.Fill, style, path, matrix, element, "fill");
            var stroke = style.StrokeWidth > 0 ? Resolve(style.Stroke, style, path, matrix, element, "stroke") : null;
            if (fill is null && stroke is null)
            {
                return;
            }

            // One opacity over fill and stroke together is a group; over one paint it is that paint's alpha.
            if (opacity < 1 && fill is not null && stroke is not null)
            {
                InGroup(opacity, content, group => Draw(path, style, matrix, fill, stroke, group));
                return;
            }

            Draw(path, style, matrix, fill is { } f ? f with { Alpha = f.Alpha * opacity } : null, stroke is { } s ? s with { Alpha = s.Alpha * opacity } : null, content);
        }

        private void Draw(SvgPath path, SvgStyle style, SvgMatrix matrix, Paint? fill, Paint? stroke, PdfContentBuilder content)
        {
            var fillAlpha = fill?.Alpha * style.FillOpacity ?? 1;
            var strokeAlpha = stroke?.Alpha * style.StrokeOpacity ?? 1;
            content.SaveState().Transform(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F);
            if (fillAlpha < 1 || strokeAlpha < 1)
            {
                content.SetGraphicsState(GraphicsState(fillAlpha, strokeAlpha));
            }

            if (fill is { } f)
            {
                if (f.Pattern is { } pattern)
                {
                    content.SetFillPattern(pattern);
                }
                else
                {
                    content.SetFillColor(f.Color.R / 255d, f.Color.G / 255d, f.Color.B / 255d);
                }
            }

            if (stroke is { } s)
            {
                if (s.Pattern is { } pattern)
                {
                    content.SetStrokePattern(pattern);
                }
                else
                {
                    content.SetStrokeColor(s.Color.R / 255d, s.Color.G / 255d, s.Color.B / 255d);
                }

                content.SetLineWidth(style.StrokeWidth).SetLineStyle(style.LineCap, style.LineJoin, style.MiterLimit);
                if (style.DashArray.Count > 0)
                {
                    content.SetDash(style.DashArray, style.DashOffset);
                }
            }

            foreach (var segment in path.Segments)
            {
                switch (segment.Kind)
                {
                    case SvgSegmentKind.MoveTo:
                        content.MoveTo(segment.X, segment.Y);
                        break;
                    case SvgSegmentKind.LineTo:
                        content.LineTo(segment.X, segment.Y);
                        break;
                    case SvgSegmentKind.CubicTo:
                        content.CurveTo(segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X, segment.Y);
                        break;
                    default:
                        content.ClosePath();
                        break;
                }
            }

            content.Paint(fill is not null, stroke is not null, style.EvenOdd).RestoreState();
        }

        private string GraphicsState(double fillAlpha, double strokeAlpha)
        {
            var key = (Math.Round(fillAlpha, 4), Math.Round(strokeAlpha, 4));
            if (!_statesByAlpha.TryGetValue(key, out var name))
            {
                name = $"GS{GraphicsStates.Count + 1}";
                _statesByAlpha[key] = name;
                GraphicsStates.Add((name, key.Item1, key.Item2));
            }

            return name;
        }

        private SvgElement Reference(string? href, string what, int line)
        {
            if (href is null || !href.Trim().StartsWith('#'))
            {
                throw new SvgException(href is null
                    ? $"{what} has no href"
                    : $"{what} refers to \"{href}\"; only references to elements in the same SVG (#id) are supported", line);
            }

            var id = href.Trim()[1..];
            return document.Ids.TryGetValue(id, out var target)
                ? target
                : throw new SvgException($"{what} refers to \"#{id}\", which this SVG doesn't contain (or which isn't supported)", line);
        }

        private Paint? Resolve(SvgPaint paint, SvgStyle style, SvgPath path, SvgMatrix matrix, SvgElement element, string property)
        {
            switch (paint.Kind)
            {
                case SvgPaintKind.None:
                    return null;
                case SvgPaintKind.Color:
                    return new Paint(paint.Color, null, paint.Color.Alpha);
                case SvgPaintKind.CurrentColor:
                    return new Paint(style.Color, null, style.Color.Alpha);
            }

            if (document.Ids.TryGetValue(paint.GradientId!, out var target) && target.Name is "linearGradient" or "radialGradient")
            {
                return Gradient(target, path, matrix, element.Line);
            }

            if (paint.Fallback is { } fallback)
            {
                return Resolve(fallback, style, path, matrix, element, property);
            }

            throw new SvgException(
                $"{property}=\"url(#{paint.GradientId})\" on <{element.Name}> doesn't refer to a linear or radial gradient in this SVG (patterns aren't supported)",
                element.Line);
        }

        private Paint? Gradient(SvgElement gradient, SvgPath path, SvgMatrix matrix, int line)
        {
            // The gradient and the ones it inherits from through href, nearest first.
            var chain = new List<SvgElement> { gradient };
            while (chain[^1]["href"] is { } href)
            {
                var next = Reference(href, $"<{chain[^1].Name}>", chain[^1].Line);
                if (next.Name is not ("linearGradient" or "radialGradient"))
                {
                    break;
                }

                if (chain.Contains(next) || chain.Count > SvgBudget.MaxUseDepth)
                {
                    throw new SvgException($"gradient \"{gradient["id"]}\" inherits from itself (an href cycle)", gradient.Line);
                }

                chain.Add(next);
            }

            string? Attribute(string name, bool sameKind = false) =>
                chain.Where(element => !sameKind || element.Name == gradient.Name).Select(element => element[name]).FirstOrDefault(value => value is not null);

            var id = gradient["id"];
            if (Attribute("spreadMethod") is { } spread && spread.Trim() != "pad")
            {
                throw new SvgException($"gradient \"{id}\" has spreadMethod=\"{spread}\"; only \"pad\" is supported", gradient.Line);
            }

            var stops = Stops(chain.FirstOrDefault(element => element.Children.Any(child => child.Name == "stop")));
            if (stops.Count == 0)
            {
                return null;
            }

            var alpha = stops[0].Color.Alpha;
            if (stops.Any(stop => Math.Abs(stop.Color.Alpha - alpha) > 1e-6))
            {
                throw new SvgException($"gradient \"{id}\" has stops with different opacities; only a gradient whose stops share one opacity is supported", gradient.Line);
            }

            var last = stops[^1].Color;
            if (stops.Count == 1)
            {
                return new Paint(last, null, alpha);
            }

            var boundingBox = Attribute("gradientUnits")?.Trim() != "userSpaceOnUse";
            var units = SvgMatrix.Identity;
            if (boundingBox)
            {
                if (path.Bounds() is not { Width: > 0, Height: > 0 } bounds)
                {
                    return null;
                }

                units = new SvgMatrix(bounds.Width, 0, 0, bounds.Height, bounds.X, bounds.Y);
            }

            double Coordinate(string name, string fallback, double percentBase, bool sameKind = true)
            {
                var text = Attribute(name, sameKind) ?? fallback;
                return boundingBox ? SvgNumbers.Fraction(text, name, gradient.Line) : SvgNumbers.Length(text, name, gradient.Line, percentBase);
            }

            var gradientTransform = Attribute("gradientTransform") is { } transform ? SvgTransforms.Parse(transform, gradient.Line) : SvgMatrix.Identity;
            var patternMatrix = gradientTransform.Then(units).Then(matrix);
            if (!patternMatrix.IsFinite)
            {
                throw new SvgException($"gradient \"{id}\" is scaled out of range", gradient.Line);
            }

            if (patternMatrix.IsSingular)
            {
                // A gradient flattened by its transform paints like its last stop.
                return new Paint(last, null, alpha);
            }

            PdfDictionary shading;
            if (gradient.Name == "linearGradient")
            {
                var x1 = Coordinate("x1", "0%", viewport.ViewWidth);
                var y1 = Coordinate("y1", "0%", viewport.ViewHeight);
                var x2 = Coordinate("x2", "100%", viewport.ViewWidth);
                var y2 = Coordinate("y2", "0%", viewport.ViewHeight);
                if (x1 == x2 && y1 == y2)
                {
                    return new Paint(last, null, alpha);
                }

                shading = Shading(2, PdfArray.Of(x1, y1, x2, y2), stops);
            }
            else
            {
                var cx = Coordinate("cx", "50%", viewport.ViewWidth);
                var cy = Coordinate("cy", "50%", viewport.ViewHeight);
                var r = Coordinate("r", "50%", viewport.Diagonal);
                var fx = Attribute("fx", sameKind: true) is not null ? Coordinate("fx", "50%", viewport.ViewWidth) : cx;
                var fy = Attribute("fy", sameKind: true) is not null ? Coordinate("fy", "50%", viewport.ViewHeight) : cy;
                var fr = Coordinate("fr", "0%", viewport.Diagonal);
                if (r <= 0)
                {
                    return new Paint(last, null, alpha);
                }

                // A focal point outside the end circle is moved onto it (SVG 1.1), just inside so PDF draws no cone.
                var distance = Math.Sqrt(((fx - cx) * (fx - cx)) + ((fy - cy) * (fy - cy)));
                if (distance > r * 0.999)
                {
                    var scale = r * 0.999 / distance;
                    (fx, fy) = (cx + ((fx - cx) * scale), cy + ((fy - cy) * scale));
                }

                shading = Shading(3, PdfArray.Of(fx, fy, Math.Clamp(fr, 0, r), cx, cy, r), stops);
            }

            var name = $"P{Patterns.Count + 1}";
            Patterns.Add((name, new PdfDictionary
            {
                ["Type"] = PdfName.Of("Pattern"),
                ["PatternType"] = 2,
                ["Shading"] = shading,
                ["Matrix"] = PdfArray.Of(patternMatrix.A, patternMatrix.B, patternMatrix.C, patternMatrix.D, patternMatrix.E, patternMatrix.F),
            }));
            return new Paint(last, name, alpha);
        }

        private static List<(double Offset, SvgColor Color)> Stops(SvgElement? gradient)
        {
            var stops = new List<(double Offset, SvgColor Color)>();
            if (gradient is null)
            {
                return stops;
            }

            var previous = 0.0;
            foreach (var stop in gradient.Children.Where(child => child.Name == "stop"))
            {
                var line = stop.Line;
                var offset = stop["offset"] is { } offsetText ? Math.Clamp(SvgNumbers.Fraction(offsetText, "offset", line), 0, 1) : 0;
                offset = Math.Max(offset, previous);
                previous = offset;

                var colorText = stop["stop-color"]?.Trim() ?? "black";
                var color = colorText.Equals("currentColor", StringComparison.OrdinalIgnoreCase)
                    ? stop["color"] is { } own ? SvgColor.Parse(own, "color", line) : SvgColor.Black
                    : SvgColor.Parse(colorText, "stop-color", line);
                var opacity = stop["stop-opacity"] is { } opacityText ? Math.Clamp(SvgNumbers.Fraction(opacityText, "stop-opacity", line), 0, 1) : 1;
                stops.Add((offset, color with { Alpha = color.Alpha * opacity }));
            }

            return stops;
        }

        // An axial (2) or radial (3) shading in DeviceRGB, extended at both ends (spreadMethod="pad").
        private static PdfDictionary Shading(int type, PdfArray coordinates, List<(double Offset, SvgColor Color)> stops) => new()
        {
            ["ShadingType"] = type,
            ["ColorSpace"] = PdfName.Of("DeviceRGB"),
            ["Coords"] = coordinates,
            ["Function"] = Function(stops),
            ["Extend"] = PdfArray.Of(true, true),
        };

        // The stops as linear pieces over [0 1]: constant before the first and after the last stop, a zero-length
        // piece dropped (equal offsets make a hard edge). One piece is a type 2 function, more a type 3 stitching.
        private static PdfDictionary Function(List<(double Offset, SvgColor Color)> stops)
        {
            var pieces = new List<(double From, double To, SvgColor Start, SvgColor End)>();
            if (stops[0].Offset > 0)
            {
                pieces.Add((0, stops[0].Offset, stops[0].Color, stops[0].Color));
            }

            for (var i = 0; i + 1 < stops.Count; i++)
            {
                if (stops[i + 1].Offset > stops[i].Offset)
                {
                    pieces.Add((stops[i].Offset, stops[i + 1].Offset, stops[i].Color, stops[i + 1].Color));
                }
            }

            if (stops[^1].Offset < 1)
            {
                pieces.Add((stops[^1].Offset, 1, stops[^1].Color, stops[^1].Color));
            }

            static PdfArray Rgb(SvgColor color) => PdfArray.Of(color.R / 255d, color.G / 255d, color.B / 255d);

            static PdfDictionary Linear(SvgColor start, SvgColor end) => new()
            {
                ["FunctionType"] = 2,
                ["Domain"] = PdfArray.Of(0, 1),
                ["C0"] = Rgb(start),
                ["C1"] = Rgb(end),
                ["N"] = 1,
            };

            if (pieces.Count == 1)
            {
                return Linear(pieces[0].Start, pieces[0].End);
            }

            var functions = new PdfArray();
            var bounds = new PdfArray();
            var encode = new PdfArray();
            for (var i = 0; i < pieces.Count; i++)
            {
                functions.Add(Linear(pieces[i].Start, pieces[i].End));
                encode.Add(0);
                encode.Add(1);
                if (i > 0)
                {
                    bounds.Add(pieces[i].From);
                }
            }

            return new PdfDictionary
            {
                ["FunctionType"] = 3,
                ["Domain"] = PdfArray.Of(0, 1),
                ["Functions"] = functions,
                ["Bounds"] = bounds,
                ["Encode"] = encode,
            };
        }
    }
}
