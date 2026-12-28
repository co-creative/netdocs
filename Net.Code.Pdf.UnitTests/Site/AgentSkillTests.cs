#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CoCreative.DocSite;

namespace Net.Code.Pdf.UnitTests.Site;

/// <summary>
/// The agent skill (<c>plugins/netdocs/skills/netdocs/SKILL.md</c>) is generated from <c>docs/FOR_AGENTS.md</c> by
/// CoCreative.DocSite (<c>agentGuide</c> in <c>docs/site.json</c>) and checked in. These tests fail when it is out of
/// date, and when the plugin that carries it is not in the marketplace.
/// </summary>
public sealed class AgentSkillTests
{
    private const string SkillPath = "plugins/netdocs/skills/netdocs/SKILL.md";
    private const string RegenerateCommand = "dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md";

    private static readonly string Repository = FindRepository();
    private static readonly string Docs = Path.Combine(Repository, "docs");

    [Test]
    public async Task Skill_IsUpToDate()
    {
        var expected = Normalize(AgentGuide.Skill(Docs));
        var actual = Normalize(File.ReadAllText(Path.Combine(Repository, SkillPath)));

        await Assert.That(expected == actual).IsTrue().Because($"{SkillPath} is out of date. Regenerate it with: {RegenerateCommand}");
    }

    [Test]
    public async Task Skill_ReadsAwayFromTheSite()
    {
        var skill = Normalize(AgentGuide.Skill(Docs));

        await Assert.That(skill.StartsWith("---\nname: netdocs\ndescription: \"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(skill.Contains("](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md", StringComparison.Ordinal)).IsTrue();
        await Assert.That(skill.Contains("](LIBRARY_USAGE.md", StringComparison.Ordinal)).IsFalse();
        await Assert.That(skill.Contains("{{version}}", StringComparison.Ordinal)).IsFalse().Because("only the site build knows the version");
    }

    [Test]
    public async Task Marketplace_ListsThePlugin_WithoutAVersion()
    {
        using var marketplace = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repository, ".claude-plugin", "marketplace.json")));
        var listed = marketplace.RootElement.GetProperty("plugins").EnumerateArray().Single();
        var source = listed.GetProperty("source").GetString()!;
        using var plugin = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repository, source, ".claude-plugin", "plugin.json")));

        await Assert.That(listed.GetProperty("name").GetString()).IsEqualTo("netdocs");
        await Assert.That(plugin.RootElement.GetProperty("name").GetString()).IsEqualTo("netdocs");

        // Without a version, Claude Code takes the commit as the version, so every commit is an update.
        await Assert.That(plugin.RootElement.TryGetProperty("version", out _)).IsFalse();
    }

    private static string Normalize(string text) => text.ReplaceLineEndings("\n");

    private static string FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Net.Code.Pdf.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test output folder.");
    }
}
