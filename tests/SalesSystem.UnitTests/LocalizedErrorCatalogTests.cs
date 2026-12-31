using System.Text.RegularExpressions;
using SalesSystem.Contracts.Common;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed partial class LocalizedErrorCatalogTests
{
    [GeneratedRegex(@"[\u0600-\u06FF]")]
    private static partial Regex ArabicCharRegex();

    [GeneratedRegex(@"Failure(?:<[^>]+>)?\(\s*""([A-Za-z0-9_.]+)""\s*,")]
    private static partial Regex FailureCodeRegex();

    [GeneratedRegex(@"new ApiError\(\s*""([A-Za-z0-9_.]+)""\s*,")]
    private static partial Regex ApiErrorCodeRegex();

    [Fact]
    public void AllCatalogEntries_HaveNonEmptyEnglishAndArabicText()
    {
        Assert.NotEmpty(LocalizedErrorCatalog.Entries);

        var invalid = new List<string>();
        foreach (var (code, entry) in LocalizedErrorCatalog.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.En))
                invalid.Add($"{code}: missing En");
            if (string.IsNullOrWhiteSpace(entry.Ar))
                invalid.Add($"{code}: missing Ar");
            else if (!ArabicCharRegex().IsMatch(entry.Ar))
                invalid.Add($"{code}: Ar does not contain Arabic characters ('{entry.Ar}')");
        }

        Assert.True(invalid.Count == 0, "Invalid catalog entries:\n" + string.Join("\n", invalid));
    }

    [Fact]
    public void EveryErrorCodeInSource_ExistsInLocalizedErrorCatalog()
    {
        var repoRoot = FindRepoRoot();
        var srcDir = Path.Combine(repoRoot, "src");
        Assert.True(Directory.Exists(srcDir), $"src directory not found at {srcDir}");

        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var skipSegments = new[] { "\\bin\\", "\\obj\\", "\\node_modules\\" };

        foreach (var file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            if (skipSegments.Any(s => file.Contains(s, StringComparison.OrdinalIgnoreCase)))
                continue;

            var text = File.ReadAllText(file);
            foreach (Match m in FailureCodeRegex().Matches(text))
            {
                var code = m.Groups[1].Value;
                if (!LocalizedErrorCatalog.Entries.ContainsKey(code))
                    missing.Add(code);
            }
            foreach (Match m in ApiErrorCodeRegex().Matches(text))
            {
                var code = m.Groups[1].Value;
                if (!LocalizedErrorCatalog.Entries.ContainsKey(code))
                    missing.Add(code);
            }
        }

        Assert.True(missing.Count == 0, "Error codes missing from LocalizedErrorCatalog:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void Resolve_PreservesDynamicValuesAndUnexpectedReferenceNumber_InBothLanguages()
    {
        var dupEn = LocalizedErrorCatalog.Resolve("SalesRep.DuplicateCode", "en-US", "Sales representative code 'REP-007' already exists.");
        var dupAr = LocalizedErrorCatalog.Resolve("SalesRep.DuplicateCode", "ar-EG", "Sales representative code 'REP-007' already exists.");
        Assert.Contains("REP-007", dupEn);
        Assert.Contains("already exists", dupEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("REP-007", dupAr);
        Assert.Contains("موجود بالفعل", dupAr);

        var unexpEn = LocalizedErrorCatalog.Resolve("Server.UnexpectedError", "en", null, "REF-12345");
        var unexpAr = LocalizedErrorCatalog.Resolve("Server.UnexpectedError", "ar", null, "REF-12345");
        Assert.Contains("REF-12345", unexpEn);
        Assert.Contains("REF-12345", unexpAr);
        Assert.Contains("الرقم المرجعي", unexpAr);
    }

    [Theory]
    [InlineData("ar", "ar")]
    [InlineData("ar-EG", "ar")]
    [InlineData("ar-SA,ar;q=0.9,en;q=0.8", "ar")]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void NormalizeLanguage_ResolvesExpectedCulture(string? header, string expected)
    {
        Assert.Equal(expected, LocalizedErrorCatalog.NormalizeLanguage(header));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SalesSystem.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate SalesSystem.sln from test output directory.");
    }
}
