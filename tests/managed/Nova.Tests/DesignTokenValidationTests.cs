// Nova.Tests – Design Token & XAML Resource Integrity Tests
// Ensures that all design tokens referenced across WinUI XAML views are declared in NovaAurora.xaml

using System.Text.RegularExpressions;
using Xunit;

namespace Nova.Tests;

public sealed class DesignTokenValidationTests
{
    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "NovaLive.slnx")))
            {
                return dir;
            }
            dir = Path.GetDirectoryName(dir);
        }
        throw new InvalidOperationException("Could not find repository root containing NovaLive.slnx");
    }

    [Theory]
    [InlineData("NovaCyanBrush")]
    [InlineData("NovaVioletBrush")]
    [InlineData("NovaRoseBrush")]
    [InlineData("NovaMagentaBrush")]
    [InlineData("NovaSuccessBrush")]
    [InlineData("NovaWarningBrush")]
    [InlineData("NovaErrorBrush")]
    [InlineData("NovaCardBackgroundBrush")]
    [InlineData("NovaCardBorderBrush")]
    [InlineData("NovaAuroraGradient")]
    [InlineData("NovaVioletMagentaGradient")]
    public void NovaAurora_ContainsRequiredToken(string key)
    {
        var repoRoot = FindRepoRoot();
        var themePath = Path.Combine(repoRoot, "src", "managed", "Nova.App", "Themes", "NovaAurora.xaml");
        Assert.True(File.Exists(themePath), $"Theme file not found: {themePath}");

        var content = File.ReadAllText(themePath);
        var pattern = $@"x:Key=""{Regex.Escape(key)}""";
        Assert.Matches(pattern, content);
    }

    [Fact]
    public void AllNovaStaticResourcesInViews_AreDeclaredInTheme()
    {
        var repoRoot = FindRepoRoot();
        var themePath = Path.Combine(repoRoot, "src", "managed", "Nova.App", "Themes", "NovaAurora.xaml");
        var themeContent = File.ReadAllText(themePath);

        var definedKeys = new HashSet<string>(
            Regex.Matches(themeContent, @"x:Key=""([^""]+)""")
                 .Select(m => m.Groups[1].Value)
        );

        var viewsDir = Path.Combine(repoRoot, "src", "managed", "Nova.App", "Views");
        var xamlFiles = Directory.GetFiles(viewsDir, "*.xaml", SearchOption.AllDirectories);

        var staticResourceRegex = new Regex(@"\{StaticResource\s+(Nova[A-Za-z0-9_]+)[\s,\}]");

        var missing = new List<string>();

        foreach (var file in xamlFiles)
        {
            var content = File.ReadAllText(file);
            var matches = staticResourceRegex.Matches(content);
            foreach (Match match in matches)
            {
                var token = match.Groups[1].Value;
                if (!definedKeys.Contains(token))
                {
                    missing.Add($"{Path.GetFileName(file)} references undefined token: '{token}'");
                }
            }
        }

        Assert.Empty(missing);
    }
}
