using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using UglyToad.PdfPig.Tokens;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Scenarios of specs/tagged-pdf/spec.md: the structure tree from the template, page furniture as artifacts, PDF/UA-1
/// rules and identification. veraPDF validates the PDF/UA sample in CI (the conformance job); these tests read the
/// structure back with PdfPig's object model.
/// </summary>
public sealed class TaggedPdfTests
{
    private const string Lato = """
        fonts:
          Lato:
            regular: fonts/Lato-Regular.ttf
            bold: fonts/Lato-Bold.ttf
        theme:
          fontName: Lato
        """;

    private static readonly XNamespace PdfUAId = "http://www.aiim.org/pdfua/ns/id/";

    private static DocumentTemplate Template(string frontMatter, string body) =>
        DocumentTemplate.Parse($"---\n{frontMatter}\n---\n{body}", Options());

    private static TemplateOptions Options() => new()
    {
        Name = "t.md",
        Assets = new DirectoryAssetProvider(TemplateRenderingIntegrationTests.ExamplePath(), TemplateRenderingIntegrationTests.ExamplePath()),
    };

    private static byte[] Render(string frontMatter, string body, RenderSettings? settings = null, object? record = null) =>
        Template(frontMatter, body).Render(record ?? new { }, settings);

    // ---- Requirement: Structure tree from the template ----

    [Fact]
    public void HeadingAndTable_GiveH2AndTableWithHeadOfTwoHeaderCellsAndBodyOfThreeRows()
    {
        var bytes = Render("documentTitle: T\ntagged: true", "## Lines\n\n| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |");

        using var pdf = new PdfArchiveReader(bytes);
        var document = StructureTree(pdf);
        Assert.Equal("Document(H2,Table(THead(TR(TH,TH)),TBody(TR(TD,TD),TR(TD,TD),TR(TD,TD))))", document.ToString());
        var header = document.Find("TH").First();
        var attributes = (DictionaryToken)pdf.Resolve(header.Dictionary.Data["A"]);
        Assert.Equal("Table", ((NameToken)attributes.Data["O"]).Data);
        Assert.Equal("Column", ((NameToken)attributes.Data["Scope"]).Data);

        // Each element's content is marked content with its MCID on the page; the text reads back from it.
        var page = pdf.Document.GetPage(1);
        var marked = page.GetMarkedContents();
        var heading = Assert.Single(marked, content => content.Tag == "H2");
        Assert.Equal("Lines", string.Concat(heading.Letters.Select(letter => letter.Value)));
        Assert.Equal(heading.MarkedContentIdentifier, Assert.Single(document.Find("H2").Single().References).Mcid);
    }

