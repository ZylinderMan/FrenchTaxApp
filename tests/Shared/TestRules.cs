using FrenchTax.Rules;

namespace FrenchTax.Tests.Shared;

/// <summary>Locates and loads the repository's rules/fr directory once per test run.</summary>
public static class TestRules
{
    private static readonly Lazy<string> DirectoryPath = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "rules", "fr");
            if (File.Exists(Path.Combine(candidate, RuleSetLoader.SourcesFile)))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("rules/fr not found above the test output directory.");
    });

    private static readonly Lazy<RuleSet> Loaded = new(() => RuleSetLoader.LoadFromDirectory(DirectoryPath.Value));

    public static string Directory => DirectoryPath.Value;

    public static RuleSet Set => Loaded.Value;

    public static RuleResolver Resolver => new(Set);
}
