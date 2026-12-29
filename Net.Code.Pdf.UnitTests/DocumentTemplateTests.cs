using Net.Code.Pdf.Templating.Rendering.Archiving;
using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Scenarios of specs/document-generation/spec.md: the in-process library API.</summary>
public sealed class DocumentTemplateTests
{
    private const string QuoteTemplate = """
        ---
        documentTitle: "Quote {{ number }}"
        ---

        # Quote {{ number }}

        Customer: {{ customer.name }}

        :::table rowsFrom=lines
        | Item | Price |
        |---|---:|
        | {{ description }} | {{ price | number:2 }} |
        :::
        """;

    [Test]
    public async Task Parse_RendersAnyNumberOfRecords()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate, new TemplateOptions { Name = "quote.md" });

        var first = PdfText(template.Render(Quote("Q-1", "Alice")));
        var second = PdfText(template.Render(Quote("Q-2", "Bob")));

        await Assert.That(first).Contains("Quote Q-1");
        await Assert.That(first).Contains("Customer: Alice");
        await Assert.That(second).Contains("Quote Q-2");
        await Assert.That(second).Contains("Customer: Bob");
        await Assert.That(template.Name).IsEqualTo("quote.md");
    }

    [Test]
    public async Task Render_PlainObject_UsesCamelCaseNames()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);

        var record = new QuoteRecord("Q-1", new CustomerRecord("Alice"), [new LineRecord("Widget", 12.5m)]);
        var text = PdfText(template.Render(record));

        await Assert.That(text).Contains("Quote Q-1");
        await Assert.That(text).Contains("Widget");
        await Assert.That(text).Contains("12.50");
    }

    [Test]
    public async Task Render_PascalCaseJson_StillBindsCaseInsensitively()
    {
        var template = DocumentTemplate.Parse("Number: {{ number }}");
        using var json = JsonDocument.Parse("""{ "Number": "Q-9" }""");

        await Assert.That(PdfText(template.Render(json.RootElement))).Contains("Number: Q-9");
    }

    [Test]
    public async Task Render_ToBytes_GivesAValidPdfWithoutWritingFiles()
    {
        using var scope = new TempDirectory();
        var template = DocumentTemplate.Parse(QuoteTemplate);

        var bytes = template.Render(Quote("Q-1", "Alice"));

        await Assert.That(bytes.AsSpan().StartsWith("%PDF-"u8)).IsTrue();
        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.NumberOfPages).IsEqualTo(1);
        await Assert.That(pdf.Information.Title).IsEqualTo("Quote Q-1");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task Render_SameRecordTwice_GivesIdenticalBytes()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);

        await Assert.That(template.Render(Quote("Q-1", "Alice"))).IsEquivalentTo(template.Render(Quote("Q-1", "Alice")), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Render_WithCreationDate_WritesThatDate()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        var settings = new RenderSettings { CreationDate = new DateTimeOffset(2026, 3, 31, 12, 0, 0, TimeSpan.Zero) };

        using var pdf = PdfDocument.Open(template.Render(Quote("Q-1", "Alice"), settings));

        await Assert.That(pdf.Information.CreationDate).IsEqualTo("D:20260331120000Z");
    }

    [Test]
    public async Task RenderAsync_WritesToTheCallersStream_AndLeavesItOpen()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        using var stream = new MemoryStream();

        await template.RenderAsync(Quote("Q-1", "Alice"), stream, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(stream.CanWrite).IsTrue();
        await Assert.That(PdfText(stream.ToArray())).Contains("Quote Q-1");
    }

    [Test]
    public async Task RenderAsync_Cancelled_ThrowsAndLeavesTheStreamOpenAndEmpty()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => template.RenderAsync(Quote("Q-1", "Alice"), stream, cancellationToken: cancellation.Token));

        await Assert.That(stream.CanWrite).IsTrue();
        await Assert.That(stream.Length).IsEqualTo(0);
    }

    [Test]
    public async Task Render_FiftyRecordsInParallel_EachPdfHasOnlyItsOwnValues()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        var results = new byte[50][];

        Parallel.For(0, results.Length, index => results[index] = template.Render(Quote($"Q-{index:00}", $"Customer{index:00}")));

        for (var index = 0; index < results.Length; index++)
        {
            var text = PdfText(results[index]);
            await Assert.That(text).Contains($"Quote Q-{index:00}");
            await Assert.That(text).Contains($"Customer: Customer{index:00}");
            var other = (index + 1) % results.Length;
            await Assert.That(text).DoesNotContain($"Customer{other:00}");
        }
    }

    [Test]
    public async Task Parse_UnsupportedDirective_FailsNamingTemplateAndLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n:::chart\n:::\n", new TemplateOptions { Name = "quote.md" }));

        await Assert.That(exception.Message).Contains("'quote.md'");
        await Assert.That(exception.Message).Contains("line 3");
        await Assert.That(exception.Message).Contains("chart");
        await Assert.That(exception.TemplateName).IsEqualTo("quote.md");
        await Assert.That(exception.Line).IsEqualTo(3);
        Assert.Null(exception.Record);
    }

    [Test]
    public async Task Render_MissingField_FailsNamingTemplateLineAndField()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal: {{ totals.grand }}\n", new TemplateOptions { Name = "quote.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { number = "Q-1" }));

        await Assert.That(exception.Message).Contains("'quote.md'");
        await Assert.That(exception.Message).Contains("line 3");
        await Assert.That(exception.Message).Contains("totals.grand");
        await Assert.That(exception.Message).Contains("record 1");
        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Record).IsEqualTo("1");
    }

    [Test]
    public async Task Render_WithRecordId_NamesTheRecordById()
    {
        var template = DocumentTemplate.Parse("Total: {{ total }}", new TemplateOptions { Name = "quote.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { number = "Q-1" }, new RenderSettings { RecordId = "Q-1" }));

        await Assert.That(exception.Message).Contains("record 'Q-1'");
        await Assert.That(exception.Record).IsEqualTo("'Q-1'");
    }

    [Test]
    public async Task Render_InvalidBoundDocument_FailsNamingTemplateLineAndRecord()
    {
        // The image path is bound from data, so it is validated per record.
        var parsed = DocumentTemplate.Parse("Intro\n\n:::image path=\"{{ logo }}\" width=2\n:::\n", new TemplateOptions { Name = "doc.md" });
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => parsed.Render(new { logo = " " }));

        await Assert.That(exception.Message).Contains("'doc.md' at line 3");
        await Assert.That(exception.Message).Contains("record 1");
        await Assert.That(exception.Message).Contains("path is required");
    }

    [Test]
    [Arguments("Intro\n\nDear {{ customer name }},", 3, "{{ customer name }}")]
    [Arguments("Intro\n\nTotal: {{ total | number:2 }", 3, "{{ total | number:2 }")]
    [Arguments("Intro\n\n# Ratio {{ a/b }}", 3, "{{ a/b }}")]
    [Arguments("Intro\n\nTotal: total }} EUR", 3, "total }}")]
    [Arguments("Intro\n\n:::table rowsFrom=rows\n| A |\n|---|\n| {{ a b }} |\n:::\n", 6, "{{ a b }}")]
    [Arguments("---\ndocumentTitle: \"Quote {{ number\"\n---\n\nHello", 2, "{{ number")]
    public async Task Parse_MalformedPlaceholder_FailsNamingLineAndFragment(string markdown, int line, string fragment)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("Malformed placeholder");
        await Assert.That(exception.Message).Contains($"'{fragment}'");
        await Assert.That(exception.Line).IsEqualTo(line);
    }

    [Test]
    public async Task Parse_QuotedFilterArgumentWithBraces_IsNotMalformed()
    {
        var template = DocumentTemplate.Parse("Ref: {{ reference | default:\"}}\" }} and {single} braces");

        await Assert.That(PdfText(template.Render(new { }))).Contains("Ref: }} and {single} braces");
    }

    [Test]
    public async Task Parse_IfBlocksNestedSixtyFourDeep_Render()
    {
        var template = DocumentTemplate.Parse(NestedIfs(64));

        await Assert.That(PdfText(template.Render(new { show = true }))).Contains("deepest");
    }

    [Test]
    public async Task Parse_IfBlocksNestedSixtyFiveDeep_FailNamingTheLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(NestedIfs(65), new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("nested more than 64");
        await Assert.That(exception.Line).IsEqualTo(66);
    }

    [Test]
    public void Parse_IfBlocksNestedThousandsDeep_FailWithoutOverflowingTheStack()
    {
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(NestedIfs(100_000)));
    }

    /// <summary><paramref name="depth"/> nested <c>:::if</c> blocks after an intro line; the first is on line 2.</summary>
    private static string NestedIfs(int depth)
    {
        var builder = new System.Text.StringBuilder("Intro\n");
        builder.Insert(builder.Length, ":::if condition=\"show\"\n", depth);
        builder.Append("deepest\n");
        builder.Insert(builder.Length, ":::\n", depth);
        return builder.ToString();
    }

    [Test]
    public void Parse_PlaceholderInADirectiveOption_Fails()
    {
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n:::paragraph fontSize={{ size }}\ntext\n:::\n"));
    }

    [Test]
    public async Task Render_ParagraphDirectiveWithOnlyAnEmptyValue_DrawsNothing()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::paragraph\n{{ note }}\n:::\n\nOutro\n");

        using var pdf = PdfDocument.Open(template.Render(new { note = "" }));

        await Assert.That(string.Concat(pdf.GetPage(1).Text.Where(c => !char.IsWhiteSpace(c)))).StartsWith("IntroOutro", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_BreakTagInATableCell_SetsTheCellOnTwoLines()
    {
        var template = DocumentTemplate.Parse("| Address |\n|---|\n| {{ street }}<br>{{ city }} |\n");

        using var pdf = PdfDocument.Open(template.Render(new { street = "Main Street 1", city = "Ghent" }));

        var words = pdf.GetPage(1).GetWords().ToList();
        var street = words.First(word => word.Text == "Main");
        var city = words.First(word => word.Text == "Ghent");
        await Assert.That(city.BoundingBox.Bottom < street.BoundingBox.Bottom - 5).IsTrue().Because("the city is on the line below the street");
    }

    [Test]
    public async Task Parse_ParagraphDirectiveWithoutText_FailsAtItsLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n:::paragraph border=true\n:::\n"));

        await Assert.That(exception.Message).Contains("needs text");
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Render_MissingImage_FailsNamingPathLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"{{ logo }}\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([]) });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { logo = "images/logo.png" }, new RenderSettings { RecordId = "INV-7" }));

        await Assert.That(exception.Message).Contains("images/logo.png");
        await Assert.That(exception.Message).Contains("was not found");
        await Assert.That(exception.Message).Contains("'doc.md' at line 3");
        await Assert.That(exception.Message).Contains("record 'INV-7'");
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Parse_MissingFontFile_FailsNamingTheFontAndLine()
    {
        const string template = """
            ---
            fonts:
              Brand:
                regular: fonts/brand.ttf
            theme:
              fontName: Brand
            ---

            Hello
            """;

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template, new TemplateOptions { Name = "doc.md", Assets = InMemoryAssetProvider.Empty }));

        var error = await Assert.That(exception.Errors).HasSingleItem();
        await Assert.That(error).Contains("fonts.Brand.regular 'fonts/brand.ttf' was not found");
        await Assert.That(error).Contains("'doc.md' at line 4");
        await Assert.That(exception.Line).IsEqualTo(4);
    }

    [Test]
    public async Task Render_CharacterOutsideTheBmp_RendersAndExtracts()
    {
        var font = new SyntheticTrueTypeFont();
        foreach (var codePoint in " /0123456789AB".Select(character => (int)character).Append(0x1D400))
        {
            font.Map(codePoint);
        }

        var template = DocumentTemplate.Parse(
            """
            ---
            fonts:
              Math:
                regular: math.ttf
            theme:
              fontName: Math
            ---

            A {{ symbol }} B
            """,
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("math.ttf", font.Build())]) });

        var bytes = template.Render(new { Symbol = "\U0001D400" });

        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Text).Contains("A \U0001D400 B", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_SoftHyphens_AreHiddenInsideALineAndAHyphenAtABreak()
    {
        // Helvetica at 10 pt: the paragraph's last word only fits on the first line up to its soft hyphen.
        var filler = string.Join(' ', Enumerable.Repeat("wwwww", 12));
        var template = DocumentTemplate.Parse($"Hy\u00ADphen\n\n{filler} sep\u00ADaration\n", new TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { }));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToList();

        await Assert.That(words).Contains("Hyphen");
        await Assert.That(words).Contains("sep-");
        await Assert.That(words).Contains("aration");
        await Assert.That(words).DoesNotContain(word => word.Contains('\u00AD', StringComparison.Ordinal));
    }

    [Test]
    [Arguments(0x0002, "doesn't permit embedding (OS/2 fsType 0x0002, restricted licence)")]
    [Arguments(0x0200, "permits embedding only bitmaps (OS/2 fsType 0x0200)")]
    [Arguments(0x0208, "permits embedding only bitmaps (OS/2 fsType 0x0208)")]
    public async Task Parse_FontWhoseLicenceForbidsEmbedding_FailsNamingTheFont(int fsType, string expected)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => LatoTemplate(LatoWithFsType((ushort)fsType)));

        await Assert.That(exception.TemplateName).IsEqualTo("doc.md");
        await Assert.That(exception.Line).IsEqualTo(4);
        await Assert.That(exception.Errors).Contains(error => error.StartsWith("fonts.Lato.regular 'Lato-Regular.ttf' " + expected, StringComparison.Ordinal));
    }

    [Test]
    [Arguments(0x0000)]
    [Arguments(0x0004)]
    [Arguments(0x0008)]
    [Arguments(0x0006)] // restricted plus preview & print (an old font): the least restrictive bit applies
    public async Task Parse_FontWhoseLicenceAllowsEmbedding_IsAccepted(int fsType)
    {
        var template = LatoTemplate(LatoWithFsType((ushort)fsType));

        using var pdf = PdfDocument.Open(template.Render(new { }));
        await Assert.That(pdf.GetPage(1).Text).Contains("Embedded", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_FontThatForbidsSubsetting_EmbedsTheWholeFont()
    {
        var lato = LatoWithFsType(0x0100);

        var bytes = LatoTemplate(lato).Render(new { });

        var text = System.Text.Encoding.Latin1.GetString(bytes);
        await Assert.That(text).Contains($"/Length1 {lato.Length}", StringComparison.Ordinal);
        await Assert.That(text).Contains("/BaseFont /Lato-Regular", StringComparison.Ordinal);
        await Assert.That(text).DoesNotMatch(@"/BaseFont /[A-Z]{6}\+");
        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Text).Contains("Embedded", StringComparison.Ordinal);
        await Assert.That(LatoTemplate(lato).Render(new { })).IsEquivalentTo(bytes, CollectionOrdering.Matching);
    }

    // Lato-Regular with its OS/2 fsType patched (the table checksum isn't checked by readers that matter here).
    private static byte[] LatoWithFsType(ushort fsType)
    {
        var lato = TrueTypeFileTests.Lato();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(lato.AsSpan(SyntheticTrueTypeFont.TableOffset(lato, "OS/2") + 8), fsType);
        return lato;
    }

    private static DocumentTemplate LatoTemplate(byte[] lato)
    {
        return DocumentTemplate.Parse(
            """
            ---
            fonts:
              Lato:
                regular: Lato-Regular.ttf
            theme:
              fontName: Lato
            ---

            Embedded
            """,
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("Lato-Regular.ttf", lato)]) });
    }

    [Test]
    public async Task Render_FontDamagedWhereOnlyEmbeddingReadsIt_FailsAsATemplateErrorNamingTheFont()
    {
        // The composite glyph for 'X' refers to a glyph the font doesn't have: metrics are fine, subsetting is not.
        var font = new SyntheticTrueTypeFont();
        foreach (var character in " /0123456789")
        {
            font.Map(character);
        }

        font.MapComposite('X', 999);
        var template = DocumentTemplate.Parse(
            """
            ---
            fonts:
              Brand:
                regular: brand.ttf
            theme:
              fontName: Brand
            ---

            X
            """,
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("brand.ttf", font.Build())]) });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.TemplateName).IsEqualTo("doc.md");
        await Assert.That(exception.Message).Contains("Font Brand (brand.ttf) is not a readable TrueType font", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("refers to glyph 999", StringComparison.Ordinal);
        await Assert.That(exception.Message).DoesNotContain("Rendering failed", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_LayoutError_FailsNamingTemplateLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "---\nstyles:\n  table:\n    body: { fontSize: 2000 }\n---\nIntro\n\n:::table rowsFrom=rows\n| A |\n|---|\n| {{ text }} |\n:::\n",
            new TemplateOptions { Name = "doc.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { rows = new[] { new { text = "x" } } }));

        await Assert.That(exception.Message).Contains("does not fit");
        await Assert.That(exception.Message).Contains("'doc.md' at line 8");
        await Assert.That(exception.Message).Contains("record 1");
    }

    [Test]
    public async Task Render_RecordPrefixInATableCell_ReadsTheRecordNotTheRow()
    {
        var template = DocumentTemplate.Parse(
            ":::table rowsFrom=items\n| Row | Record |\n|---|---|\n| row={{ total }} | record={{ record.total }} |\n:::\n");

        var text = PdfText(template.Render(new { total = 99, items = new[] { new { total = 1 } } }));

        await Assert.That(text).Contains("row=1");
        await Assert.That(text).Contains("record=99");
    }

    [Test]
    public async Task Render_RecordThatIsNotAnObject_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new[] { 1, 2 }, new RenderSettings { RecordId = "INV-7" }));

        await Assert.That(exception.Message).Contains("must be a JSON object");
        await Assert.That(exception.Message).Contains("'doc.md'");
        await Assert.That(exception.TemplateName).IsEqualTo("doc.md");
        await Assert.That(exception.Record).IsEqualTo("'INV-7'");
    }

    [Test]
    public async Task Validate_RecordThatIsNotAnObject_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { }, 5]);

        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("record 2", StringComparison.OrdinalIgnoreCase);
        await Assert.That(error).Contains("must be a JSON object");
    }

    [Test]
    public async Task Validate_NullRecord_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Total: {{ total }}", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { other = 1 }, null!]);

        await Assert.That(result.Errors.Count).IsEqualTo(2);
        await Assert.That(result.Errors[0]).Contains("record 1", StringComparison.OrdinalIgnoreCase);
        await Assert.That(result.Errors[1]).Contains("Record 2");
        await Assert.That(result.Errors[1]).Contains("is null");
    }

    [Test]
    [Arguments("")]
    [Arguments("  \n\n ")]
    public async Task Parse_EmptyTemplate_FailsNamingTheTemplate(string markdown)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "doc.md" }));

        await Assert.That(exception.Message).Contains("empty");
        await Assert.That(exception.TemplateName).IsEqualTo("doc.md");
        await Assert.That(exception.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Render_RecordThatCantBeSerialised_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });
        var cyclic = new CyclicRecord();
        cyclic.Self = cyclic;

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(cyclic));

        await Assert.That(exception.Message).Contains("can't be serialised");
        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.InnerException).IsTypeOf<JsonException>();
    }

    [Test]
    public async Task Validate_RecordThatCantBeSerialised_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { }, new { pointer = typeof(string) }]);

        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("record 2", StringComparison.OrdinalIgnoreCase);
        await Assert.That(error).Contains("can't be serialised");
    }

    [Test]
    public async Task Render_AssetProviderThrowingWhileValidatingImages_FailsNamingLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"logo.png\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 1) });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.InnerException).IsTypeOf<UnauthorizedAccessException>();
    }

    [Test]
    public async Task Parse_AssetProviderThrowingForAFont_FailsNamingTheFontAndLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nfonts:\n  Brand:\n    regular: fonts/brand.ttf\n---\n\nHello",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 1) }));

        await Assert.That(exception.Message).Contains("fonts.Brand.regular 'fonts/brand.ttf' can't be read");
        await Assert.That(exception.Line).IsEqualTo(4);
    }

    [Test]
    public async Task Render_UnexpectedRendererException_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"{{ logo }}\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 2) });

        // A run doesn't keep an image from the record, so drawing opens it a second time.
        var record = new RecordReference(0, null);
        var bound = template.Bind(JsonSerializer.SerializeToElement(new { logo = "logo.png" }), record, culture: null, PdfConformance.None, images: template.StartRun());
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            template.RenderBound(bound, RenderSettings.Default, PdfArchiveOptions.None, record, CancellationToken.None));

        await Assert.That(exception.TemplateName).IsEqualTo("doc.md");
        await Assert.That(exception.Record).IsEqualTo("1");
        await Assert.That(exception.Message).Contains("'doc.md'");
        await Assert.That(exception.InnerException).IsTypeOf<UnauthorizedAccessException>();
    }

    [Test]
    public async Task Validate_SampleRecords_ReportsEveryFailingRecord()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { total = 1 }, new { other = 2 }, new { total = "abc" }]);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors.Count).IsEqualTo(2);
        await Assert.That(result.Errors[0]).Contains("record 2");
        await Assert.That(result.Errors[1]).Contains("record 3");
        await Assert.That(template.Validate([new { total = 1 }]).IsValid).IsTrue();
        await Assert.That(template.Validate().IsValid).IsTrue();
    }

    [Test]
    public async Task Load_ReadsTheFile_AndResolvesAssetsInItsDirectory()
    {
        using var scope = new TempDirectory();
        File.WriteAllBytes(Path.Combine(scope.Path, "logo.png"), TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var path = Path.Combine(scope.Path, "letter.md");
        File.WriteAllText(path, ":::image path=\"logo.png\" width=2\n:::\n\nHello {{ name }}\n");

        var template = DocumentTemplate.Load(path);

        await Assert.That(template.Name).IsEqualTo("letter.md");
        using var pdf = PdfDocument.Open(template.Render(new { name = "Alice" }));
        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
        await Assert.That(pdf.GetPage(1).Text).Contains("Hello Alice");
    }

    [Test]
    public async Task LoadAsync_ReadsTheFile()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "letter.md");
        await File.WriteAllTextAsync(path, "Hello {{ name }}\n", TestContext.Current!.Execution.CancellationToken);

        var template = await DocumentTemplate.LoadAsync(path, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(PdfText(template.Render(new { name = "Bob" }))).Contains("Hello Bob");
    }

    [Test]
    public async Task Load_ImageOutsideTheTemplateDirectory_IsNotRead()
    {
        using var scope = new TempDirectory();
        var templates = Directory.CreateDirectory(Path.Combine(scope.Path, "templates")).FullName;
        File.WriteAllBytes(Path.Combine(scope.Path, "secret.png"), TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var path = Path.Combine(templates, "letter.md");
        File.WriteAllText(path, ":::image path=\"{{ image }}\" width=2\n:::\n");

        var template = DocumentTemplate.Load(path);

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { image = "../secret.png" }));
        await Assert.That(exception.Message).Contains("../secret.png");
    }

    [Test]
    public async Task FromResource_ReadsTheTemplateAndItsFontsFromTheAssembly()
    {
        var template = DocumentTemplate.FromResource(typeof(DocumentTemplateTests).Assembly, "EmbeddedQuote.md");

        await Assert.That(template.Name).IsEqualTo("EmbeddedQuote.md");
        await Assert.That(template.Assets).IsTypeOf<EmbeddedResourceAssetProvider>();
        var bytes = template.Render(new { number = "Q-42", total = 1234.5m });

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        await Assert.That(page.Text).Contains("Quote Q-42");
        await Assert.That(page.Text).Contains("€ 1.234,50");
        foreach (var letter in page.Letters)
        {
            await Assert.That(letter.FontName).Contains("Lato", StringComparison.Ordinal);
        }
        await Assert.That(bytes.AsSpan().IndexOf("/FontFile2"u8) >= 0).IsTrue().Because("The TrueType font is not embedded.");
    }

    [Test]
    public void FromResource_UnknownName_Fails()
    {
        Assert.ThrowsExactly<FileNotFoundException>(() => DocumentTemplate.FromResource(typeof(DocumentTemplateTests).Assembly, "Missing.md"));
    }

    [Test]
    public async Task Culture_DefaultsToInvariant_AndFollowsTheFrontMatter()
    {
        await Assert.That(DocumentTemplate.Parse("Hello").Culture).IsSameReferenceAs(CultureInfo.InvariantCulture);
        await Assert.That(DocumentTemplate.Parse("---\nculture: nl-BE\n---\n\nHello").Culture.Name).IsEqualTo("nl-BE");
    }

    private static JsonElement Quote(string number, string customer)
    {
        return JsonSerializer.SerializeToElement(new
        {
            number,
            customer = new { name = customer },
            lines = new[] { new { description = "Widget", price = 12.5m } }
        });
    }

    internal static string PdfText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join("\n", document.GetPages().Select(page => page.Text));
    }

    private sealed class CyclicRecord
    {
        public CyclicRecord? Self { get; set; }
    }

    /// <summary>A PNG asset whose <paramref name="failingOpen"/>-th open throws, as a denied file would.</summary>
    private sealed class ThrowingAssetProvider(int failingOpen) : IAssetProvider
    {
        private static readonly byte[] Png = TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30);
        private int _opens;

        public bool TryOpen(string path, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Stream? stream)
        {
            if (Interlocked.Increment(ref _opens) == failingOpen)
            {
                throw new UnauthorizedAccessException($"Access to '{path}' is denied.");
            }

            stream = new MemoryStream(Png, writable: false);
            return true;
        }
    }

    private sealed record QuoteRecord(string Number, CustomerRecord Customer, IReadOnlyList<LineRecord> Lines);

    private sealed record CustomerRecord(string Name);

    private sealed record LineRecord(string Description, decimal Price);
}