    [Fact]
    public void Lists_QuotesCodeAndFigures_GiveTheirElements()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            "- one\n- two\n\n> quoted\n\n```\ncode\n```\n\n![The logo](invoices/assets/logo.png)\n\n![](invoices/assets/logo.png)");

        using var pdf = new PdfArchiveReader(bytes);
        var document = StructureTree(pdf);
        Assert.Equal("Document(L(LI(Lbl,LBody(P)),LI(Lbl,LBody(P))),BlockQuote(P),Code,Figure)", document.ToString());
        Assert.Equal("The logo", ((StringToken)document.Find("Figure").Single().Dictionary.Data["Alt"]).Data);

        // The decorative image is an artifact; the figure's image is in its marked content.
        var marked = pdf.Document.GetPage(1).GetMarkedContents();
        Assert.Single(marked.Where(content => content.Tag == "Figure").SelectMany(content => content.Images));
        Assert.Single(marked.Where(content => content.IsArtifact).SelectMany(content => content.Images));
    }

    [Fact]
    public void Link_IsALinkElementWithItsTextAndAnnotation()
    {
        var bytes = Render("documentTitle: T\ntagged: true", "Pay at [the shop](https://shop.example) today.");

        using var pdf = new PdfArchiveReader(bytes);
        var document = StructureTree(pdf);
        Assert.Equal("Document(P(Link))", document.ToString());
        var link = document.Find("Link").Single();
        var objectReference = Assert.Single(link.ObjectReferences);
        var annotation = (DictionaryToken)pdf.Resolve(objectReference.Data["Obj"]);
        Assert.Equal("the shop", ((StringToken)annotation.Data["Contents"]).Data);

        // The annotation's StructParent leads back to the Link element through the parent tree.
        var key = ((NumericToken)annotation.Data["StructParent"]).Int;
        Assert.Same(link.Dictionary, ParentTreeEntry(pdf, key));
        var page = pdf.Document.GetPage(1);
        Assert.Equal("S", ((NameToken)page.Dictionary.Data["Tabs"]).Data);
    }

    [Fact]
    public void Catalog_HasMarkInfoLanguageAndDisplayDocTitle_PagesTheirParentTreeKeys()
    {
        var english = Render("documentTitle: T\ntagged: true", "# Title");
        var belgian = Render("documentTitle: T\ntagged: true\nculture: nl-BE", "# Title");
        var setting = Render("documentTitle: T\ntagged: true", "# Title", new RenderSettings { Culture = CultureInfo.GetCultureInfo("fr-BE") });

        using var pdf = new PdfArchiveReader(english);
        var markInfo = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["MarkInfo"]);
        Assert.True(((BooleanToken)markInfo.Data["Marked"]).Data);
        Assert.Equal("en", ((StringToken)pdf.Catalog.Data["Lang"]).Data);
        var preferences = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["ViewerPreferences"]);
        Assert.True(((BooleanToken)preferences.Data["DisplayDocTitle"]).Data);
        Assert.Equal(0, ((NumericToken)pdf.Document.GetPage(1).Dictionary.Data["StructParents"]).Int);

        using var nl = new PdfArchiveReader(belgian);
        Assert.Equal("nl-BE", ((StringToken)nl.Catalog.Data["Lang"]).Data);
        using var fr = new PdfArchiveReader(setting);
        Assert.Equal("fr-BE", ((StringToken)fr.Catalog.Data["Lang"]).Data);
    }

    [Fact]
    public void Untagged_IsUnchanged_TaggedFalseGivesTheSameBytes()
    {
        const string body = "# Title\n\n- item\n\n[link](https://example.com)";
        var plain = Render("documentTitle: T", body);
        var tagFalse = Render("documentTitle: T\ntagged: false", body);
        var settingFalse = Render("documentTitle: T", body, new RenderSettings { Tagged = false });

        Assert.Equal(plain, tagFalse);
        Assert.Equal(plain, settingFalse);
        using var pdf = new PdfArchiveReader(plain);
        Assert.False(pdf.Catalog.Data.ContainsKey("StructTreeRoot"));
        Assert.False(pdf.Catalog.Data.ContainsKey("MarkInfo"));
        Assert.False(pdf.Catalog.Data.ContainsKey("Lang"));
        Assert.False(pdf.Document.GetPage(1).Dictionary.Data.ContainsKey("StructParents"));
        Assert.Empty(pdf.Document.GetPage(1).GetMarkedContents());
    }

    [Fact]
    public void Tagged_IsByteDeterministic_AndTheSettingTagsAnUntaggedTemplate()
    {
        const string body = "# Title\n\ntext";
        var first = Render("documentTitle: T\ntagged: true", body);
        var second = Render("documentTitle: T\ntagged: true", body);
        var bySetting = Render("documentTitle: T", body, new RenderSettings { Tagged = true });

        Assert.Equal(first, second);
        Assert.Equal(first, bySetting);
    }

    // ---- Requirement: Page furniture as artifacts ----

    [Fact]
    public void Footer_IsAnArtifactOnEveryPage_AndInNoElement()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true\ntheme:\n  footerText: Footer line",
            "# One\n\n:::pageBreak\n:::\n\n# Two\n\n:::pageBreak\n:::\n\n# Three");

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal(3, pdf.Document.NumberOfPages);
        for (var number = 1; number <= 3; number++)
        {
            var marked = pdf.Document.GetPage(number).GetMarkedContents();
            var artifacts = string.Concat(marked.Where(content => content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
            var tagged = string.Concat(marked.Where(content => !content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
            Assert.Contains("Footerline", artifacts.Replace(" ", string.Empty, StringComparison.Ordinal));
            Assert.Contains($"{number}/3", artifacts.Replace(" ", string.Empty, StringComparison.Ordinal));
            Assert.DoesNotContain("Footer", tagged, StringComparison.Ordinal);
        }

        Assert.Equal("Document(H1,H1,H1)", StructureTree(pdf).ToString());
    }

    [Fact]
    public void TableSplitOverPages_IsOneTable_RepeatedHeaderIsAnArtifact()
    {
        var rows = new StringBuilder("| Item | Price |\n|---|---|\n");
        for (var i = 0; i < 90; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"| item {i} | {i} |\n");
        }

        var bytes = Render("documentTitle: T\ntagged: true", rows.ToString());

        using var pdf = new PdfArchiveReader(bytes);
        Assert.True(pdf.Document.NumberOfPages > 1);
        var table = Assert.Single(StructureTree(pdf).Find("Table"));
        Assert.Single(table.Find("THead").Single().Find("TR"));
        Assert.Equal(90, table.Find("TBody").Single().Find("TR").Count());

        var page2 = pdf.Document.GetPage(2).GetMarkedContents();
        var artifacts = string.Concat(page2.Where(content => content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
        Assert.Contains("Item", artifacts, StringComparison.Ordinal);
        Assert.DoesNotContain(page2, content => content.Tag == "TH");
    }

    // ---- Requirement: PDF/UA-1 ----

    [Fact]
    public void PdfUA_Tags_AndIdentifiesItselfInXmp_WithoutOutputIntent()
    {
        var bytes = Render($"documentTitle: Notice\naccessibility: pdfua-1\n{Lato}", "# Notice\n\ntext");

        using var pdf = new PdfArchiveReader(bytes);
        Assert.True(pdf.Catalog.Data.ContainsKey("StructTreeRoot"));
        Assert.Equal("1", pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value);
        Assert.Equal("Notice", pdf.XmpTitle);
        Assert.Null(pdf.PdfAIdentification);
        Assert.Null(pdf.OutputIntent);
        Assert.All(pdf.Fonts, font => Assert.True(font.Embedded, $"{font.Name} is not embedded."));
    }

    [Theory]
    [InlineData("pdfa-2b", "2B")]
    [InlineData("pdfa-3b", "3B")]
    public void PdfUA_CombinesWithPdfA_DeclaringThePdfUASchema(string conformance, string expected)
    {
        var bytes = Render($"documentTitle: Notice\nconformance: {conformance}\naccessibility: pdfua-1\n{Lato}", "# Notice");

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal(expected, pdf.PdfAIdentification);
        Assert.Equal("1", pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value);
        Assert.NotNull(pdf.OutputIntent);
        XNamespace schema = "http://www.aiim.org/pdfa/ns/schema#";
        Assert.Equal(PdfUAId.NamespaceName, pdf.Xmp.Descendants(schema + "namespaceURI").Single().Value);
    }

    [Fact]
    public void PdfUA_AddsItsSchemaToTheCallersExtensionSchemas()
    {
        var caller = XDocument.Parse("""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/"
                    xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#">
                  <pdfaExtension:schemas>
                    <rdf:Bag>
                      <rdf:li rdf:parseType="Resource">
                        <pdfaSchema:namespaceURI>urn:example:profile</pdfaSchema:namespaceURI>
                      </rdf:li>
                    </rdf:Bag>
                  </pdfaExtension:schemas>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """);

        var bytes = Render(
            $"documentTitle: Notice\naccessibility: pdfua-1\n{Lato}",
            "# Notice",
            new RenderSettings { Conformance = PdfConformance.PdfA3B, XmpMetadata = caller });

        using var pdf = new PdfArchiveReader(bytes);
        XNamespace extension = "http://www.aiim.org/pdfa/ns/extension/";
        XNamespace schema = "http://www.aiim.org/pdfa/ns/schema#";
        var bag = Assert.Single(pdf.Xmp!.Descendants(extension + "schemas"));
        Assert.Equal(["urn:example:profile", PdfUAId.NamespaceName], bag.Descendants(schema + "namespaceURI").Select(uri => uri.Value));
    }

    [Fact]
    public void PdfUA_RefusesAStandardFont()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => Template("documentTitle: T\naccessibility: pdfua-1", "# Title"));

        Assert.Contains(error.Errors, message =>
            message.Contains("theme.fontName is not set, so the standard font Helvetica is used", StringComparison.Ordinal) &&
            message.Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal));
    }

    [Fact]
    public void PdfUAWithPdfA_RefusesAStandardFontOnceNamingBoth()
    {
        var error = Assert.Throws<DocumentTemplateException>(() =>
            Template("documentTitle: T\nconformance: pdfa-2b\naccessibility: pdfua-1", "# Title"));

        var font = Assert.Single(error.Errors, message => message.Contains("standard font", StringComparison.Ordinal));
        Assert.Contains("PDF/A-2b and PDF/UA-1 require every font to be embedded", font, StringComparison.Ordinal);
    }

    [Fact]
    public void PdfUA_NeedsADocumentTitle_OnTheAccessibilityLine()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => Template($"accessibility: pdfua-1\n{Lato}", "# Title"));

        var message = Assert.Single(error.Errors);
        Assert.Contains("requires a document title: set documentTitle", message, StringComparison.Ordinal);
        Assert.Equal(2, error.Line);
        Assert.Equal(2, error.Diagnostic!.Line);
    }

    [Fact]
    public void PdfUA_SkippedHeadingLevel_FailsNamingTheHeadingLine()
    {
        var error = Assert.Throws<DocumentTemplateException>(() =>
            Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "# Invoice\n\ntext\n\n### Lines"));

        var message = Assert.Single(error.Errors);
        Assert.Contains("level-3 heading ('###') follows a level-1 heading and skips a level", message, StringComparison.Ordinal);
        Assert.Equal(15, error.Line);
        Assert.Equal(15, error.Diagnostic!.Line);
    }

    [Theory]
    [InlineData(false, "# A\n\n:::if condition=\"show\"\n## B\n:::\n\n### C", 17, "level-3 heading ('###') follows a level-1 heading")]
    [InlineData(false, ":::if condition=\"show\"\n# A\n:::\n\n## B", 15, "The first heading is level 2")]
    public void PdfUA_ConditionalHeadings_AreCheckedPerRecord(bool show, string body, int line, string expected)
    {
        var template = Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", body);

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { show }));

        var message = Assert.Single(error.Errors);
        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.Contains($"at line {line} for record 1", message, StringComparison.Ordinal);
        Assert.Equal(line, error.Line);
        Assert.NotEmpty(template.Render(new { show = true }));
        Assert.False(template.Validate([new { show }]).IsValid);
    }

    [Fact]
    public void EmptyRowsFromTable_KeepsItsHeaderRowInTheTable_WithoutAHead()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            ":::table rowsFrom=\"items\"\n| Name | Value |\n|---|---|\n| {{ name }} | {{ value }} |\n:::",
            settings: null,
            record: new { items = Array.Empty<object>() });

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal("Document(Table(TR(TH,TH)))", StructureTree(pdf).ToString());
    }

    [Fact]
    public void PdfUA_FirstHeadingMustBeLevelOne()
    {
        var error = Assert.Throws<DocumentTemplateException>(() =>
            Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "text\n\n## Lines\n\n### Detail"));

        var message = Assert.Single(error.Errors);
        Assert.Contains("The first heading is level 2 ('##')", message, StringComparison.Ordinal);
        Assert.Equal(13, error.Line);
    }

    [Fact]
    public void Tagged_WithoutPdfUA_AllowsStandardFontsAndAnyHeadings()
    {
        var bytes = Render("tagged: true", "### Detail\n\n# Title");

        using var pdf = new PdfArchiveReader(bytes);
        Assert.Equal("Document(H3,H1)", StructureTree(pdf).ToString());
    }

    [Fact]
    public void PdfUA_DecorativeImage_IsAnArtifactAndAWarningWithItsRange()
    {
        var template = Template(
            $"documentTitle: T\naccessibility: pdfua-1\n{Lato}",
            "# Title\n\n![](invoices/assets/logo.png)\n\n:::image path=\"invoices/assets/logo.png\" left=1 top=1\n:::");

        var warnings = template.Warnings.Where(warning => warning.Code == "DECORATIVE_IMAGE").ToArray();
        Assert.Equal(2, warnings.Length);
        Assert.Equal((13, 1, 13, 30), (warnings[0].Line, warnings[0].Column, warnings[0].EndLine, warnings[0].EndColumn));
        Assert.Contains("'invoices/assets/logo.png' has no alternative text", warnings[0].Message, StringComparison.Ordinal);
        Assert.Equal(15, warnings[1].Line);
        Assert.Empty(warnings[0].Fixes);

        using var pdf = new PdfArchiveReader(template.Render(new { }));
        Assert.Equal("Document(H1)", StructureTree(pdf).ToString());
        var marked = pdf.Document.GetPage(1).GetMarkedContents();
        Assert.Equal(2, marked.Where(content => content.IsArtifact).SelectMany(content => content.Images).Count());
    }

    [Fact]
    public void DecorativeImage_IsNoWarningWithoutPdfUA()
    {
        var template = Template("documentTitle: T\ntagged: true", "![](invoices/assets/logo.png)");

        Assert.DoesNotContain(template.Warnings, warning => warning.Code == "DECORATIVE_IMAGE");
    }

    [Fact]
    public void PdfUAFromSettings_ValidatesTheTemplate()
    {
        var template = Template("documentTitle: T", "# Title\n\n### Skipped");

        var error = Assert.Throws<DocumentTemplateException>(() =>
            template.Render(new { }, new RenderSettings { Accessibility = PdfAccessibility.PdfUA1 }));

        Assert.Contains(error.Errors, message => message.Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal));
        Assert.Contains(error.Errors, message => message.Contains("skips a level", StringComparison.Ordinal) && message.Contains("at line 6", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tagged: maybe", "tagged takes 'true' or 'false', not 'maybe'.")]
    [InlineData("accessibility: pdfua-2", "accessibility 'pdfua-2' is not a known accessibility standard; use one of none, pdfua-1.")]
    public void FrontMatter_RejectsUnknownValues(string line, string expected)
    {
        var error = Assert.Throws<DocumentTemplateException>(() => Template($"documentTitle: T\n{line}", "text"));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.Equal(3, error.Line);
    }

    [Fact]
    public void Template_ExposesTaggedAndAccessibility()
    {
        Assert.False(Template("documentTitle: T", "text").Tagged);
        Assert.True(Template("documentTitle: T\ntagged: true", "text").Tagged);
        var accessible = Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "# Title");
        Assert.True(accessible.Tagged);
        Assert.Equal(PdfAccessibility.PdfUA1, accessible.Accessibility);
    }

    // ---- The PDF/UA sample (example/accessible), which CI validates with veraPDF ----

    [Fact]
    public void AccessibleExample_IsTaggedPdfUAAndPdfA_WithItsStructure()
    {
        using var scope = new TempDirectory();
        var templatePath = TemplateRenderingIntegrationTests.ExamplePath("accessible", "templates", "notice.md");
        var output = Path.Combine(scope.Path, "notice.pdf");

        var result = new Net.Code.Pdf.Templating.Services.TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: System.Text.Json.JsonDocument.Parse(File.ReadAllText(
                TemplateRenderingIntegrationTests.ExamplePath("accessible", "data", "notice.json"))).RootElement.Clone(),
            OutputPath: output), TestContext.Current.CancellationToken);

        Assert.Empty(result.Warnings);
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        Assert.Equal("2B", pdf.PdfAIdentification);
        Assert.Equal("1", pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value);
        Assert.Equal("en-GB", ((StringToken)pdf.Catalog.Data["Lang"]).Data);
        Assert.Equal(2, pdf.Document.NumberOfPages);
        var document = StructureTree(pdf);
        Assert.Equal(
            ["Figure", "H1", "P", "P", "H2", "Table", "P", "H2", "L", "H2", "BlockQuote", "H2", "P", "Table"],
            document.Children.Select(child => child.Role));
        Assert.Equal("Northwind Borough Council", ((StringToken)document.Find("Figure").Single().Dictionary.Data["Alt"]).Data);
        Assert.Single(document.Find("Link"));
        Assert.Equal(52, document.Find("Table").Last().Find("TBody").Single().Find("TR").Count());

        var again = Path.Combine(scope.Path, "again.pdf");
        new Net.Code.Pdf.Templating.Services.TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: System.Text.Json.JsonDocument.Parse(File.ReadAllText(
                TemplateRenderingIntegrationTests.ExamplePath("accessible", "data", "notice.json"))).RootElement.Clone(),
            OutputPath: again), TestContext.Current.CancellationToken);
        Assert.Equal(File.ReadAllBytes(output), File.ReadAllBytes(again));
    }

    // The parent tree value of a key (number tree with a flat /Nums array).
    private static DictionaryToken ParentTreeEntry(PdfArchiveReader pdf, int key)
    {
        var root = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["StructTreeRoot"]);
        var tree = (DictionaryToken)pdf.Resolve(root.Data["ParentTree"]);
        var numbers = (ArrayToken)pdf.Resolve(tree.Data["Nums"]);
        for (var i = 0; i < numbers.Data.Count; i += 2)
        {
            if (((NumericToken)numbers.Data[i]).Int == key)
            {
                return (DictionaryToken)pdf.Resolve(numbers.Data[i + 1]);
            }
        }

        throw new InvalidOperationException($"No parent tree entry {key}.");
    }

    private static Element StructureTree(PdfArchiveReader pdf)
    {
        var root = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["StructTreeRoot"]);
        Assert.Equal("StructTreeRoot", ((NameToken)root.Data["Type"]).Data);
        return Element.Read(pdf, (DictionaryToken)pdf.Resolve(root.Data["K"]));
    }

    /// <summary>A structure element as read back: its role, children, marked-content and object references.</summary>
    private sealed class Element
    {
        private Element(string role, DictionaryToken dictionary)
        {
            Role = role;
            Dictionary = dictionary;
        }

        public string Role { get; }

        public DictionaryToken Dictionary { get; }

        public List<Element> Children { get; } = [];

        public List<(int Mcid, IToken Page)> References { get; } = [];

        public List<DictionaryToken> ObjectReferences { get; } = [];

        public static Element Read(PdfArchiveReader pdf, DictionaryToken dictionary)
        {
            var element = new Element(((NameToken)dictionary.Data["S"]).Data, dictionary);
            if (!dictionary.Data.TryGetValue("K", out var kids))
            {
                return element;
            }

            foreach (var kid in ((ArrayToken)pdf.Resolve(kids)).Data)
            {
                var resolved = (DictionaryToken)pdf.Resolve(kid);
                switch (resolved.Data.TryGetValue("Type", out var type) ? ((NameToken)type).Data : null)
                {
                    case "MCR":
                        element.References.Add((((NumericToken)resolved.Data["MCID"]).Int, resolved.Data["Pg"]));
                        break;
                    case "OBJR":
                        element.ObjectReferences.Add(resolved);
                        break;
                    default:
                        Assert.True(resolved.Data.ContainsKey("P"));
                        element.Children.Add(Read(pdf, resolved));
                        break;
                }
            }

            return element;
        }

        public IEnumerable<Element> Find(string role) =>
            Children.SelectMany(child => child.Role == role ? [child] : child.Find(role));

        public override string ToString() =>
            Children.Count == 0 ? Role : $"{Role}({string.Join(",", Children.Select(child => child.ToString()))})";
    }
}
