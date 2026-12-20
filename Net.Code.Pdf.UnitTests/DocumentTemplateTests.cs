using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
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

    [Fact]
    public void Parse_RendersAnyNumberOfRecords()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate, new TemplateOptions { Name = "quote.md" });

        var first = PdfText(template.Render(Quote("Q-1", "Alice")));
        var second = PdfText(template.Render(Quote("Q-2", "Bob")));

        Assert.Contains("Quote Q-1", first);
        Assert.Contains("Customer: Alice", first);
        Assert.Contains("Quote Q-2", second);
        Assert.Contains("Customer: Bob", second);
        Assert.Equal("quote.md", template.Name);
    }

    [Fact]
    public void Render_PlainObject_UsesCamelCaseNames()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);

        var record = new QuoteRecord("Q-1", new CustomerRecord("Alice"), [new LineRecord("Widget", 12.5m)]);
        var text = PdfText(template.Render(record));

        Assert.Contains("Quote Q-1", text);
        Assert.Contains("Widget", text);
        Assert.Contains("12.50", text);
    }

    [Fact]
    public void Render_PascalCaseJson_StillBindsCaseInsensitively()
    {
        var template = DocumentTemplate.Parse("Number: {{ number }}");
        using var json = JsonDocument.Parse("""{ "Number": "Q-9" }""");

        Assert.Contains("Number: Q-9", PdfText(template.Render(json.RootElement)));
    }

    [Fact]
    public void Render_ToBytes_GivesAValidPdfWithoutWritingFiles()
    {
        using var scope = new TempDirectory();
        var template = DocumentTemplate.Parse(QuoteTemplate);

        var bytes = template.Render(Quote("Q-1", "Alice"));

        Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
        using var pdf = PdfDocument.Open(bytes);
        Assert.Equal(1, pdf.NumberOfPages);
        Assert.Equal("Quote Q-1", pdf.Information.Title);
        Assert.Empty(Directory.GetFileSystemEntries(scope.Path));
    }

    [Fact]
    public void Render_SameRecordTwice_GivesIdenticalBytes()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);

        Assert.Equal(template.Render(Quote("Q-1", "Alice")), template.Render(Quote("Q-1", "Alice")));
    }

    [Fact]
    public void Render_WithCreationDate_WritesThatDate()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        var settings = new RenderSettings { CreationDate = new DateTimeOffset(2026, 3, 31, 12, 0, 0, TimeSpan.Zero) };

        using var pdf = PdfDocument.Open(template.Render(Quote("Q-1", "Alice"), settings));

        Assert.Equal("D:20260331120000Z", pdf.Information.CreationDate);
    }

    [Fact]
    public async Task RenderAsync_WritesToTheCallersStream_AndLeavesItOpen()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        using var stream = new MemoryStream();

        await template.RenderAsync(Quote("Q-1", "Alice"), stream, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(stream.CanWrite);
        Assert.Contains("Quote Q-1", PdfText(stream.ToArray()));
    }

    [Fact]
    public async Task RenderAsync_Cancelled_ThrowsAndLeavesTheStreamOpenAndEmpty()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => template.RenderAsync(Quote("Q-1", "Alice"), stream, cancellationToken: cancellation.Token));

        Assert.True(stream.CanWrite);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Render_FiftyRecordsInParallel_EachPdfHasOnlyItsOwnValues()
    {
        var template = DocumentTemplate.Parse(QuoteTemplate);
        var results = new byte[50][];

        Parallel.For(0, results.Length, index => results[index] = template.Render(Quote($"Q-{index:00}", $"Customer{index:00}")));

        for (var index = 0; index < results.Length; index++)
        {
            var text = PdfText(results[index]);
            Assert.Contains($"Quote Q-{index:00}", text);
            Assert.Contains($"Customer: Customer{index:00}", text);
            var other = (index + 1) % results.Length;
            Assert.DoesNotContain($"Customer{other:00}", text);
        }
    }

    [Fact]
    public void Parse_UnsupportedDirective_FailsNamingTemplateAndLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\n:::chart\n:::\n", new TemplateOptions { Name = "quote.md" }));

        Assert.Contains("'quote.md'", exception.Message);
        Assert.Contains("line 3", exception.Message);
        Assert.Contains("chart", exception.Message);
        Assert.Equal("quote.md", exception.TemplateName);
        Assert.Equal(3, exception.Line);
        Assert.Null(exception.Record);
    }

    [Fact]
    public void Render_MissingField_FailsNamingTemplateLineAndField()
    {
        var template = DocumentTemplate.Parse("Intro\n\nTotal: {{ totals.grand }}\n", new TemplateOptions { Name = "quote.md" });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { number = "Q-1" }));

        Assert.Contains("'quote.md'", exception.Message);
        Assert.Contains("line 3", exception.Message);
        Assert.Contains("totals.grand", exception.Message);
        Assert.Contains("record 1", exception.Message);
        Assert.Equal(3, exception.Line);
        Assert.Equal("1", exception.Record);
    }

    [Fact]
    public void Render_WithRecordId_NamesTheRecordById()
    {
        var template = DocumentTemplate.Parse("Total: {{ total }}", new TemplateOptions { Name = "quote.md" });

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { number = "Q-1" }, new RenderSettings { RecordId = "Q-1" }));

        Assert.Contains("record 'Q-1'", exception.Message);
        Assert.Equal("'Q-1'", exception.Record);
    }

    [Fact]
    public void Render_InvalidBoundDocument_FailsNamingTemplateLineAndRecord()
    {
        // The image path is bound from data, so it is validated per record.
        var parsed = DocumentTemplate.Parse("Intro\n\n:::image path=\"{{ logo }}\" width=2\n:::\n", new TemplateOptions { Name = "doc.md" });
        var exception = Assert.Throws<DocumentTemplateException>(() => parsed.Render(new { logo = " " }));

        Assert.Contains("'doc.md' at line 3", exception.Message);
        Assert.Contains("record 1", exception.Message);
        Assert.Contains("imagePath is required", exception.Message);
    }

    [Theory]
    [InlineData("Intro\n\nDear {{ customer name }},", 3, "{{ customer name }}")]
    [InlineData("Intro\n\nTotal: {{ total | number:2 }", 3, "{{ total | number:2 }")]
    [InlineData("Intro\n\n# Ratio {{ a/b }}", 3, "{{ a/b }}")]
    [InlineData("Intro\n\nTotal: total }} EUR", 3, "total }}")]
    [InlineData("Intro\n\n:::table rowsFrom=rows\n| A |\n|---|\n| {{ a b }} |\n:::\n", 6, "{{ a b }}")]
    [InlineData("---\ndocumentTitle: \"Quote {{ number\"\n---\n\nHello", 2, "{{ number")]
    public void Parse_MalformedPlaceholder_FailsNamingLineAndFragment(string markdown, int line, string fragment)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("Malformed placeholder", exception.Message);
        Assert.Contains($"'{fragment}'", exception.Message);
        Assert.Equal(line, exception.Line);
    }

    [Fact]
    public void Parse_QuotedFilterArgumentWithBraces_IsNotMalformed()
    {
        var template = DocumentTemplate.Parse("Ref: {{ reference | default:\"}}\" }} and {single} braces");

        Assert.Contains("Ref: }} and {single} braces", PdfText(template.Render(new { })));
    }

    [Fact]
    public void Parse_IfBlocksNestedSixtyFourDeep_Render()
    {
        var template = DocumentTemplate.Parse(NestedIfs(64));

        Assert.Contains("deepest", PdfText(template.Render(new { show = true })));
    }

    [Fact]
    public void Parse_IfBlocksNestedSixtyFiveDeep_FailNamingTheLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse(NestedIfs(65), new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("nested more than 64", exception.Message);
        Assert.Equal(66, exception.Line);
    }

    [Fact]
    public void Parse_IfBlocksNestedThousandsDeep_FailWithoutOverflowingTheStack()
    {
        Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(NestedIfs(100_000)));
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

    [Fact]
    public void Parse_PlaceholderInADirectiveOption_Fails()
    {
        Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\n:::paragraph fontSize={{ size }}\ntext\n:::\n"));
    }

    [Fact]
    public void Render_ParagraphDirectiveWithOnlyAnEmptyValue_DrawsNothing()
    {
        var template = DocumentTemplate.Parse("Intro\n\n:::paragraph\n{{ note }}\n:::\n\nOutro\n");

        using var pdf = PdfDocument.Open(template.Render(new { note = "" }));

        Assert.StartsWith("IntroOutro", string.Concat(pdf.GetPage(1).Text.Where(c => !char.IsWhiteSpace(c))), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_BreakTagInATableCell_SetsTheCellOnTwoLines()
    {
        var template = DocumentTemplate.Parse("| Address |\n|---|\n| {{ street }}<br>{{ city }} |\n");

        using var pdf = PdfDocument.Open(template.Render(new { street = "Main Street 1", city = "Ghent" }));

        var words = pdf.GetPage(1).GetWords().ToList();
        var street = words.First(word => word.Text == "Main");
        var city = words.First(word => word.Text == "Ghent");
        Assert.True(city.BoundingBox.Bottom < street.BoundingBox.Bottom - 5, "the city is on the line below the street");
    }

    [Fact]
    public void Parse_ParagraphDirectiveWithoutText_FailsAtItsLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\n:::paragraph border=true\n:::\n"));

        Assert.Contains("needs text", exception.Message);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Render_MissingImage_FailsNamingPathLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"{{ logo }}\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([]) });

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { logo = "images/logo.png" }, new RenderSettings { RecordId = "INV-7" }));

        Assert.Contains("images/logo.png", exception.Message);
        Assert.Contains("was not found", exception.Message);
        Assert.Contains("'doc.md' at line 3", exception.Message);
        Assert.Contains("record 'INV-7'", exception.Message);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Parse_MissingFontFile_FailsNamingTheFontAndLine()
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

        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse(template, new TemplateOptions { Name = "doc.md", Assets = InMemoryAssetProvider.Empty }));

        var error = Assert.Single(exception.Errors);
        Assert.Contains("fonts.Brand.regular 'fonts/brand.ttf' was not found", error);
        Assert.Contains("'doc.md' at line 4", error);
        Assert.Equal(4, exception.Line);
    }

    [Fact]
    public void Render_CharacterOutsideTheBmp_RendersAndExtracts()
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
        Assert.Contains("A \U0001D400 B", pdf.GetPage(1).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_SoftHyphens_AreHiddenInsideALineAndAHyphenAtABreak()
    {
        // Helvetica at 10 pt: the paragraph's last word only fits on the first line up to its soft hyphen.
        var filler = string.Join(' ', Enumerable.Repeat("wwwww", 12));
        var template = DocumentTemplate.Parse($"Hy\u00ADphen\n\n{filler} sep\u00ADaration\n", new TemplateOptions { Name = "doc.md" });

        using var pdf = PdfDocument.Open(template.Render(new { }));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToList();

        Assert.Contains("Hyphen", words);
        Assert.Contains("sep-", words);
        Assert.Contains("aration", words);
        Assert.DoesNotContain(words, word => word.Contains('\u00AD', StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0x0002, "doesn't permit embedding (OS/2 fsType 0x0002, restricted licence)")]
    [InlineData(0x0200, "permits embedding only bitmaps (OS/2 fsType 0x0200)")]
    [InlineData(0x0208, "permits embedding only bitmaps (OS/2 fsType 0x0208)")]
    public void Parse_FontWhoseLicenceForbidsEmbedding_FailsNamingTheFont(int fsType, string expected)
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => LatoTemplate(LatoWithFsType((ushort)fsType)));

        Assert.Equal("doc.md", exception.TemplateName);
        Assert.Equal(4, exception.Line);
        Assert.Contains(exception.Errors, error => error.StartsWith("fonts.Lato.regular 'Lato-Regular.ttf' " + expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0004)]
    [InlineData(0x0008)]
    [InlineData(0x0006)] // restricted plus preview & print (an old font): the least restrictive bit applies
    public void Parse_FontWhoseLicenceAllowsEmbedding_IsAccepted(int fsType)
    {
        var template = LatoTemplate(LatoWithFsType((ushort)fsType));

        using var pdf = PdfDocument.Open(template.Render(new { }));
        Assert.Contains("Embedded", pdf.GetPage(1).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_FontThatForbidsSubsetting_EmbedsTheWholeFont()
    {
        var lato = LatoWithFsType(0x0100);

        var bytes = LatoTemplate(lato).Render(new { });

        var text = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains($"/Length1 {lato.Length}", text, StringComparison.Ordinal);
        Assert.Contains("/BaseFont /Lato-Regular", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"/BaseFont /[A-Z]{6}\+", text);
        using var pdf = PdfDocument.Open(bytes);
        Assert.Contains("Embedded", pdf.GetPage(1).Text, StringComparison.Ordinal);
        Assert.Equal(bytes, LatoTemplate(lato).Render(new { }));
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

    [Fact]
    public void Render_FontDamagedWhereOnlyEmbeddingReadsIt_FailsAsATemplateErrorNamingTheFont()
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

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { }));

        Assert.Equal("doc.md", exception.TemplateName);
        Assert.Contains("Font Brand (brand.ttf) is not a readable TrueType font", exception.Message, StringComparison.Ordinal);
        Assert.Contains("refers to glyph 999", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Rendering failed", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_LayoutError_FailsNamingTemplateLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::table rowsFrom=rows\n| A |\n|---|\n| {{ text }} |\n:::\n",
            new TemplateOptions { Name = "doc.md" });
        var text = string.Join(' ', Enumerable.Repeat("abcdefghij", 8000));

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { rows = new[] { new { text } } }));

        Assert.Contains("does not fit", exception.Message);
        Assert.Contains("'doc.md' at line 3", exception.Message);
        Assert.Contains("record 1", exception.Message);
    }

    [Fact]
    public void Render_RecordPrefixInATableCell_ReadsTheRecordNotTheRow()
    {
        var template = DocumentTemplate.Parse(
            ":::table rowsFrom=items\n| Row | Record |\n|---|---|\n| row={{ total }} | record={{ record.total }} |\n:::\n");

        var text = PdfText(template.Render(new { total = 99, items = new[] { new { total = 1 } } }));

        Assert.Contains("row=1", text);
        Assert.Contains("record=99", text);
    }

    [Fact]
    public void Render_RecordThatIsNotAnObject_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new[] { 1, 2 }, new RenderSettings { RecordId = "INV-7" }));

        Assert.Contains("must be a JSON object", exception.Message);
        Assert.Contains("'doc.md'", exception.Message);
        Assert.Equal("doc.md", exception.TemplateName);
        Assert.Equal("'INV-7'", exception.Record);
    }

    [Fact]
    public void Validate_RecordThatIsNotAnObject_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { }, 5]);

        var error = Assert.Single(result.Errors);
        Assert.Contains("record 2", error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("must be a JSON object", error);
    }

    [Fact]
    public void Validate_NullRecord_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Total: {{ total }}", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { other = 1 }, null!]);

        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("record 1", result.Errors[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Record 2", result.Errors[1]);
        Assert.Contains("is null", result.Errors[1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\n ")]
    public void Parse_EmptyTemplate_FailsNamingTheTemplate(string markdown)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "doc.md" }));

        Assert.Contains("empty", exception.Message);
        Assert.Equal("doc.md", exception.TemplateName);
        Assert.Equal(1, exception.Line);
    }

    [Fact]
    public void Render_RecordThatCantBeSerialised_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });
        var cyclic = new CyclicRecord();
        cyclic.Self = cyclic;

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(cyclic));

        Assert.Contains("can't be serialised", exception.Message);
        Assert.Equal("1", exception.Record);
        Assert.IsType<JsonException>(exception.InnerException);
    }

    [Fact]
    public void Validate_RecordThatCantBeSerialised_IsReportedForThatRecord()
    {
        var template = DocumentTemplate.Parse("Hello", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { }, new { pointer = typeof(string) }]);

        var error = Assert.Single(result.Errors);
        Assert.Contains("record 2", error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("can't be serialised", error);
    }

    [Fact]
    public void Render_AssetProviderThrowingWhileValidatingImages_FailsNamingLineAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"logo.png\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 1) });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { }));

        Assert.Equal(3, exception.Line);
        Assert.Equal("1", exception.Record);
        Assert.IsType<UnauthorizedAccessException>(exception.InnerException);
    }

    [Fact]
    public void Parse_AssetProviderThrowingForAFont_FailsNamingTheFontAndLine()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nfonts:\n  Brand:\n    regular: fonts/brand.ttf\n---\n\nHello",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 1) }));

        Assert.Contains("fonts.Brand.regular 'fonts/brand.ttf' can't be read", exception.Message);
        Assert.Equal(4, exception.Line);
    }

    [Fact]
    public void Render_UnexpectedRendererException_FailsNamingTemplateAndRecord()
    {
        var template = DocumentTemplate.Parse(
            "Intro\n\n:::image path=\"logo.png\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new ThrowingAssetProvider(failingOpen: 2) });

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { }));

        Assert.Equal("doc.md", exception.TemplateName);
        Assert.Equal("1", exception.Record);
        Assert.Contains("'doc.md'", exception.Message);
        Assert.IsType<UnauthorizedAccessException>(exception.InnerException);
    }

    [Fact]
    public void Validate_SampleRecords_ReportsEveryFailingRecord()
    {
        var template = DocumentTemplate.Parse("Total: {{ total | number:2 }}", new TemplateOptions { Name = "doc.md" });

        var result = template.Validate([new { total = 1 }, new { other = 2 }, new { total = "abc" }]);

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("record 2", result.Errors[0]);
        Assert.Contains("record 3", result.Errors[1]);
        Assert.True(template.Validate([new { total = 1 }]).IsValid);
        Assert.True(template.Validate().IsValid);
    }

    [Fact]
    public void Load_ReadsTheFile_AndResolvesAssetsInItsDirectory()
    {
        using var scope = new TempDirectory();
        File.WriteAllBytes(Path.Combine(scope.Path, "logo.png"), TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var path = Path.Combine(scope.Path, "letter.md");
        File.WriteAllText(path, ":::image path=\"logo.png\" width=2\n:::\n\nHello {{ name }}\n");

        var template = DocumentTemplate.Load(path);

        Assert.Equal("letter.md", template.Name);
        using var pdf = PdfDocument.Open(template.Render(new { name = "Alice" }));
        Assert.Single(pdf.GetPage(1).GetImages());
        Assert.Contains("Hello Alice", pdf.GetPage(1).Text);
    }

    [Fact]
    public async Task LoadAsync_ReadsTheFile()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "letter.md");
        await File.WriteAllTextAsync(path, "Hello {{ name }}\n", TestContext.Current.CancellationToken);

        var template = await DocumentTemplate.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Hello Bob", PdfText(template.Render(new { name = "Bob" })));
    }

    [Fact]
    public void Load_ImageOutsideTheTemplateDirectory_IsNotRead()
    {
        using var scope = new TempDirectory();
        var templates = Directory.CreateDirectory(Path.Combine(scope.Path, "templates")).FullName;
        File.WriteAllBytes(Path.Combine(scope.Path, "secret.png"), TestPng.Build(4, 4, 8, 0, (x, y) => x * 60));
        var path = Path.Combine(templates, "letter.md");
        File.WriteAllText(path, ":::image path=\"{{ image }}\" width=2\n:::\n");

        var template = DocumentTemplate.Load(path);

        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { image = "../secret.png" }));
        Assert.Contains("../secret.png", exception.Message);
    }

    [Fact]
    public void FromResource_ReadsTheTemplateAndItsFontsFromTheAssembly()
    {
        var template = DocumentTemplate.FromResource(typeof(DocumentTemplateTests).Assembly, "EmbeddedQuote.md");

        Assert.Equal("EmbeddedQuote.md", template.Name);
        Assert.IsType<EmbeddedResourceAssetProvider>(template.Assets);
        var bytes = template.Render(new { number = "Q-42", total = 1234.5m });

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.Contains("Quote Q-42", page.Text);
        Assert.Contains("€ 1.234,50", page.Text);
        Assert.All(page.Letters, letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
        Assert.True(bytes.AsSpan().IndexOf("/FontFile2"u8) >= 0, "The TrueType font is not embedded.");
    }

    [Fact]
    public void FromResource_UnknownName_Fails()
    {
        Assert.Throws<FileNotFoundException>(
            () => DocumentTemplate.FromResource(typeof(DocumentTemplateTests).Assembly, "Missing.md"));
    }

    [Fact]
    public void Culture_DefaultsToInvariant_AndFollowsTheFrontMatter()
    {
        Assert.Same(CultureInfo.InvariantCulture, DocumentTemplate.Parse("Hello").Culture);
        Assert.Equal("nl-BE", DocumentTemplate.Parse("---\nculture: nl-BE\n---\n\nHello").Culture.Name);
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
