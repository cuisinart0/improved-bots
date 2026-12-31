using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ImprovedBots.Tests.LocalizationTests;

public sealed partial class LocalizationFilesTests
{
    private static readonly string[] ExpectedLanguages =
    [
        "English",
        "BrazilianPortuguese",
        "CastilianSpanish",
        "French",
        "German",
        "Japanese",
        "Korean",
        "LatinamericanSpanish",
        "Polish",
        "Russian",
        "SimplifiedChinese",
        "TraditionalChinese",
        "Turkish"
    ];

    private static readonly Regex PlaceholderRegex = PlaceholderRegex_();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ContentPackageBuilder", "filelist.xml")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing ContentPackageBuilder/filelist.xml.");
    }

    [Fact]
    public void All13OfficialBarotraumaLanguages_AreRegisteredAndComplete()
    {
        string root = FindRepoRoot();
        string builderDir = Path.Combine(root, "ContentPackageBuilder");
        var fileListDoc = XDocument.Load(Path.Combine(builderDir, "filelist.xml"));

        var registeredPaths = fileListDoc.Root!
            .Elements("Text")
            .Select(e => e.Attribute("file")?.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Replace("%ModDir%/", string.Empty, StringComparison.OrdinalIgnoreCase))
            .ToList();

        registeredPaths.Should().HaveCount(ExpectedLanguages.Length);

        var textsByFolder = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string relPath in registeredPaths)
        {
            string fullPath = Path.Combine(builderDir, relPath.Replace('/', Path.DirectorySeparatorChar));
            File.Exists(fullPath).Should().BeTrue($"registered file '{relPath}' must exist");

            string folder = Path.GetFileName(Path.GetDirectoryName(fullPath)!);
            var doc = XDocument.Load(fullPath);
            doc.Root!.Name.LocalName.Should().Be("infotexts");
            doc.Root.Attribute("language")?.Value.Should().NotBeNullOrWhiteSpace();
            doc.Root.Attribute("translatedname")?.Value.Should().NotBeNullOrWhiteSpace();

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var el in doc.Root.Elements())
            {
                string key = el.Name.LocalName;
                string value = el.Value;
                value.Should().NotBeNullOrWhiteSpace($"key '{key}' in '{folder}' must not be empty");
                entries[key] = value;
            }

            textsByFolder[folder] = entries;
        }

        textsByFolder.Keys.Should().BeEquivalentTo(ExpectedLanguages);

        var english = textsByFolder["English"];
        foreach (var (folder, entries) in textsByFolder)
        {
            entries.Keys.Should().BeEquivalentTo(english.Keys, $"'{folder}' must match English localization keys");

            foreach (var (key, enValue) in english)
            {
                var expectedPlaceholders = PlaceholderRegex.Matches(enValue).Select(m => m.Value).ToArray();
                var actualPlaceholders = PlaceholderRegex.Matches(entries[key]).Select(m => m.Value).ToArray();
                actualPlaceholders.Should().BeEquivalentTo(
                    expectedPlaceholders,
                    $"'{folder}' key '{key}' must preserve placeholders");
            }
        }
    }

    [GeneratedRegex(@"\[[a-z0-9_]+\]", RegexOptions.Compiled, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlaceholderRegex_();
}