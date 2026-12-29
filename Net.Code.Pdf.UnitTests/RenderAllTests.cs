using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

public sealed class RenderAllTests
{
    private const string Letter = ":::image path=\"logo.png\" width=2\n:::\n\n:::image path=\"{{ photo }}\" width=2\n:::\n\nDear {{ name }},\n";

    private static readonly Person[] People = [new("Alice", "a.png"), new("Bob", "b.png"), new("Carol", "a.png")];

    [Test]
    public async Task EachPdfIsTheSameAsAlone_AndTheLogoIsReadOnce()
    {
        var assets = new RecordingProvider();
        var template = Parse(Letter, assets);

        var run = template.RenderAll(People).Select(document => document.Pdf).ToArray();

        // The logo once, a photo once for each document that has it.
        await Assert.That(assets.Opened).IsEquivalentTo(["logo.png", "a.png", "b.png", "a.png"]);
        await Assert.That(run.Length).IsEqualTo(3);
        for (var i = 0; i < run.Length; i++)
        {
            await Assert.That(run[i].AsSpan().SequenceEqual(template.Render(People[i]))).IsTrue().Because($"record {i + 1} must render as it does alone");
        }
    }

    [Test]
    public async Task NextRun_HasTheNewLogo()
    {
        var assets = new RecordingProvider();
        var documents = Parse(Letter, assets).RenderAll(People);
        var before = documents.First().Pdf;

        assets.Shade = 10;
        var after = documents.First().Pdf;

        await Assert.That(after.AsSpan().SequenceEqual(before)).IsFalse();
    }

    [Test]
    public async Task RecordsAreRenderedOnlyWhenAskedFor()
    {
        var asked = 0;
        IEnumerable<Person> Records()
        {
            foreach (var person in People)
            {
                asked++;
                yield return person;
            }
        }

        var documents = Parse("Dear {{ name }}", new RecordingProvider()).RenderAll(Records());
        await Assert.That(asked).IsEqualTo(0);

        var two = documents.Take(2).ToArray();

        await Assert.That(two.Length).IsEqualTo(2);
        await Assert.That(asked).IsEqualTo(2);
    }

    [Test]
    public async Task SettingsAreThoseOfTheRecord()
    {
        var template = Parse("Dear {{ name }}", new RecordingProvider());
        static RenderSettings Settings(Person person) => new()
        {
            RecordId = person.Name,
            IncludeLayoutReport = true,
            Attachments = [new PdfAttachment($"{person.Name}.txt", System.Text.Encoding.UTF8.GetBytes(person.Name), "text/plain")]
        };

        var documents = template.RenderAll(People, Settings).ToArray();

        await Assert.That(documents.Select(document => document.LayoutReport!.Record!)).IsEquivalentTo(["Alice", "Bob", "Carol"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        for (var i = 0; i < documents.Length; i++)
        {
            await Assert.That(documents[i].Pdf.AsSpan().SequenceEqual(template.Render(People[i], Settings(People[i])))).IsTrue();
        }
    }

    [Test]
    [Arguments(false, "2")]
    [Arguments(true, "'second'")]
    public async Task FailingRecord_EndsTheRunAndIsNamed(bool named, string expected)
    {
        using var json = JsonDocument.Parse("""[{ "name": "Alice" }, { }, { "name": "Carol" }]""");
        var ids = new Queue<string>(["first", "second", "third"]);
        var done = 0;

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() =>
        {
            foreach (var document in Parse("Dear {{ name }}", new RecordingProvider())
                .RenderAll(json.RootElement.EnumerateArray(), named ? _ => new RenderSettings { RecordId = ids.Dequeue() } : null))
            {
                done++;
            }
        });

        await Assert.That(done).IsEqualTo(1);
        await Assert.That(exception.Record).IsEqualTo(expected);
        await Assert.That(exception.Message).Contains($"record {expected}");
    }

    [Test]
    public async Task MissingRecord_IsNamed()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            Parse("Dear {{ name }}", new RecordingProvider()).RenderAll<Person?>([People[0], null]).Count());

        await Assert.That(exception.Message).Contains("Record 2");
    }

    [Test]
    public async Task InvalidCall_FailsAtOnce_AndCancellationBetweenDocuments()
    {
        var template = Parse("Dear {{ name }}", new RecordingProvider());
        Assert.ThrowsExactly<ArgumentNullException>(() => template.RenderAll<Person>(null!));

        using var source = new CancellationTokenSource();
        using var documents = template.RenderAll(People, cancellationToken: source.Token).GetEnumerator();
        await Assert.That(documents.MoveNext()).IsTrue();
        await source.CancelAsync();
        Assert.Throws<OperationCanceledException>(() => documents.MoveNext());
    }

    private static DocumentTemplate Parse(string markdown, IAssetProvider assets) =>
        DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "letter.md", Assets = assets });

    private sealed record Person(string Name, string Photo);

    private sealed class RecordingProvider : IAssetProvider
    {
        public List<string> Opened { get; } = [];

        public int Shade { get; set; } = 30;

        public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
        {
            Opened.Add(path);
            stream = new MemoryStream(TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * (Shade + path[0] % 8)), writable: false);
            return true;
        }
    }
}
