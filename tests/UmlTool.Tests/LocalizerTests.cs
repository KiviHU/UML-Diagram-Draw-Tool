using System.Text.Json;
using System.Text.RegularExpressions;
using UmlTool.App.Localization;
using Xunit;

namespace UmlTool.Tests;

public class LocalizerTests
{
    private static string LangDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "UmlTool.App", "Assets", "Lang");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Assets/Lang nem található.");
    }

    private static Dictionary<string, string> Pack(string code) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(LangDirectory(), code + ".json")))!;

    [Fact]
    public void FallsBackToEnglishThenToKey()
    {
        var loc = new Localizer();
        loc.Merge("en", new Dictionary<string, string> { ["a"] = "Hello", ["b"] = "Only English" });
        loc.Merge("hu", new Dictionary<string, string> { ["a"] = "Szia" });
        loc.SetLanguage("hu");

        Assert.Equal("Szia", loc.T("a"));
        Assert.Equal("Only English", loc.T("b"));
        Assert.Equal("missing.key", loc.T("missing.key"));
    }

    [Fact]
    public void LanguageSwitch_TakesEffectImmediately()
    {
        var loc = new Localizer();
        loc.Merge("en", new Dictionary<string, string> { ["a"] = "Hello" });
        loc.Merge("hu", new Dictionary<string, string> { ["a"] = "Szia" });

        loc.SetLanguage("hu");
        Assert.Equal("Szia", loc.T("a"));
        loc.SetLanguage("en");
        Assert.Equal("Hello", loc.T("a"));
        Assert.False(loc.SetLanguage("xx"));
        Assert.Equal("en", loc.Current);
    }

    [Fact]
    public void Format_UsesArguments_AndSurvivesBrokenPattern()
    {
        var loc = new Localizer();
        loc.Merge("en", new Dictionary<string, string> { ["ok"] = "Zoom: {0}%", ["bad"] = "Broken {" });

        Assert.Equal("Zoom: 150%", loc.T("ok", 150));
        Assert.Equal("Broken {", loc.T("bad", 1));
    }

    [Fact]
    public void Languages_UseDisplayNameFromPack()
    {
        var loc = new Localizer();
        loc.Merge("hu", new Dictionary<string, string> { [Localizer.NameKey] = "Magyar" });
        loc.Merge("de", new Dictionary<string, string>());

        Assert.Contains(loc.Languages, l => l.Code == "hu" && l.Name == "Magyar");
        Assert.Contains(loc.Languages, l => l.Code == "de" && l.Name == "de");
    }

    [Fact]
    public void UserPack_OverridesBundledKeys_AndBrokenFileIsReported()
    {
        var bundled = Path.Combine(Path.GetTempPath(), "bundled-" + Guid.NewGuid().ToString("N"));
        var user = Path.Combine(Path.GetTempPath(), "user-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bundled);
        Directory.CreateDirectory(user);
        try
        {
            File.WriteAllText(Path.Combine(bundled, "en.json"), "{ \"a\": \"Original\", \"b\": \"Kept\" }");
            File.WriteAllText(Path.Combine(user, "en.json"), "{ \"a\": \"Customized\" }");
            File.WriteAllText(Path.Combine(user, "broken.json"), "{ nem json");

            var loc = new Localizer();
            Assert.Empty(loc.LoadDirectory(bundled));
            var failed = loc.LoadDirectory(user);

            Assert.Single(failed);
            Assert.Equal("Customized", loc.T("a"));
            Assert.Equal("Kept", loc.T("b"));
        }
        finally
        {
            Directory.Delete(bundled, true);
            Directory.Delete(user, true);
        }
    }

    [Fact]
    public void BundledPacks_HaveTheSameKeys()
    {
        var en = Pack("en");
        var hu = Pack("hu");

        Assert.Empty(en.Keys.Except(hu.Keys));
        Assert.Empty(hu.Keys.Except(en.Keys));
    }

    [Fact]
    public void BundledPacks_HaveTheSamePlaceholders()
    {
        var en = Pack("en");
        var hu = Pack("hu");

        foreach (var (key, english) in en)
        {
            var expected = Placeholders(english);
            Assert.True(expected.SequenceEqual(Placeholders(hu[key])), $"Eltérő helyőrzők: {key}");
        }
    }

    [Fact]
    public void BundledHungarian_ContainsDoubleAcuteLetters()
    {
        // Az ő és ű a betűtípus-atlasz miatt kritikus: a magyar csomagban szerepelnie kell.
        var all = string.Concat(Pack("hu").Values);
        Assert.Contains('ő', all);
        Assert.Contains('ű', all);
    }

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order().ToArray();
}
