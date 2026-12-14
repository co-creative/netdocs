using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Images.Svg;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The requirements of specs/svg-images/spec.md, and the SVG scenario of specs/pdf-rendering/spec.md.</summary>
public sealed partial class SvgImageTests
{
    private const string Logo = """
        <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 200 100">
          <rect width="200" height="100" fill="#336699"/>
          <circle cx="50" cy="50" r="30" fill="white" stroke="black" stroke-width="2"/>
        </svg>
        """;

    // --- Drawn as vectors ---

    [Fact]
    public void Render_SvgLogo_IsAFormXObjectWithPathsAndNoRasterImage()
    {
        var bytes = Render(Logo);

        using var pdf = PdfDocument.Open(bytes);
        Assert.Empty(pdf.GetPage(1).GetImages());
        Assert.Contains("Before", pdf.GetPage(1).Text, StringComparison.Ordinal);
        var content = Streams(bytes);
        Assert.Contains(content, stream => stream.Contains(" re", StringComparison.Ordinal) || stream.Contains(" c\n", StringComparison.Ordinal));
        Assert.Contains("/Subtype /Form", Latin1(bytes), StringComparison.Ordinal);
        Assert.Contains("/BBox [0 0 150 75]", Latin1(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_SvgWithoutDeclaredSize_UsesItsNaturalSizeInPoints()
    {
        var page = PageContent(Render(Logo, width: null));

        // 200 x 100 CSS pixels are 150 x 75 points: the form's own box, drawn at scale 1.
        Assert.Matches(@"1 0 0 1 [\d.]+ [\d.]+ cm\n/Im1 Do", page);
    }

    [Fact]
    public void Render_SvgWithAWidth_ScalesTheFormToIt()
    {
        var page = PageContent(Render(Logo, width: 6));

        // 6 cm is 170.07874 pt; the box is 150 pt wide, so the scale is 1.13386 (and the aspect ratio is kept).
        Assert.Matches(@"1\.13386 0 0 1\.13386 [\d.]+ [\d.]+ cm\n/Im1 Do", page);
    }

    [Fact]
    public void Render_SameSvgTwice_IsEmbeddedOnce()
    {
        var bytes = Render(Logo, extraBlock: true);

        Assert.Single(FormXObjects(bytes));
    }

    [Fact]
    public void Render_Svg_IsByteDeterministic()
    {
        Assert.Equal(Render(Logo), Render(Logo));
    }

    [Theory]
    [InlineData("width=\"2in\" height=\"1in\"", 144, 72)]
    [InlineData("width=\"50mm\" height=\"25mm\"", 141.73228, 70.86614)]
    [InlineData("width=\"72pt\" height=\"36pt\"", 72, 36)]
    [InlineData("viewBox=\"0 0 400 300\"", 300, 225)]
    [InlineData("width=\"100%\" viewBox=\"0 0 40 30\"", 30, 22.5)]
    [InlineData("width=\"80\" viewBox=\"0 0 40 30\"", 60, 45)]
    public void NaturalSize_FollowsWidthHeightAndViewBox(string attributes, double width, double height)
    {
        var info = ImageInfo.Read(Svg($"<svg xmlns=\"http://www.w3.org/2000/svg\" {attributes}><rect width=\"1\" height=\"1\"/></svg>"), "image");

        Assert.Equal(ImageFormat.Svg, info.Format);
        Assert.Equal(width, info.NaturalWidth, 4);
        Assert.Equal(height, info.NaturalHeight, 4);
    }

    [Fact]
    public void Convert_ViewBoxAndTransforms_MapUserUnitsToFormSpace()
    {
        // viewBox 0 0 100 50 in 200 x 100 px: 2 px per unit, 1.5 pt per unit, y flipped at 75 pt.
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 100 50">
              <g transform="translate(10 5)"><rect transform="scale(2)" width="10" height="10"/></g>
            </svg>
            """);

        Assert.Contains("3 0 0 -3 15 67.5 cm", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_PathCommands_AreAllDrawn()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <path d="M10-20l5.5.5H30V40h-5v5C1 2 3 4 5 6s1 1 2 2Q5 5 6 6t1 1A5 5 0 0 1 20 20a5 5 0 1 0 5 5zm1 1z" stroke="red"/>
            </svg>
            """);

        Assert.Contains("10 -20 m", content, StringComparison.Ordinal);
        Assert.Contains("15.5 -19.5 l", content, StringComparison.Ordinal);
        Assert.Contains("30 -19.5 l", content, StringComparison.Ordinal);
        Assert.Contains("30 40 l", content, StringComparison.Ordinal);
        Assert.Contains("1 2 3 4 5 6 c", content, StringComparison.Ordinal);
        Assert.EndsWith("\nB\nQ\n", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_Styles_InheritFromGroupsAndStyleAttributeWins()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <g fill="red" stroke="blue" stroke-width="3" stroke-dasharray="2" stroke-linecap="round" stroke-linejoin="bevel">
                <rect width="5" height="5" style="fill: #00ff00; stroke-width: 4" fill="red"/>
              </g>
            </svg>
            """);

        Assert.Contains("0 1 0 rg", content, StringComparison.Ordinal);
        Assert.Contains("0 0 1 RG", content, StringComparison.Ordinal);
        Assert.Contains("4 w", content, StringComparison.Ordinal);
        Assert.Contains("1 J", content, StringComparison.Ordinal);
        Assert.Contains("2 j", content, StringComparison.Ordinal);
        Assert.Contains("[2 2 ] 0 d", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_FillRuleAndNone_ChooseThePaintOperator()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill-rule="evenodd"/>
              <rect width="5" height="5" fill="none" stroke="black"/>
              <rect width="5" height="5" fill="none"/>
              <rect width="5" height="5" display="none" fill="red"/>
            </svg>
            """);

        Assert.Contains("f*", content, StringComparison.Ordinal);
        Assert.Contains("\nS\n", content, StringComparison.Ordinal);
        Assert.DoesNotContain("1 0 0 rg", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_Use_DrawsTheReferencedElementAtItsPosition()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">
              <defs><rect id="box" width="10" height="10" fill="red"/></defs>
              <use href="#box" x="20" y="0"/>
              <use xlink:href="#box" x="40" y="0" fill="blue"/>
            </svg>
            """);

        Assert.Equal(2, Regex.Count(content, "1 0 0 rg"));
        Assert.Contains("0.75 0 0 -0.75 15 75 cm", content, StringComparison.Ordinal);
        Assert.Contains("0.75 0 0 -0.75 30 75 cm", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_Opacity_UsesAlphaOnOnePaintAndAGroupOnSeveral()
    {
        var svg = SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill="red" opacity="0.5"/>
              <rect width="5" height="5" fill="red" stroke="blue" opacity="0.25"/>
              <g opacity="0.75"><rect width="5" height="5"/><rect width="5" height="5"/></g>
            </svg>
            """), "image");
        var bytes = Latin1(WriteForm(svg));

        Assert.Contains("/ca 0.5/CA 1", bytes, StringComparison.Ordinal);
        Assert.Contains("/ca 0.25/CA 0.25", bytes, StringComparison.Ordinal);
        Assert.Contains("/ca 0.75/CA 0.75", bytes, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(bytes, "/S /Transparency"));
    }

    // --- Gradients ---

    [Fact]
    public void Convert_LinearGradient_IsAnAxialShadingPatternOverTheBoundingBox()
    {
        var bytes = Latin1(WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <defs>
                <linearGradient id="g"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
              </defs>
              <rect x="10" y="20" width="40" height="30" fill="url(#g)"/>
            </svg>
            """), "image")));

        Assert.Contains("/PatternType 2", bytes, StringComparison.Ordinal);
        Assert.Contains("/ShadingType 2", bytes, StringComparison.Ordinal);
        Assert.Contains("/Coords [0 0 1 0]", bytes, StringComparison.Ordinal);
        Assert.Contains("/C0 [1 0 0]/C1 [0 0 1]", bytes, StringComparison.Ordinal);
        Assert.Contains("/Extend [true true]", bytes, StringComparison.Ordinal);
        // The box (40 x 30 at 10,20) in user units, then the viewport (0.75 pt per px, y flipped at 75 pt).
        Assert.Contains("/Matrix [30 0 0 -22.5 7.5 60]", bytes, StringComparison.Ordinal);
        Assert.Contains("/Pattern cs\n/P1 scn", Streams(bytes).Single(stream => stream.Contains("scn", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_RadialGradientInUserSpace_IsARadialShadingWithStitchedStops()
    {
        var bytes = Latin1(WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <radialGradient id="g" gradientUnits="userSpaceOnUse" cx="50" cy="50" r="40" fx="200" fy="50">
                <stop offset="10%" stop-color="white"/>
                <stop offset="50%" stop-color="yellow"/>
                <stop offset="50%" stop-color="orange"/>
                <stop offset="100%" stop-color="red" />
              </radialGradient>
              <circle cx="50" cy="50" r="40" fill="url(#g)" stroke="url(#g)"/>
            </svg>
            """), "image")));

        Assert.Contains("/ShadingType 3", bytes, StringComparison.Ordinal);
        // The focal point (outside the circle) is moved just inside it.
        Assert.Contains("/Coords [89.96 50 0 50 50 40]", bytes, StringComparison.Ordinal);
        Assert.Contains("/FunctionType 3", bytes, StringComparison.Ordinal);
        // Pieces: constant to 10%, white to yellow, the hard edge (the zero-width piece dropped), orange to red.
        Assert.Contains("/Bounds [0.1 0.5]", bytes, StringComparison.Ordinal);
        Assert.Contains("/Matrix [0.75 0 0 -0.75 0 75]", bytes, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_GradientHref_InheritsStopsAndAttributes()
    {
        var bytes = Latin1(WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="10" height="10">
              <linearGradient id="base" x2="0" y2="1"><stop stop-color="#000"/><stop offset="1" stop-color="#fff"/></linearGradient>
              <linearGradient id="g" xlink:href="#base" gradientTransform="rotate(45)"/>
              <rect width="10" height="10" fill="url(#g)"/>
            </svg>
            """), "image")));

        Assert.Contains("/Coords [0 0 0 1]", bytes, StringComparison.Ordinal);
        Assert.Contains("/C0 [0 0 0]/C1 [1 1 1]", bytes, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_GradientWithOneStopOrUniformOpacity_IsASolidOrAnAlpha()
    {
        var form = WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <linearGradient id="one"><stop stop-color="lime"/></linearGradient>
              <linearGradient id="half"><stop stop-color="red" stop-opacity="0.5"/><stop offset="1" stop-color="blue" stop-opacity="0.5"/></linearGradient>
              <rect width="10" height="10" fill="url(#one)"/>
              <rect width="10" height="10" fill="url(#half)"/>
            </svg>
            """), "image"));
        var bytes = Latin1(form);

        Assert.Contains("0 1 0 rg", Streams(form)[^1], StringComparison.Ordinal);
        Assert.Contains("/ca 0.5", bytes, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(bytes, "/PatternType 2"));
    }

    [Fact]
    public void Convert_MissingGradientWithFallback_UsesTheFallbackColour()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="10" height="10" fill="url(#nothing) #ff0000"/>
            </svg>
            """);

        Assert.Contains("1 0 0 rg", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_GradientSvg_RendersAsPdfA()
    {
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="50">
              <linearGradient id="g"><stop stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
              <rect width="100" height="50" fill="url(#g)" opacity="0.5" stroke="black"/>
            </svg>
            """;
        var bytes = Render(svg, conformance: PdfConformance.PdfA2B);

        Assert.Contains("/ShadingType 2", Latin1(bytes), StringComparison.Ordinal);
    }

    // --- Unsupported content fails validation ---

    [Theory]
    [InlineData("<text>Hi</text>", "convert the text to paths")]
    [InlineData("<style>rect{fill:red}</style>", "style sheet")]
    [InlineData("<image href=\"x.png\" width=\"1\" height=\"1\"/>", "raster images")]
    [InlineData("<svg width=\"1\" height=\"1\"/>", "nested <svg>")]
    [InlineData("<foreignObject/>", "<foreignObject> isn't supported")]
    [InlineData("<rect width=\"1\" height=\"1\" clip-path=\"url(#c)\"/>", "clipping")]
    [InlineData("<rect width=\"1\" height=\"1\" filter=\"url(#f)\"/>", "filters")]
    [InlineData("<rect width=\"1\" height=\"1\" mask=\"url(#m)\"/>", "masks")]
    [InlineData("<path d=\"M0 0L1 1\" marker-end=\"url(#m)\"/>", "markers")]
    [InlineData("<rect width=\"1\" height=\"1\" fill=\"url(#p)\"/><defs><pattern id=\"p\"/></defs>", "patterns aren't supported")]
    [InlineData("<rect width=\"1\" height=\"1\" fill=\"url(other.svg#g)\"/>", "refers outside this file")]
    [InlineData("<linearGradient id=\"g\" spreadMethod=\"repeat\"><stop/><stop offset=\"1\"/></linearGradient><rect width=\"1\" height=\"1\" fill=\"url(#g)\"/>", "spreadMethod")]
    [InlineData("<linearGradient id=\"g\"><stop/><stop offset=\"1\" stop-opacity=\"0\"/></linearGradient><rect width=\"1\" height=\"1\" fill=\"url(#g)\"/>", "different opacities")]
    [InlineData("<rect width=\"1\" height=\"1\" fill=\"wobbly\"/>", "fill=\"wobbly\"")]
    [InlineData("<path d=\"M0 0 L 1\"/>", "<path d=\"M0 0 L 1\">: a number is expected at the end")]
    [InlineData("<rect width=\"1em\" height=\"1\"/>", "em")]
    [InlineData("<rect width=\"1e999\" height=\"1\"/>", "width")]
    [InlineData("<use href=\"#nope\"/>", "#nope")]
    [InlineData("<use href=\"other.svg#logo\"/>", "only references to elements in the same SVG")]
    [InlineData("<rect width=\"1\" height=\"1\" transform-origin=\"center\"/>", "transform origin")]
    [InlineData("<g transform=\"scale(1e9)\"><rect width=\"1\" height=\"1\" transform=\"scale(1e9)\"/></g>", "out of range")]
    [InlineData("<path d=\"M1e 0\"/>", "<path d=")]
    [InlineData("<path d=\"M1e+ 0\"/>", "<path d=")]
    [InlineData("<path d=\"M. 0\"/>", "<path d=")]
    [InlineData("<path d=\"M- 0\"/>", "<path d=")]
    public void Read_UnsupportedContent_FailsNamingWhatAndWhere(string body, string expected)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ImageInfo.Read(Svg($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">\n{body}\n</svg>"), "blocks[0].imagePath 'logo.svg'"));

        Assert.StartsWith("blocks[0].imagePath 'logo.svg' is not a supported SVG image: ", exception.Message, StringComparison.Ordinal);
        Assert.True(exception.Message.Contains(expected, StringComparison.Ordinal), exception.Message);
        Assert.Contains("(line 2 of the SVG)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SingularTransform_SkipsTheElement()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill="red" transform="scale(0)"/>
              <rect width="5" height="5" fill="blue" transform="scale(1 0.0000001)"/>
              <linearGradient id="g" gradientTransform="scale(0)"><stop stop-color="lime"/><stop offset="1" stop-color="green"/></linearGradient>
              <rect width="5" height="5" fill="url(#g)"/>
            </svg>
            """);

        Assert.DoesNotContain("1 0 0 rg", content, StringComparison.Ordinal);
        Assert.DoesNotContain("0 0 1 rg", content, StringComparison.Ordinal);
        Assert.Contains("0 0.50196 0 rg", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ViewBoxOfAlmostNoWidth_FailsInsteadOfGivingAHugeImage()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ImageInfo.Read(Svg("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" viewBox=\"0 0 0.000001 1\"><rect width=\"1\" height=\"1\"/></svg>"), "image"));

        Assert.Contains("200 inches", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_NestedGroupsAndGradients_ReadBackWithoutResourceCycles()
    {
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="50">
              <radialGradient id="r"><stop stop-color="yellow"/><stop offset="1" stop-color="red"/></radialGradient>
              <g opacity="0.5">
                <rect width="100" height="50" fill="url(#r)" stroke="black" opacity="0.5"/>
                <g opacity="0.5" transform="rotate(30 50 25)"><circle cx="50" cy="25" r="20" fill="blue"/><circle cx="60" cy="25" r="20"/></g>
              </g>
            </svg>
            """;
        var bytes = Render(svg);

        using (var pdf = PdfDocument.Open(bytes))
        {
            var page = pdf.GetPage(1);
            Assert.Contains("Before", page.Text, StringComparison.Ordinal);
            Assert.Empty(page.GetImages());
        }

        // Three groups: the inner ones first, each listing only the groups before it; the image lists them all.
        var text = Latin1(bytes);
        Assert.Equal(3, Regex.Count(text, "/S /Transparency"));
        Assert.Matches(@"/XObject <</Fm1 \d+ 0 R/Fm2 \d+ 0 R/Fm3 \d+ 0 R>>", text);
        Assert.Matches(@"/XObject <</Fm1 \d+ 0 R/Fm2 \d+ 0 R>>>>/Group", text);
    }

    [Fact]
    public void Read_MetadataEditorDataAndUnusedDefinitions_AreIgnored()
    {
        var info = ImageInfo.Read(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="10" height="10">
              <title>Logo</title><desc>A logo</desc><metadata><x/></metadata>
              <inkscape:namedview pagecolor="#fff"/>
              <defs><filter id="unused"><feGaussianBlur stdDeviation="2"/></filter><clipPath id="c"><rect/></clipPath></defs>
              <rect width="10" height="10" inkscape:label="background" clip-path="none"/>
            </svg>
            """), "image");

        Assert.Equal(ImageFormat.Svg, info.Format);
    }

    [Fact]
    public void Validate_UnsupportedSvg_FailsNamingTheBlockAndTheSvgLine()
    {
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["logo.svg"] = Svg("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\">\n<text>Hi</text></svg>") });
        var template = DocumentTemplate.Parse(":::image path=\"logo.svg\" width=2\n:::\n", new TemplateOptions { Assets = assets });

        var result = template.Validate([new { }]);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Contains("<text>", error, StringComparison.Ordinal);
        Assert.Contains("line 2 of the SVG", error, StringComparison.Ordinal);
    }

    // --- Safe parsing ---

    [Fact]
    public void Read_BareDoctype_IsIgnored()
    {
        var info = ImageInfo.Read(Svg("""
            <?xml version="1.0" standalone="no"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="1" height="1"/></svg>
            """), "image");

        Assert.Equal(ImageFormat.Svg, info.Format);
    }

    [Theory]
    [InlineData("<!DOCTYPE svg [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><desc>&b;</desc></svg>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY ext SYSTEM \"file:///etc/passwd\">]>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><desc>&ext;</desc></svg>")]
    public void Read_EntityReferences_FailWithoutBeingExpandedOrFetched(string svg)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        Assert.Contains("not valid", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UseExpansion_IsCountedAgainstTheElementLimit()
    {
        // Ten levels of ten <use> each would instantiate 10^10 rectangles.
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><defs><rect id=\"l0\" width=\"1\" height=\"1\"/>");
        for (var level = 1; level <= 10; level++)
        {
            svg.Append($"<g id=\"l{level}\">");
            svg.Append(string.Concat(Enumerable.Repeat($"<use href=\"#l{level - 1}\"/>", 10)));
            svg.Append("</g>");
        }

        svg.Append("</defs><use href=\"#l10\"/></svg>");

        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg(svg.ToString()), "image"));

        Assert.Contains("more than 20000 elements", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UseCycle_Fails()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="1" height="1">
              <g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g>
            </svg>
            """), "image"));

        Assert.Contains("cycle", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_DeepNesting_Fails()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\">" + string.Concat(Enumerable.Repeat("<g>", 100)) + string.Concat(Enumerable.Repeat("</g>", 100)) + "</svg>";

        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        Assert.Contains("nested more than 64 deep", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_TooLarge_Fails()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><!--" + new string('x', SvgBudget.MaxBytes) + "--></svg>";

        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        Assert.Contains("at most 5000000 bytes", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NoSize_Fails()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(Svg("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"), "image"));

        Assert.Contains("needs a width and a height, or a viewBox", exception.Message, StringComparison.Ordinal);
    }

    // --- Data URIs ---

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Render_SvgDataUri_IsDrawn(bool base64)
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\"><rect width=\"20\" height=\"10\" fill=\"rgb(20%, 40%, 60%)\"/></svg>";
        var uri = base64
            ? "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))
            : "data:image/svg+xml," + Uri.EscapeDataString(svg);
        var template = DocumentTemplate.Parse(":::image path=\"{{ logo }}\" width=2\n:::\n");

        var bytes = template.Render(new { logo = uri });

        Assert.Contains("0.2 0.4 0.6 rg", string.Concat(Streams(bytes)), StringComparison.Ordinal);
    }

    // --- Parts ---

    [Theory]
    [InlineData("red", 255, 0, 0, 1)]
    [InlineData("#abc", 0xaa, 0xbb, 0xcc, 1)]
    [InlineData("#11223380", 0x11, 0x22, 0x33, 0x80 / 255d)]
    [InlineData("rgb(0 128 255 / 50%)", 0, 128, 255, 0.5)]
    [InlineData("rgba(100%, 0%, 0%, 0.25)", 255, 0, 0, 0.25)]
    [InlineData("hsl(120, 100%, 50%)", 0, 255, 0, 1)]
    [InlineData("RebeccaPurple", 0x66, 0x33, 0x99, 1)]
    [InlineData("transparent", 0, 0, 0, 0)]
    public void Color_Parse_SupportsTheCssForms(string text, int r, int g, int b, double alpha)
    {
        var color = SvgColor.Parse(text, "fill", 1);

        Assert.Equal((r, g, b), (color.R, color.G, color.B));
        Assert.Equal(alpha, color.Alpha, 3);
    }

    [Fact]
    public void Transforms_Parse_ComposesLeftToRight()
    {
        var matrix = SvgTransforms.Parse("translate(10, 20) rotate(90) scale(2)", 1);

        var (x, y) = matrix.Apply(1, 0);

        Assert.Equal(10, x, 9);
        Assert.Equal(22, y, 9);
    }

    [Fact]
    public void Path_Arc_EndsAtItsEndPointWithQuarterCurves()
    {
        var path = SvgPath.Parse("M0 0 A10 10 0 1 1 0 20", 1, new SvgBudget());

        var curves = path.Segments.Where(segment => segment.Kind == SvgSegmentKind.CubicTo).ToList();
        Assert.Equal(2, curves.Count);
        Assert.Equal(0, curves[^1].X, 9);
        Assert.Equal(20, curves[^1].Y, 9);
    }

    [Fact]
    public void Path_Bounds_IncludeCurveExtrema()
    {
        var bounds = SvgPath.Ellipse(50, 50, 10, 5).Bounds() ?? throw new InvalidOperationException("no bounds");

        Assert.Equal(40, bounds.X, 3);
        Assert.Equal(45, bounds.Y, 3);
        Assert.Equal(20, bounds.Width, 3);
        Assert.Equal(10, bounds.Height, 3);
    }

    // --- Helpers ---

    private static byte[] Svg(string text) => Encoding.UTF8.GetBytes(text);

    private static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private static byte[] Render(string svg, double? width = 4, bool extraBlock = false, PdfConformance? conformance = null)
    {
        var size = width is { } w ? FormattableString.Invariant($" width={w}") : string.Empty;
        var image = $":::image path=\"logo.svg\"{size}\n:::\n";
        var markdown = "---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n---\n\nBefore\n\n" + image + (extraBlock ? "\n" + image : string.Empty);
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["logo.svg"] = Svg(svg),
            ["Lato-Regular.ttf"] = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")),
        });

        return DocumentTemplate.Parse(markdown, new TemplateOptions { Assets = assets })
            .Render(new { }, conformance is { } level ? new RenderSettings { Conformance = level } : null);
    }

    // The inflated content of every Flate stream.
    private static List<string> Streams(byte[] bytes) => Streams(Latin1(bytes));

    private static List<string> Streams(string pdf)
    {
        var bytes = Encoding.Latin1.GetBytes(pdf);
        var streams = new List<string>();
        foreach (Match match in StreamPattern().Matches(pdf))
        {
            if (!match.Groups["dict"].Value.Contains("/FlateDecode", StringComparison.Ordinal))
            {
                continue;
            }

            var start = match.Index + match.Length;
            var end = pdf.IndexOf("endstream", start, StringComparison.Ordinal);
            using var zlib = new ZLibStream(new MemoryStream(bytes, start, end - start), CompressionMode.Decompress);
            using var output = new MemoryStream();
            try
            {
                zlib.CopyTo(output);
                streams.Add(Encoding.Latin1.GetString(output.ToArray()));
            }
            catch (InvalidDataException)
            {
                // Font programs and other binary streams aren't content.
            }
        }

        return streams;
    }

    private static List<string> FormXObjects(byte[] bytes) =>
        [.. Regex.Matches(Latin1(bytes), @"/Subtype /Form/BBox").Select(match => match.Value)];

    private static string PageContent(byte[] bytes) =>
        Streams(bytes).Single(stream => stream.Contains("/Im1 Do", StringComparison.Ordinal) && stream.Contains("BT", StringComparison.Ordinal));

    // The form's own content stream: the last object written.
    private static string FormContent(string svg) => Streams(WriteForm(SvgImage.Create(Svg(svg), "image")))[^1];

    // Writes the form XObject alone into a PDF writer, for its objects.
    private static byte[] WriteForm(SvgImage svg)
    {
        using var output = new MemoryStream();
        var writer = new Net.Code.Pdf.Templating.Rendering.Pdf.PdfWriter(output);
        var form = svg.Write(writer);
        writer.Finish(form);
        return output.ToArray();
    }

    [GeneratedRegex(@"<<(?<dict>(?:(?!stream).)*?)>>\s*stream\r?\n", RegexOptions.Singleline)]
    private static partial Regex StreamPattern();
}
