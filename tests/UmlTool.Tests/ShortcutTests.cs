using UmlTool.App.Platform;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Mikor ajánljuk fel a parancsikont, és mit hozunk létre. A tesztek csak ideiglenes mappába írnak.</summary>
public class ShortcutTests
{
    private static Shortcuts.Locations Temp(out string root)
    {
        root = Path.Combine(Path.GetTempPath(), "umltool_sc_" + Guid.NewGuid().ToString("N"));
        var extension = OperatingSystem.IsWindows() ? ".lnk" : ".desktop";
        return new Shortcuts.Locations(Path.Combine(root, "menu", "app" + extension), Path.Combine(root, "desk", "app" + extension));
    }

    [Theory]
    [InlineData(@"C:\repo\src\UmlTool.App\bin\Debug\net10.0\", true)]
    [InlineData("/home/u/repo/src/UmlTool.App/bin/Release/net10.0/", true)]
    [InlineData(@"C:\repo\publish\win-x64\", false)]
    [InlineData(@"C:\Users\u\AppData\Local\Programs\UmlTool\", false)]
    [InlineData("/home/u/.local/share/UmlTool/", false)]
    public void DevelopmentFolders_AreRecognised(string directory, bool development)
    {
        Assert.Equal(development, Shortcuts.IsDevelopmentBuild(directory));
    }

    [Fact]
    public void TheOffer_ComesOnlyOnce_FromAPackage_WithoutAnExistingShortcut()
    {
        var where = Temp(out var root);
        const string package = @"C:\apps\UmlTool\";
        try
        {
            Assert.True(Shortcuts.ShouldOffer(false, package, where));
            Assert.False(Shortcuts.ShouldOffer(true, package, where));                            // már kérdeztük
            Assert.False(Shortcuts.ShouldOffer(false, @"C:\repo\bin\Debug\net10.0\", where));     // fejlesztői build

            Directory.CreateDirectory(Path.GetDirectoryName(where.Desktop)!);
            File.WriteAllText(where.Desktop, "x");
            Assert.False(Shortcuts.ShouldOffer(false, package, where));                           // már van (például a telepítőtől)
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Create_MakesOnlyTheRequestedShortcuts()
    {
        var where = Temp(out var root);
        var executable = Environment.ProcessPath!;
        try
        {
            Shortcuts.Create(executable, where, menu: true, desktop: false);
            Assert.True(File.Exists(where.Menu));
            Assert.False(File.Exists(where.Desktop));

            Shortcuts.Create(executable, where, menu: false, desktop: true);
            Assert.True(File.Exists(where.Desktop));
            Assert.True(new FileInfo(where.Desktop).Length > 0);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheLinuxEntry_QuotesTheProgram_AndOpensFiles()
    {
        var entry = Shortcuts.DesktopEntry("/opt/my apps/UmlTool", "/opt/my apps/Assets/Icon/umltool-256.png");

        Assert.Contains("Exec=\"/opt/my apps/UmlTool\" %f\n", entry);
        Assert.Contains("Icon=/opt/my apps/Assets/Icon/umltool-256.png\n", entry);
        Assert.Contains("Terminal=false\n", entry);
        Assert.StartsWith("[Desktop Entry]\n", entry);
    }
}
