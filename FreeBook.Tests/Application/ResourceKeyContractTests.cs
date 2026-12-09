using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FreeBook.Tests;

/// <summary>
/// Guards the localization vocabulary. Resource keys are plain string literals, so a
/// refactor can introduce a key that exists nowhere and the UI then renders the raw
/// key name. These tests keep the three resource files in sync and check every
/// <c>lb*</c>/<c>msg*</c> literal used by the web project against the neutral file.
/// </summary>
public class ResourceKeyContractTests
{
    private static readonly Regex KeyLiteral = new(
        "\"(?<key>(?:lb|msg)[A-Za-z0-9_]*)\"",
        RegexOptions.Compiled);

    private static readonly Lazy<string> RepositoryRoot = new(FindRepositoryRoot);

    private static string ResourcesDirectory =>
        Path.Combine(RepositoryRoot.Value, "FreeBook", "Resources");

    [Fact]
    public void ResourceFiles_AreDiscovered()
    {
        Assert.True(Directory.Exists(ResourcesDirectory), ResourcesDirectory);
        Assert.NotEmpty(ReadKeys("ResourceWeb.resx"));
    }

    [Fact]
    public void EveryCulture_ExposesTheSameKeysAsTheNeutralFile()
    {
        var neutral = ReadKeys("ResourceWeb.resx");
        var english = ReadKeys("ResourceWeb.en.resx");
        var arabic = ReadKeys("ResourceWeb.ar.resx");

        AssertSameKeys(neutral, english, "en");
        AssertSameKeys(neutral, arabic, "ar");
    }

    [Fact]
    public void EveryKeyLiteralUsedByTheWebProject_ExistsInTheNeutralFile()
    {
        var defined = ReadKeys("ResourceWeb.resx");
        var webRoot = Path.Combine(RepositoryRoot.Value, "FreeBook");

        var missing = new List<string>();
        foreach (var path in SourceFiles(webRoot))
        {
            var text = File.ReadAllText(path);
            foreach (Match match in KeyLiteral.Matches(text))
            {
                var key = match.Groups["key"].Value;
                if (!defined.Contains(key))
                    missing.Add($"{key} ({Path.GetRelativePath(RepositoryRoot.Value, path)})");
            }
        }

        Assert.True(
            missing.Count == 0,
            "Keys used but not defined in ResourceWeb.resx: " +
            string.Join("; ", missing.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)));
    }

    private static void AssertSameKeys(HashSet<string> expected, HashSet<string> actual, string culture)
    {
        var missing = expected.Except(actual).OrderBy(key => key, StringComparer.Ordinal).ToArray();
        var extra = actual.Except(expected).OrderBy(key => key, StringComparer.Ordinal).ToArray();

        Assert.True(
            missing.Length == 0 && extra.Length == 0,
            $"ResourceWeb.{culture}.resx diverges from ResourceWeb.resx. " +
            $"Missing ({missing.Length}): [{string.Join(", ", missing)}]. " +
            $"Extra ({extra.Length}): [{string.Join(", ", extra)}].");
    }

    private static IEnumerable<string> SourceFiles(string root)
    {
        return Directory
            .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path =>
                path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
            .Where(path => !IsBuildOutput(root, path));
    }

    private static bool IsBuildOutput(string root, string path)
    {
        var segments = Path.GetRelativePath(root, path)
            .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });

        return segments.Contains("bin") || segments.Contains("obj");
    }

    private static HashSet<string> ReadKeys(string fileName)
    {
        var document = XDocument.Load(Path.Combine(ResourcesDirectory, fileName));

        return document.Root!
            .Elements("data")
            .Select(element => (string?)element.Attribute("name"))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "FreeBook.sln")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not find FreeBook.sln above '{AppContext.BaseDirectory}'.");
    }
}
