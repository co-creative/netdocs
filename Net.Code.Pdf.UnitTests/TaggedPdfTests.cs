using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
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

    [Test]
    public async Task HeadingAndTable_GiveH2AndTableWithHeadOfTwoHeaderCellsAndBodyOfThreeRows()
    {
        var bytes = Render("documentTitle: T\ntagged: true", "## Lines\n\n| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |");

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(H2,Table(THead(TR(TH,TH)),TBody(TR(TD,TD),TR(TD,TD),TR(TD,TD))))");
        var header = document.Find("TH").First();
        var attributes = (DictionaryToken)pdf.Resolve(header.Dictionary.Data["A"]);
        await Assert.That(((NameToken)attributes.Data["O"]).Data).IsEqualTo("Table");
        await Assert.That(((NameToken)attributes.Data["Scope"]).Data).IsEqualTo("Column");

        // Each element's content is marked content with its MCID on the page; the text reads back from it.
        var page = pdf.Document.GetPage(1);
        var marked = page.GetMarkedContents();
        var heading = await Assert.That(marked).HasSingleItem(content => content.Tag == "H2");
        await Assert.That(string.Concat(heading.Letters.Select(letter => letter.Value))).IsEqualTo("Lines");
        await Assert.That((await Assert.That(document.Find("H2").Single().References).HasSingleItem()).Mcid).IsEqualTo(heading.MarkedContentIdentifier);
    }

    [Test]
    public async Task Lists_QuotesCodeAndFigures_GiveTheirElements()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            "- one\n- two\n\n> quoted\n\n```\ncode\n```\n\n![The logo](invoices/assets/logo.png)\n\n![](invoices/assets/logo.png)");

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(L(LI(Lbl,LBody(P)),LI(Lbl,LBody(P))),BlockQuote(P),Code,Figure)");
        await Assert.That(((StringToken)document.Find("Figure").Single().Dictionary.Data["Alt"]).Data).IsEqualTo("The logo");

        // The decorative image is an artifact; the figure's image is in its marked content.
        var marked = pdf.Document.GetPage(1).GetMarkedContents();
        await Assert.That(marked.Where(content => content.Tag == "Figure").SelectMany(content => content.Images)).HasSingleItem();
        await Assert.That(marked.Where(content => content.IsArtifact).SelectMany(content => content.Images)).HasSingleItem();
    }

    [Test]
    public async Task TableOfContents_IsTocWithATociPerEntryAndEveryLinkInALinkElement()
    {
        var bytes = Render("documentTitle: T\ntagged: true", ":::toc\n:::\n\n# One\n\nText[^a] and [back](#one).\n\n[^a]: A note.");

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(TOC(TOCI(Link,Link)),H1,P(Link,Link),L(LI(Lbl,LBody(P))))");

        // Every link annotation (the toc entry, its page number, the note reference, the link) has a Link parent.
        var annotations = pdf.Document.GetPage(1).Dictionary.Data["Annots"];
        foreach (var annotation in ((ArrayToken)pdf.Resolve(annotations)).Data.Select(token => (DictionaryToken)pdf.Resolve(token)))
        {
            var key = ((NumericToken)annotation.Data["StructParent"]).Int;
            var parent = (DictionaryToken)ParentTreeEntry(pdf, key);
            await Assert.That(((NameToken)parent.Data["S"]).Data).IsEqualTo("Link");
        }
    }

    [Test]
    public async Task Link_IsALinkElementWithItsTextAndAnnotation()
    {
        var bytes = Render("documentTitle: T\ntagged: true", "Pay at [the shop](https://shop.example) today.");

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(P(Link))");
        var link = document.Find("Link").Single();
        var objectReference = await Assert.That(link.ObjectReferences).HasSingleItem();
        var annotation = (DictionaryToken)pdf.Resolve(objectReference.Data["Obj"]);
        await Assert.That(((StringToken)annotation.Data["Contents"]).Data).IsEqualTo("the shop");

        // The annotation's StructParent leads back to the Link element through the parent tree.
        var key = ((NumericToken)annotation.Data["StructParent"]).Int;
        await Assert.That(ParentTreeEntry(pdf, key)).IsSameReferenceAs(link.Dictionary);
        var page = pdf.Document.GetPage(1);
        await Assert.That(((NameToken)page.Dictionary.Data["Tabs"]).Data).IsEqualTo("S");
    }

    [Test]
    public async Task Catalog_HasMarkInfoLanguageAndDisplayDocTitle_PagesTheirParentTreeKeys()
    {
        var english = Render("documentTitle: T\ntagged: true", "# Title");
        var belgian = Render("documentTitle: T\ntagged: true\nculture: nl-BE", "# Title");
        var setting = Render("documentTitle: T\ntagged: true", "# Title", new RenderSettings { Culture = CultureInfo.GetCultureInfo("fr-BE") });

        using var pdf = new PdfArchiveReader(english);
        var markInfo = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["MarkInfo"]);
        await Assert.That(((BooleanToken)markInfo.Data["Marked"]).Data).IsTrue();
        await Assert.That(((StringToken)pdf.Catalog.Data["Lang"]).Data).IsEqualTo("en");
        var preferences = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["ViewerPreferences"]);
        await Assert.That(((BooleanToken)preferences.Data["DisplayDocTitle"]).Data).IsTrue();
        await Assert.That(((NumericToken)pdf.Document.GetPage(1).Dictionary.Data["StructParents"]).Int).IsEqualTo(0);

        using var nl = new PdfArchiveReader(belgian);
        await Assert.That(((StringToken)nl.Catalog.Data["Lang"]).Data).IsEqualTo("nl-BE");
        using var fr = new PdfArchiveReader(setting);
        await Assert.That(((StringToken)fr.Catalog.Data["Lang"]).Data).IsEqualTo("fr-BE");
    }

    [Test]
    public async Task Untagged_IsUnchanged_TaggedFalseGivesTheSameBytes()
    {
        const string body = "# Title\n\n- item\n\n[link](https://example.com)";
        var plain = Render("documentTitle: T", body);
        var tagFalse = Render("documentTitle: T\ntagged: false", body);
        var settingFalse = Render("documentTitle: T", body, new RenderSettings { Tagged = false });

        await Assert.That(tagFalse).IsEquivalentTo(plain, CollectionOrdering.Matching);
        await Assert.That(settingFalse).IsEquivalentTo(plain, CollectionOrdering.Matching);
        using var pdf = new PdfArchiveReader(plain);
        await Assert.That(pdf.Catalog.Data.ContainsKey("StructTreeRoot")).IsFalse();
        await Assert.That(pdf.Catalog.Data.ContainsKey("MarkInfo")).IsFalse();
        await Assert.That(pdf.Catalog.Data.ContainsKey("Lang")).IsFalse();
        await Assert.That(pdf.Document.GetPage(1).Dictionary.Data.ContainsKey("StructParents")).IsFalse();
        await Assert.That(pdf.Document.GetPage(1).GetMarkedContents()).IsEmpty();
    }

    [Test]
    public async Task Tagged_IsByteDeterministic_AndTheSettingTagsAnUntaggedTemplate()
    {
        const string body = "# Title\n\ntext";
        var first = Render("documentTitle: T\ntagged: true", body);
        var second = Render("documentTitle: T\ntagged: true", body);
        var bySetting = Render("documentTitle: T", body, new RenderSettings { Tagged = true });

        await Assert.That(second).IsEquivalentTo(first, CollectionOrdering.Matching);
        await Assert.That(bySetting).IsEquivalentTo(first, CollectionOrdering.Matching);
    }

    // ---- Requirement: Page furniture as artifacts ----

    [Test]
    public async Task Footer_IsAnArtifactOnEveryPage_AndInNoElement()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true\ntheme:\n  footerText: Footer line",
            "# One\n\n:::pageBreak\n:::\n\n# Two\n\n:::pageBreak\n:::\n\n# Three");

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.Document.NumberOfPages).IsEqualTo(3);
        for (var number = 1; number <= 3; number++)
        {
            var marked = pdf.Document.GetPage(number).GetMarkedContents();
            var artifacts = string.Concat(marked.Where(content => content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
            var tagged = string.Concat(marked.Where(content => !content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
            await Assert.That(artifacts.Replace(" ", string.Empty, StringComparison.Ordinal)).Contains("Footerline");
            await Assert.That(artifacts.Replace(" ", string.Empty, StringComparison.Ordinal)).Contains($"{number}/3");
            await Assert.That(tagged).DoesNotContain("Footer", StringComparison.Ordinal);
        }

        await Assert.That((await StructureTree(pdf)).ToString()).IsEqualTo("Document(H1,H1,H1)");
    }

    [Test]
    public async Task TableSplitOverPages_IsOneTable_RepeatedHeaderIsAnArtifact()
    {
        var rows = new StringBuilder("| Item | Price |\n|---|---|\n");
        for (var i = 0; i < 90; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"| item {i} | {i} |\n");
        }

        var bytes = Render("documentTitle: T\ntagged: true", rows.ToString());

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.Document.NumberOfPages > 1).IsTrue();
        var table = await Assert.That((await StructureTree(pdf)).Find("Table")).HasSingleItem();
        await Assert.That(table.Find("THead").Single().Find("TR")).HasSingleItem();
        await Assert.That(table.Find("TBody").Single().Find("TR").Count()).IsEqualTo(90);

        var page2 = pdf.Document.GetPage(2).GetMarkedContents();
        var artifacts = string.Concat(page2.Where(content => content.IsArtifact).SelectMany(content => content.Letters).Select(letter => letter.Value));
        await Assert.That(artifacts).Contains("Item", StringComparison.Ordinal);
        await Assert.That(page2).DoesNotContain(content => content.Tag == "TH");
    }

    // ---- Requirement: Links on repeated content ----

    private const string ThreePages = "# One\n\n:::pageBreak\n:::\n\nTwo\n\n:::pageBreak\n:::\n\nThree";

    [Test]
    public async Task LinkInTextOnAllPages_IsOneLinkWithAnAnnotationPerPage_TheCopiesAreArtifacts()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            ":::paragraph left=2 top=0.5 width=12 pages=all\nSee [our shop](https://shop.example) or [mail](mailto:a@shop.example)\n:::\n\n" + ThreePages);

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(P(Link,Link),H1,P,P)");
        var links = document.Find("Link").ToArray();
        await AssertAnnotations(pdf, links[0], "our shop", 1, 2, 3);
        await AssertAnnotations(pdf, links[1], "mail", 1, 2, 3);
        await AssertEveryAnnotationHasALink(pdf, 6);
        await Assert.That(links[0].References).HasSingleItem();
        for (var number = 2; number <= 3; number++)
        {
            await Assert.That(TextOf(pdf, number, artifacts: true)).Contains("our shop", StringComparison.Ordinal);
            await Assert.That(TextOf(pdf, number, artifacts: false)).DoesNotContain("our shop", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task WrappedLinkOnTheFollowingPages_IsOneLinkWithOnlyAnnotations_DescribedByItsText()
    {
        const string text = "[The office staff of the shop](https://shop.example)";
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            $":::paragraph left=2 top=0.5 width=3 pages=following\n{text}\n:::\n\n" + ThreePages);
        var original = Render("documentTitle: T\ntagged: true", $":::paragraph left=2 top=0.5 width=3\n{text}\n:::");

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(P(Link),H1,P,P)");
        var link = document.Find("Link").Single();
        await Assert.That(link.References).IsEmpty();

        // The description is the one the link has where its text is in the structure.
        using var once = new PdfArchiveReader(original);
        var annotation = (DictionaryToken)once.Resolve((await StructureTree(once)).Find("Link").Single().ObjectReferences[0].Data["Obj"]);
        var description = ((StringToken)annotation.Data["Contents"]).Data;
        await Assert.That(description).StartsWith("The office", StringComparison.Ordinal);
        await AssertAnnotations(pdf, link, description, 2, 2, 3, 3);
        await AssertEveryAnnotationHasALink(pdf, 4);
        await Assert.That(TextOf(pdf, 2, artifacts: true)).Contains("office", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("all", new[] { 1, 2, 3 })]
    [Arguments("following", new[] { 2, 3 })]
    public async Task RepeatedImageWithALink_IsOneLinkWithItsAnnotations_DescribedByTheAlternativeText(string repeat, int[] pages)
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            $":::image path=\"invoices/assets/logo.png\" left=16 top=1 width=2 pages={repeat} alt=\"Northwind\" link=\"https://northwind.example\"\n:::\n\n" + ThreePages);

        using var pdf = new PdfArchiveReader(bytes);
        var document = await StructureTree(pdf);
        await Assert.That(document.ToString()).IsEqualTo("Document(Link(Figure),H1,P,P)");
        await AssertAnnotations(pdf, document.Find("Link").Single(), "Northwind", pages);
        await AssertEveryAnnotationHasALink(pdf, pages.Length);
        await Assert.That(pdf.Document.GetPage(3).GetMarkedContents().Where(content => content.IsArtifact).SelectMany(content => content.Images)).HasSingleItem();
    }

    [Test]
    public async Task LinksInARepeatedHeaderRow_HaveAnAnnotationOnEveryPageOfTheTable()
    {
        var rows = new StringBuilder("| [Item](https://shop.example/items) | [Price](https://shop.example/prices) |\n|---|---|\n");
        for (var i = 0; i < 90; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"| item {i} | [{i}](https://shop.example/{i}) |\n");
        }

        var bytes = Render("documentTitle: T\ntagged: true", rows.ToString());

        using var pdf = new PdfArchiveReader(bytes);
        var pages = Enumerable.Range(1, pdf.Document.NumberOfPages).ToArray();
        await Assert.That(pages.Length).IsGreaterThan(1);
        var head = (await StructureTree(pdf)).Find("THead").Single();
        await Assert.That(head.ToString()).IsEqualTo("THead(TR(TH(Link),TH(Link)))");
        var links = head.Find("Link").ToArray();
        await AssertAnnotations(pdf, links[0], "Item", pages);
        await AssertAnnotations(pdf, links[1], "Price", pages);
        await AssertEveryAnnotationHasALink(pdf, 90 + (2 * pages.Length));
        await Assert.That(TextOf(pdf, 2, artifacts: true)).Contains("Item", StringComparison.Ordinal);
    }

    // The annotations of a link element: on these pages, in this order, all with the same description.
    private static async Task AssertAnnotations(PdfArchiveReader pdf, Element link, string description, params int[] pages)
    {
        var numbers = new List<int>();
        foreach (var reference in link.ObjectReferences)
        {
            var annotation = (DictionaryToken)pdf.Resolve(reference.Data["Obj"]);
            await Assert.That(((StringToken)annotation.Data["Contents"]).Data).IsEqualTo(description);
            await Assert.That(ParentTreeEntry(pdf, ((NumericToken)annotation.Data["StructParent"]).Int)).IsSameReferenceAs(link.Dictionary);
            var page = pdf.Resolve(reference.Data["Pg"]);
            numbers.Add(Enumerable.Range(1, pdf.Document.NumberOfPages).Single(number =>
                ReferenceEquals(pdf.Document.GetPage(number).Dictionary, page) ||
                ((NumericToken)pdf.Document.GetPage(number).Dictionary.Data["StructParents"]).Int == ((NumericToken)((DictionaryToken)page).Data["StructParents"]).Int));
        }

        await Assert.That(numbers).IsEquivalentTo(pages, CollectionOrdering.Matching);
    }

    private static async Task AssertEveryAnnotationHasALink(PdfArchiveReader pdf, int count)
    {
        var found = 0;
        for (var number = 1; number <= pdf.Document.NumberOfPages; number++)
        {
            if (!pdf.Document.GetPage(number).Dictionary.Data.TryGetValue("Annots", out var annotations))
            {
                continue;
            }

            foreach (var annotation in ((ArrayToken)pdf.Resolve(annotations)).Data.Select(token => (DictionaryToken)pdf.Resolve(token)))
            {
                found++;
                await Assert.That(annotation.Data.ContainsKey("StructParent")).IsTrue();
                var parent = ParentTreeEntry(pdf, ((NumericToken)annotation.Data["StructParent"]).Int);
                await Assert.That(((NameToken)parent.Data["S"]).Data).IsEqualTo("Link");
            }
        }

        await Assert.That(found).IsEqualTo(count);
    }

    private static string TextOf(PdfArchiveReader pdf, int page, bool artifacts) =>
        string.Concat(pdf.Document.GetPage(page).GetMarkedContents()
            .Where(content => content.IsArtifact == artifacts)
            .SelectMany(content => content.Letters)
            .Select(letter => letter.Value));

    // ---- Requirement: PDF/UA-1 ----

    [Test]
    public async Task PdfUA_Tags_AndIdentifiesItselfInXmp_WithoutOutputIntent()
    {
        var bytes = Render($"documentTitle: Notice\naccessibility: pdfua-1\n{Lato}", "# Notice\n\ntext");

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.Catalog.Data.ContainsKey("StructTreeRoot")).IsTrue();
        await Assert.That(pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value).IsEqualTo("1");
        await Assert.That(pdf.XmpTitle).IsEqualTo("Notice");
        Assert.Null(pdf.PdfAIdentification);
        Assert.Null(pdf.OutputIntent);
        foreach (var font in pdf.Fonts)
        {
            await Assert.That(font.Embedded).IsTrue().Because($"{font.Name} is not embedded.");
        }
    }

    [Test]
    [Arguments("pdfa-2b", "2B")]
    [Arguments("pdfa-3b", "3B")]
    public async Task PdfUA_CombinesWithPdfA_DeclaringThePdfUASchema(string conformance, string expected)
    {
        var bytes = Render($"documentTitle: Notice\nconformance: {conformance}\naccessibility: pdfua-1\n{Lato}", "# Notice");

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That(pdf.PdfAIdentification).IsEqualTo(expected);
        await Assert.That(pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value).IsEqualTo("1");
        Assert.NotNull(pdf.OutputIntent);
        XNamespace schema = "http://www.aiim.org/pdfa/ns/schema#";
        await Assert.That(pdf.Xmp.Descendants(schema + "namespaceURI").Single().Value).IsEqualTo(PdfUAId.NamespaceName);
    }

    [Test]
    public async Task PdfUA_AddsItsSchemaToTheCallersExtensionSchemas()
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
        var bag = await Assert.That(pdf.Xmp!.Descendants(extension + "schemas")).HasSingleItem();
        await Assert.That(bag.Descendants(schema + "namespaceURI").Select(uri => uri.Value)).IsEquivalentTo(["urn:example:profile", PdfUAId.NamespaceName], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PdfUA_RefusesAStandardFont()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Template("documentTitle: T\naccessibility: pdfua-1", "# Title"));

        await Assert.That(error.Errors).Contains(message =>
            message.Contains("theme.fontName is not set, so the standard font Helvetica is used", StringComparison.Ordinal) &&
            message.Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal));
    }

    [Test]
    public async Task PdfUAWithPdfA_RefusesAStandardFontOnceNamingBoth()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            Template("documentTitle: T\nconformance: pdfa-2b\naccessibility: pdfua-1", "# Title"));

        var font = await Assert.That(error.Errors).HasSingleItem(message => message.Contains("standard font", StringComparison.Ordinal));
        await Assert.That(font).Contains("PDF/A-2b and PDF/UA-1 require every font to be embedded", StringComparison.Ordinal);
    }

    [Test]
    public async Task PdfUA_NeedsADocumentTitle_OnTheAccessibilityLine()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Template($"accessibility: pdfua-1\n{Lato}", "# Title"));

        var message = await Assert.That(error.Errors).HasSingleItem();
        await Assert.That(message).Contains("requires a document title: set documentTitle", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(2);
        await Assert.That(error.Diagnostic!.Line).IsEqualTo(2);
    }

    [Test]
    public async Task PdfUA_SkippedHeadingLevel_FailsNamingTheHeadingLine()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "# Invoice\n\ntext\n\n### Lines"));

        var message = await Assert.That(error.Errors).HasSingleItem();
        await Assert.That(message).Contains("level-3 heading ('###') follows a level-1 heading and skips a level", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(15);
        await Assert.That(error.Diagnostic!.Line).IsEqualTo(15);
    }

    [Test]
    [Arguments(false, "# A\n\n:::if condition=\"show\"\n## B\n:::\n\n### C", 17, "level-3 heading ('###') follows a level-1 heading")]
    [Arguments(false, ":::if condition=\"show\"\n# A\n:::\n\n## B", 15, "The first heading is level 2")]
    public async Task PdfUA_ConditionalHeadings_AreCheckedPerRecord(bool show, string body, int line, string expected)
    {
        var template = Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", body);

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { show }));

        var message = await Assert.That(error.Errors).HasSingleItem();
        await Assert.That(message).Contains(expected, StringComparison.Ordinal);
        await Assert.That(message).Contains($"at line {line} for record 1", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(line);
        await Assert.That(template.Render(new { show = true })).IsNotEmpty();
        await Assert.That(template.Validate([new { show }]).IsValid).IsFalse();
    }

    [Test]
    public async Task EmptyRowsFromTable_KeepsItsHeaderRowInTheTable_WithoutAHead()
    {
        var bytes = Render(
            "documentTitle: T\ntagged: true",
            ":::table rowsFrom=\"items\"\n| Name | Value |\n|---|---|\n| {{ name }} | {{ value }} |\n:::",
            settings: null,
            record: new { items = Array.Empty<object>() });

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That((await StructureTree(pdf)).ToString()).IsEqualTo("Document(Table(TR(TH,TH)))");
    }

    [Test]
    public async Task PdfUA_FirstHeadingMustBeLevelOne()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "text\n\n## Lines\n\n### Detail"));

        var message = await Assert.That(error.Errors).HasSingleItem();
        await Assert.That(message).Contains("The first heading is level 2 ('##')", StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(13);
    }

    [Test]
    public async Task Tagged_WithoutPdfUA_AllowsStandardFontsAndAnyHeadings()
    {
        var bytes = Render("tagged: true", "### Detail\n\n# Title");

        using var pdf = new PdfArchiveReader(bytes);
        await Assert.That((await StructureTree(pdf)).ToString()).IsEqualTo("Document(H3,H1)");
    }

    [Test]
    public async Task PdfUA_DecorativeImage_IsAnArtifactAndAWarningWithItsRange()
    {
        var template = Template(
            $"documentTitle: T\naccessibility: pdfua-1\n{Lato}",
            "# Title\n\n![](invoices/assets/logo.png)\n\n:::image path=\"invoices/assets/logo.png\" left=1 top=1\n:::");

        var warnings = template.Warnings.Where(warning => warning.Code == "DECORATIVE_IMAGE").ToArray();
        await Assert.That(warnings.Length).IsEqualTo(2);
        await Assert.That((warnings[0].Line, warnings[0].Column, warnings[0].EndLine, warnings[0].EndColumn)).IsEqualTo((13, 1, 13, 30));
        await Assert.That(warnings[0].Message).Contains("'invoices/assets/logo.png' has no alternative text", StringComparison.Ordinal);
        await Assert.That(warnings[1].Line).IsEqualTo(15);
        await Assert.That(warnings[0].Fixes).IsEmpty();

        using var pdf = new PdfArchiveReader(template.Render(new { }));
        await Assert.That((await StructureTree(pdf)).ToString()).IsEqualTo("Document(H1)");
        var marked = pdf.Document.GetPage(1).GetMarkedContents();
        await Assert.That(marked.Where(content => content.IsArtifact).SelectMany(content => content.Images).Count()).IsEqualTo(2);
    }

    [Test]
    public async Task DecorativeImage_IsNoWarningWithoutPdfUA()
    {
        var template = Template("documentTitle: T\ntagged: true", "![](invoices/assets/logo.png)");

        await Assert.That(template.Warnings).DoesNotContain(warning => warning.Code == "DECORATIVE_IMAGE");
    }

    [Test]
    public async Task PdfUAFromSettings_ValidatesTheTemplate()
    {
        var template = Template("documentTitle: T", "# Title\n\n### Skipped");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            template.Render(new { }, new RenderSettings { Accessibility = PdfAccessibility.PdfUA1 }));

        await Assert.That(error.Errors).Contains(message => message.Contains("PDF/UA-1 requires every font to be embedded", StringComparison.Ordinal));
        await Assert.That(error.Errors).Contains(message => message.Contains("skips a level", StringComparison.Ordinal) && message.Contains("at line 6", StringComparison.Ordinal));
    }

    [Test]
    [Arguments("tagged: maybe", "tagged takes 'true' or 'false', not 'maybe'.")]
    [Arguments("accessibility: pdfua-2", "accessibility 'pdfua-2' is not a known accessibility standard; use one of none, pdfua-1.")]
    public async Task FrontMatter_RejectsUnknownValues(string line, string expected)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Template($"documentTitle: T\n{line}", "text"));

        await Assert.That(error.Message).Contains(expected, StringComparison.Ordinal);
        await Assert.That(error.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Template_ExposesTaggedAndAccessibility()
    {
        await Assert.That(Template("documentTitle: T", "text").Tagged).IsFalse();
        await Assert.That(Template("documentTitle: T\ntagged: true", "text").Tagged).IsTrue();
        var accessible = Template($"documentTitle: T\naccessibility: pdfua-1\n{Lato}", "# Title");
        await Assert.That(accessible.Tagged).IsTrue();
        await Assert.That(accessible.Accessibility).IsEqualTo(PdfAccessibility.PdfUA1);
    }

    // ---- The PDF/UA sample (example/accessible), which CI validates with veraPDF ----

    [Test]
    public async Task AccessibleExample_IsTaggedPdfUAAndPdfA_WithItsStructure()
    {
        using var scope = new TempDirectory();
        var templatePath = TemplateRenderingIntegrationTests.ExamplePath("accessible", "templates", "notice.md");
        var output = Path.Combine(scope.Path, "notice.pdf");

        var result = new Net.Code.Pdf.Templating.Services.TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: System.Text.Json.JsonDocument.Parse(File.ReadAllText(
                TemplateRenderingIntegrationTests.ExamplePath("accessible", "data", "notice.json"))).RootElement.Clone(),
            OutputPath: output), TestContext.Current!.Execution.CancellationToken);

        await Assert.That(result.Warnings).IsEmpty();
        using var pdf = new PdfArchiveReader(File.ReadAllBytes(output));
        await Assert.That(pdf.PdfAIdentification).IsEqualTo("2B");
        await Assert.That(pdf.Xmp!.Descendants(PdfUAId + "part").Single().Value).IsEqualTo("1");
        await Assert.That(((StringToken)pdf.Catalog.Data["Lang"]).Data).IsEqualTo("en-GB");
        await Assert.That(pdf.Document.NumberOfPages).IsEqualTo(2);
        var document = await StructureTree(pdf);
        await Assert.That(document.Children.Select(child => child.Role)).IsEquivalentTo(["Figure", "H1", "P", "P", "H2", "Table", "P", "H2", "L", "H2", "BlockQuote", "H2", "P", "Table"], CollectionOrdering.Matching);
        await Assert.That(((StringToken)document.Find("Figure").Single().Dictionary.Data["Alt"]).Data).IsEqualTo("Northwind Borough Council");
        await Assert.That(document.Find("Link")).HasSingleItem();
        await Assert.That(document.Find("Table").Last().Find("TBody").Single().Find("TR").Count()).IsEqualTo(52);

        var again = Path.Combine(scope.Path, "again.pdf");
        new Net.Code.Pdf.Templating.Services.TemplateRenderService().Render(new RenderOptions(
            TemplateContent: File.ReadAllText(templatePath),
            TemplateName: templatePath,
            Records: System.Text.Json.JsonDocument.Parse(File.ReadAllText(
                TemplateRenderingIntegrationTests.ExamplePath("accessible", "data", "notice.json"))).RootElement.Clone(),
            OutputPath: again), TestContext.Current!.Execution.CancellationToken);
        await Assert.That(File.ReadAllBytes(again)).IsEquivalentTo(File.ReadAllBytes(output), CollectionOrdering.Matching);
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

    internal static async Task<Element> StructureTree(PdfArchiveReader pdf)
    {
        var root = (DictionaryToken)pdf.Resolve(pdf.Catalog.Data["StructTreeRoot"]);
        await Assert.That(((NameToken)root.Data["Type"]).Data).IsEqualTo("StructTreeRoot");
        return await Element.Read(pdf, (DictionaryToken)pdf.Resolve(root.Data["K"]));
    }

    /// <summary>A structure element as read back: its role, children, marked-content and object references.</summary>
    internal sealed class Element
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

        public static async Task<Element> Read(PdfArchiveReader pdf, DictionaryToken dictionary)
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
                        await Assert.That(resolved.Data.ContainsKey("P")).IsTrue();
                        element.Children.Add(await Read(pdf, resolved));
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
