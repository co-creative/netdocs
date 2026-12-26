using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;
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

    [Test]
    public async Task Render_SvgLogo_IsAFormXObjectWithPathsAndNoRasterImage()
    {
        var bytes = Render(Logo);

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).GetImages()).IsEmpty();
        await Assert.That(pdf.GetPage(1).Text).Contains("Before", StringComparison.Ordinal);
        var content = Streams(bytes);
        await Assert.That(content).Contains(stream => stream.Contains(" re", StringComparison.Ordinal) || stream.Contains(" c\n", StringComparison.Ordinal));
        await Assert.That(Latin1(bytes)).Contains("/Subtype /Form", StringComparison.Ordinal);
        await Assert.That(Latin1(bytes)).Contains("/BBox [0 0 150 75]", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_SvgWithoutDeclaredSize_UsesItsNaturalSizeInPoints()
    {
        var page = PageContent(Render(Logo, width: null));

        // 200 x 100 CSS pixels are 150 x 75 points: the form's own box, drawn at scale 1.
        await Assert.That(page).Matches(@"1 0 0 1 [\d.]+ [\d.]+ cm\n/Im1 Do");
    }

    [Test]
    public async Task Render_SvgWithAWidth_ScalesTheFormToIt()
    {
        var page = PageContent(Render(Logo, width: 6));

        // 6 cm is 170.07874 pt; the box is 150 pt wide, so the scale is 1.13386 (and the aspect ratio is kept).
        await Assert.That(page).Matches(@"1\.13386 0 0 1\.13386 [\d.]+ [\d.]+ cm\n/Im1 Do");
    }

    [Test]
    public async Task Render_SameSvgTwice_IsEmbeddedOnce()
    {
        var bytes = Render(Logo, extraBlock: true);

        await Assert.That(FormXObjects(bytes)).HasSingleItem();
    }

    [Test]
    public async Task Render_Svg_IsByteDeterministic()
    {
        await Assert.That(Render(Logo)).IsEquivalentTo(Render(Logo), CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("width=\"2in\" height=\"1in\"", 144, 72)]
    [Arguments("width=\"50mm\" height=\"25mm\"", 141.73228, 70.86614)]
    [Arguments("width=\"72pt\" height=\"36pt\"", 72, 36)]
    [Arguments("viewBox=\"0 0 400 300\"", 300, 225)]
    [Arguments("width=\"100%\" viewBox=\"0 0 40 30\"", 30, 22.5)]
    [Arguments("width=\"80\" viewBox=\"0 0 40 30\"", 60, 45)]
    public async Task NaturalSize_FollowsWidthHeightAndViewBox(string attributes, double width, double height)
    {
        var info = ImageInfo.Read(Svg($"<svg xmlns=\"http://www.w3.org/2000/svg\" {attributes}><rect width=\"1\" height=\"1\"/></svg>"), "image");

        await Assert.That(info.Format).IsEqualTo(ImageFormat.Svg);
        await Assert.That(Math.Round(info.NaturalWidth, 4)).IsEqualTo(Math.Round(width, 4));
        await Assert.That(Math.Round(info.NaturalHeight, 4)).IsEqualTo(Math.Round(height, 4));
    }

    [Test]
    public async Task Convert_ViewBoxAndTransforms_MapUserUnitsToFormSpace()
    {
        // viewBox 0 0 100 50 in 200 x 100 px: 2 px per unit, 1.5 pt per unit, y flipped at 75 pt.
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 100 50">
              <g transform="translate(10 5)"><rect transform="scale(2)" width="10" height="10"/></g>
            </svg>
            """);

        await Assert.That(content).Contains("3 0 0 -3 15 67.5 cm", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_PathCommands_AreAllDrawn()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <path d="M10-20l5.5.5H30V40h-5v5C1 2 3 4 5 6s1 1 2 2Q5 5 6 6t1 1A5 5 0 0 1 20 20a5 5 0 1 0 5 5zm1 1z" stroke="red"/>
            </svg>
            """);

        await Assert.That(content).Contains("10 -20 m", StringComparison.Ordinal);
        await Assert.That(content).Contains("15.5 -19.5 l", StringComparison.Ordinal);
        await Assert.That(content).Contains("30 -19.5 l", StringComparison.Ordinal);
        await Assert.That(content).Contains("30 40 l", StringComparison.Ordinal);
        await Assert.That(content).Contains("1 2 3 4 5 6 c", StringComparison.Ordinal);
        await Assert.That(content).EndsWith("\nB\nQ\n", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_Styles_InheritFromGroupsAndStyleAttributeWins()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <g fill="red" stroke="blue" stroke-width="3" stroke-dasharray="2" stroke-linecap="round" stroke-linejoin="bevel">
                <rect width="5" height="5" style="fill: #00ff00; stroke-width: 4" fill="red"/>
              </g>
            </svg>
            """);

        await Assert.That(content).Contains("0 1 0 rg", StringComparison.Ordinal);
        await Assert.That(content).Contains("0 0 1 RG", StringComparison.Ordinal);
        await Assert.That(content).Contains("4 w", StringComparison.Ordinal);
        await Assert.That(content).Contains("1 J", StringComparison.Ordinal);
        await Assert.That(content).Contains("2 j", StringComparison.Ordinal);
        await Assert.That(content).Contains("[2 2 ] 0 d", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_FillRuleAndNone_ChooseThePaintOperator()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill-rule="evenodd"/>
              <rect width="5" height="5" fill="none" stroke="black"/>
              <rect width="5" height="5" fill="none"/>
              <rect width="5" height="5" display="none" fill="red"/>
            </svg>
            """);

        await Assert.That(content).Contains("f*", StringComparison.Ordinal);
        await Assert.That(content).Contains("\nS\n", StringComparison.Ordinal);
        await Assert.That(content).DoesNotContain("1 0 0 rg", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_Use_DrawsTheReferencedElementAtItsPosition()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">
              <defs><rect id="box" width="10" height="10" fill="red"/></defs>
              <use href="#box" x="20" y="0"/>
              <use xlink:href="#box" x="40" y="0" fill="blue"/>
            </svg>
            """);

        await Assert.That(Regex.Count(content, "1 0 0 rg")).IsEqualTo(2);
        await Assert.That(content).Contains("0.75 0 0 -0.75 15 75 cm", StringComparison.Ordinal);
        await Assert.That(content).Contains("0.75 0 0 -0.75 30 75 cm", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_Opacity_UsesAlphaOnOnePaintAndAGroupOnSeveral()
    {
        var svg = SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill="red" opacity="0.5"/>
              <rect width="5" height="5" fill="red" stroke="blue" opacity="0.25"/>
              <g opacity="0.75"><rect width="5" height="5"/><rect width="5" height="5"/></g>
            </svg>
            """), "image");
        var bytes = Latin1(WriteForm(svg));

        await Assert.That(bytes).Contains("/ca 0.5/CA 1", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/ca 0.25/CA 0.25", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/ca 0.75/CA 0.75", StringComparison.Ordinal);
        await Assert.That(Regex.Count(bytes, "/S /Transparency")).IsEqualTo(2);
    }

    // --- Gradients ---

    [Test]
    public async Task Convert_LinearGradient_IsAnAxialShadingPatternOverTheBoundingBox()
    {
        var bytes = Latin1(WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <defs>
                <linearGradient id="g"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
              </defs>
              <rect x="10" y="20" width="40" height="30" fill="url(#g)"/>
            </svg>
            """), "image")));

        await Assert.That(bytes).Contains("/PatternType 2", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/ShadingType 2", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/Coords [0 0 1 0]", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/C0 [1 0 0]/C1 [0 0 1]", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/Extend [true true]", StringComparison.Ordinal);
        // The box (40 x 30 at 10,20) in user units, then the viewport (0.75 pt per px, y flipped at 75 pt).
        await Assert.That(bytes).Contains("/Matrix [30 0 0 -22.5 7.5 60]", StringComparison.Ordinal);
        await Assert.That(Streams(bytes).Single(stream => stream.Contains("scn", StringComparison.Ordinal))).Contains("/Pattern cs\n/P1 scn", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_RadialGradientInUserSpace_IsARadialShadingWithStitchedStops()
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

        await Assert.That(bytes).Contains("/ShadingType 3", StringComparison.Ordinal);
        // The focal point (outside the circle) is moved just inside it.
        await Assert.That(bytes).Contains("/Coords [89.96 50 0 50 50 40]", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/FunctionType 3", StringComparison.Ordinal);
        // Pieces: constant to 10%, white to yellow, the hard edge (the zero-width piece dropped), orange to red.
        await Assert.That(bytes).Contains("/Bounds [0.1 0.5]", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/Matrix [0.75 0 0 -0.75 0 75]", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_GradientHref_InheritsStopsAndAttributes()
    {
        var bytes = Latin1(WriteForm(SvgImage.Create(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="10" height="10">
              <linearGradient id="base" x2="0" y2="1"><stop stop-color="#000"/><stop offset="1" stop-color="#fff"/></linearGradient>
              <linearGradient id="g" xlink:href="#base" gradientTransform="rotate(45)"/>
              <rect width="10" height="10" fill="url(#g)"/>
            </svg>
            """), "image")));

        await Assert.That(bytes).Contains("/Coords [0 0 0 1]", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/C0 [0 0 0]/C1 [1 1 1]", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_GradientWithOneStopOrUniformOpacity_IsASolidOrAnAlpha()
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

        await Assert.That(Streams(form)[^1]).Contains("0 1 0 rg", StringComparison.Ordinal);
        await Assert.That(bytes).Contains("/ca 0.5", StringComparison.Ordinal);
        await Assert.That(Regex.Matches(bytes, "/PatternType 2")).HasSingleItem();
    }

    [Test]
    public async Task Convert_MissingGradientWithFallback_UsesTheFallbackColour()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="10" height="10" fill="url(#nothing) #ff0000"/>
            </svg>
            """);

        await Assert.That(content).Contains("1 0 0 rg", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_GradientSvg_RendersAsPdfA()
    {
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="50">
              <linearGradient id="g"><stop stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
              <rect width="100" height="50" fill="url(#g)" opacity="0.5" stroke="black"/>
            </svg>
            """;
        var bytes = Render(svg, conformance: PdfConformance.PdfA2B);

        await Assert.That(Latin1(bytes)).Contains("/ShadingType 2", StringComparison.Ordinal);
    }

    // --- Unsupported content fails validation ---

    [Test]
    [Arguments("<text>Hi <textPath href=\"#p\">there</textPath></text>", "text along a path")]
    [Arguments("<text>Hi <tspan x=\"1 2\">there</tspan></text>", "several values")]
    [Arguments("<g><tspan>there</tspan></g>", "inside a <text>")]
    [Arguments("<text>H<tspan baseline-shift=\"sub\">2</tspan>O</text>", "baseline-shift")]
    [Arguments("<text letter-spacing=\"2\">Hi</text>", "letter-spacing")]
    [Arguments("<text x=\"1 2 3\">Hi</text>", "several values")]
    [Arguments("<style>rect{fill:red}</style>", "style sheet")]
    [Arguments("<image href=\"x.png\" width=\"1\" height=\"1\"/>", "raster images")]
    [Arguments("<svg width=\"1\" height=\"1\"/>", "nested <svg>")]
    [Arguments("<foreignObject/>", "<foreignObject> isn't supported")]
    [Arguments("<rect width=\"1\" height=\"1\" clip-path=\"url(#c)\"/>", "clipping")]
    [Arguments("<rect width=\"1\" height=\"1\" filter=\"url(#f)\"/>", "filters")]
    [Arguments("<rect width=\"1\" height=\"1\" mask=\"url(#m)\"/>", "masks")]
    [Arguments("<path d=\"M0 0L1 1\" marker-end=\"url(#m)\"/>", "markers")]
    [Arguments("<rect width=\"1\" height=\"1\" fill=\"url(#p)\"/><defs><pattern id=\"p\"/></defs>", "patterns aren't supported")]
    [Arguments("<rect width=\"1\" height=\"1\" fill=\"url(other.svg#g)\"/>", "refers outside this file")]
    [Arguments("<linearGradient id=\"g\" spreadMethod=\"repeat\"><stop/><stop offset=\"1\"/></linearGradient><rect width=\"1\" height=\"1\" fill=\"url(#g)\"/>", "spreadMethod")]
    [Arguments("<linearGradient id=\"g\"><stop/><stop offset=\"1\" stop-opacity=\"0\"/></linearGradient><rect width=\"1\" height=\"1\" fill=\"url(#g)\"/>", "different opacities")]
    [Arguments("<rect width=\"1\" height=\"1\" fill=\"wobbly\"/>", "fill=\"wobbly\"")]
    [Arguments("<path d=\"M0 0 L 1\"/>", "<path d=\"M0 0 L 1\">: a number is expected at the end")]
    [Arguments("<rect width=\"1em\" height=\"1\"/>", "em")]
    [Arguments("<rect width=\"1e999\" height=\"1\"/>", "width")]
    [Arguments("<use href=\"#nope\"/>", "#nope")]
    [Arguments("<use href=\"other.svg#logo\"/>", "only references to elements in the same SVG")]
    [Arguments("<rect width=\"1\" height=\"1\" transform-origin=\"center\"/>", "transform origin")]
    [Arguments("<g transform=\"scale(1e9)\"><rect width=\"1\" height=\"1\" transform=\"scale(1e9)\"/></g>", "out of range")]
    [Arguments("<path d=\"M1e 0\"/>", "<path d=")]
    [Arguments("<path d=\"M1e+ 0\"/>", "<path d=")]
    [Arguments("<path d=\"M. 0\"/>", "<path d=")]
    [Arguments("<path d=\"M- 0\"/>", "<path d=")]
    public async Task Read_UnsupportedContent_FailsNamingWhatAndWhere(string body, string expected)
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            ImageInfo.Read(Svg($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">\n{body}\n</svg>"), "blocks[0].imagePath 'logo.svg'"));

        await Assert.That(exception.Message).StartsWith("blocks[0].imagePath 'logo.svg' is not a supported SVG image: ", StringComparison.Ordinal);
        await Assert.That(exception.Message.Contains(expected, StringComparison.Ordinal)).IsTrue().Because(exception.Message);
        await Assert.That(exception.Message).Contains("(line 2 of the SVG)", StringComparison.Ordinal);
    }

    [Test]
    public async Task Convert_SingularTransform_SkipsTheElement()
    {
        var content = FormContent("""
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10">
              <rect width="5" height="5" fill="red" transform="scale(0)"/>
              <rect width="5" height="5" fill="blue" transform="scale(1 0.0000001)"/>
              <linearGradient id="g" gradientTransform="scale(0)"><stop stop-color="lime"/><stop offset="1" stop-color="green"/></linearGradient>
              <rect width="5" height="5" fill="url(#g)"/>
            </svg>
            """);

        await Assert.That(content).DoesNotContain("1 0 0 rg", StringComparison.Ordinal);
        await Assert.That(content).DoesNotContain("0 0 1 rg", StringComparison.Ordinal);
        await Assert.That(content).Contains("0 0.50196 0 rg", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_ViewBoxOfAlmostNoWidth_FailsInsteadOfGivingAHugeImage()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            ImageInfo.Read(Svg("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" viewBox=\"0 0 0.000001 1\"><rect width=\"1\" height=\"1\"/></svg>"), "image"));

        await Assert.That(exception.Message).Contains("200 inches", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_NestedGroupsAndGradients_ReadBackWithoutResourceCycles()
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
            await Assert.That(page.Text).Contains("Before", StringComparison.Ordinal);
            await Assert.That(page.GetImages()).IsEmpty();
        }

        // Three groups: the inner ones first, each listing only the groups before it; the image lists them all.
        var text = Latin1(bytes);
        await Assert.That(Regex.Count(text, "/S /Transparency")).IsEqualTo(3);
        await Assert.That(text).Matches(@"/XObject <</Fm1 \d+ 0 R/Fm2 \d+ 0 R/Fm3 \d+ 0 R>>");
        await Assert.That(text).Matches(@"/XObject <</Fm1 \d+ 0 R/Fm2 \d+ 0 R>>>>/Group");
    }

    [Test]
    public async Task Read_MetadataEditorDataAndUnusedDefinitions_AreIgnored()
    {
        var info = ImageInfo.Read(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="10" height="10">
              <title>Logo</title><desc>A logo</desc><metadata><x/></metadata>
              <inkscape:namedview pagecolor="#fff"/>
              <defs><filter id="unused"><feGaussianBlur stdDeviation="2"/></filter><clipPath id="c"><rect/></clipPath></defs>
              <rect width="10" height="10" inkscape:label="background" clip-path="none"/>
            </svg>
            """), "image");

        await Assert.That(info.Format).IsEqualTo(ImageFormat.Svg);
    }

    [Test]
    public async Task Validate_UnsupportedSvg_FailsNamingTheBlockAndTheSvgLine()
    {
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["logo.svg"] = Svg("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\">\n<text>Hi<textPath>!</textPath></text></svg>") });
        var template = DocumentTemplate.Parse(":::image path=\"logo.svg\" width=2\n:::\n", new TemplateOptions { Assets = assets });

        var result = template.Validate([new { }]);

        await Assert.That(result.IsValid).IsFalse();
        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("<textPath>", StringComparison.Ordinal);
        await Assert.That(error).Contains("line 2 of the SVG", StringComparison.Ordinal);
    }

    // --- Safe parsing ---

    [Test]
    public async Task Read_BareDoctype_IsIgnored()
    {
        var info = ImageInfo.Read(Svg("""
            <?xml version="1.0" standalone="no"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="1" height="1"/></svg>
            """), "image");

        await Assert.That(info.Format).IsEqualTo(ImageFormat.Svg);
    }

    [Test]
    [Arguments("<!DOCTYPE svg [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><desc>&b;</desc></svg>")]
    [Arguments("<!DOCTYPE svg [<!ENTITY ext SYSTEM \"file:///etc/passwd\">]>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><desc>&ext;</desc></svg>")]
    public async Task Read_EntityReferences_FailWithoutBeingExpandedOrFetched(string svg)
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        await Assert.That(exception.Message).Contains("not valid", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_UseExpansion_IsCountedAgainstTheElementLimit()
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

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg(svg.ToString()), "image"));

        await Assert.That(exception.Message).Contains("more than 20000 elements", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_UseCycle_Fails()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg("""
            <svg xmlns="http://www.w3.org/2000/svg" width="1" height="1">
              <g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g>
            </svg>
            """), "image"));

        await Assert.That(exception.Message).Contains("cycle", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_DeepNesting_Fails()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\">" + string.Concat(Enumerable.Repeat("<g>", 100)) + string.Concat(Enumerable.Repeat("</g>", 100)) + "</svg>";

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        await Assert.That(exception.Message).Contains("nested more than 64 deep", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_TooLarge_Fails()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><!--" + new string('x', SvgBudget.MaxBytes) + "--></svg>";

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg(svg), "image"));

        await Assert.That(exception.Message).Contains("at most 5000000 bytes", StringComparison.Ordinal);
    }

    [Test]
    public async Task Read_NoSize_Fails()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(Svg("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"), "image"));

        await Assert.That(exception.Message).Contains("needs a width and a height, or a viewBox", StringComparison.Ordinal);
    }

    // --- Data URIs ---

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_SvgDataUri_IsDrawn(bool base64)
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\"><rect width=\"20\" height=\"10\" fill=\"rgb(20%, 40%, 60%)\"/></svg>";
        var uri = base64
            ? "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))
            : "data:image/svg+xml," + Uri.EscapeDataString(svg);
        var template = DocumentTemplate.Parse(":::image path=\"{{ logo }}\" width=2\n:::\n");

        var bytes = template.Render(new { logo = uri });

        await Assert.That(string.Concat(Streams(bytes))).Contains("0.2 0.4 0.6 rg", StringComparison.Ordinal);
    }

    // --- Parts ---

    [Test]
    [Arguments("red", 255, 0, 0, 1)]
    [Arguments("#abc", 0xaa, 0xbb, 0xcc, 1)]
    [Arguments("#11223380", 0x11, 0x22, 0x33, 0x80 / 255d)]
    [Arguments("rgb(0 128 255 / 50%)", 0, 128, 255, 0.5)]
    [Arguments("rgba(100%, 0%, 0%, 0.25)", 255, 0, 0, 0.25)]
    [Arguments("hsl(120, 100%, 50%)", 0, 255, 0, 1)]
    [Arguments("RebeccaPurple", 0x66, 0x33, 0x99, 1)]
    [Arguments("transparent", 0, 0, 0, 0)]
    public async Task Color_Parse_SupportsTheCssForms(string text, int r, int g, int b, double alpha)
    {
        var color = SvgColor.Parse(text, "fill", 1);

        await Assert.That<(int, int, int)>((color.R, color.G, color.B)).IsEqualTo((r, g, b));
        await Assert.That(Math.Round(color.Alpha, 3)).IsEqualTo(Math.Round(alpha, 3));
    }

    [Test]
    public async Task Transforms_Parse_ComposesLeftToRight()
    {
        var matrix = SvgTransforms.Parse("translate(10, 20) rotate(90) scale(2)", 1);

        var (x, y) = matrix.Apply(1, 0);

        await Assert.That(Math.Round(x, 9)).IsEqualTo(Math.Round((double)(10), 9));
        await Assert.That(Math.Round(y, 9)).IsEqualTo(Math.Round((double)(22), 9));
    }

    [Test]
    public async Task Path_Arc_EndsAtItsEndPointWithQuarterCurves()
    {
        var path = SvgPath.Parse("M0 0 A10 10 0 1 1 0 20", 1, new SvgBudget());

        var curves = path.Segments.Where(segment => segment.Kind == SvgSegmentKind.CubicTo).ToList();
        await Assert.That(curves.Count).IsEqualTo(2);
        await Assert.That(Math.Round(curves[^1].X, 9)).IsEqualTo(Math.Round((double)(0), 9));
        await Assert.That(Math.Round(curves[^1].Y, 9)).IsEqualTo(Math.Round((double)(20), 9));
    }

    [Test]
    public async Task Path_Bounds_IncludeCurveExtrema()
    {
        var bounds = SvgPath.Ellipse(50, 50, 10, 5).Bounds() ?? throw new InvalidOperationException("no bounds");

        await Assert.That(Math.Round(bounds.X, 3)).IsEqualTo(Math.Round((double)(40), 3));
        await Assert.That(Math.Round(bounds.Y, 3)).IsEqualTo(Math.Round((double)(45), 3));
        await Assert.That(Math.Round(bounds.Width, 3)).IsEqualTo(Math.Round((double)(20), 3));
        await Assert.That(Math.Round(bounds.Height, 3)).IsEqualTo(Math.Round((double)(10), 3));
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
