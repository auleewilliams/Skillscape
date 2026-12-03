namespace Skillscape.Data.Tests;

/// <summary>
/// Guards the inward dependency rule from AGENTS.md: Data may depend on Core,
/// but must not depend on the Web composition root or Blazor.
/// </summary>
public class LayerDependencyTests
{
    [Fact]
    public void Data_build_output_has_no_web_or_ui_assemblies()
    {
        // The test project references only Data and Core, so anything Data pulls
        // in transitively is copied next to this test assembly.
        string[] forbiddenPrefixes = ["Skillscape.Web", "MudBlazor", "Microsoft.AspNetCore.Components"];

        var offending = Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll")
            .Select(Path.GetFileName)
            .Where(file => forbiddenPrefixes.Any(prefix => file!.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public void Data_project_references_core()
    {
        var dataProject = Path.Combine(FindRepositoryRoot(), "src", "Skillscape.Data", "Skillscape.Data.csproj");

        var projectXml = File.ReadAllText(dataProject);

        Assert.Contains(@"..\Skillscape.Core\Skillscape.Core.csproj", projectXml, StringComparison.Ordinal);
        Assert.DoesNotContain("Skillscape.Web.csproj", projectXml, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Skillscape.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate Skillscape.sln above the test output directory.");
    }
}
