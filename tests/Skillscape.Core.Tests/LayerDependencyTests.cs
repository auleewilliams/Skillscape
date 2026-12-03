using System.Reflection;

namespace Skillscape.Core.Tests;

/// <summary>
/// Guards the inward dependency rule from AGENTS.md: Core must not depend on
/// Data, Web, EF Core, ASP.NET Core, or Blazor.
/// </summary>
public class LayerDependencyTests
{
    [Theory]
    [InlineData("Skillscape.Data")]
    [InlineData("Skillscape.Web")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("MudBlazor")]
    public void Core_does_not_reference_outer_layers_or_infrastructure(string forbiddenPrefix)
    {
        var core = Assembly.Load(new AssemblyName("Skillscape.Core"));

        var offending = core.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public void Core_build_output_has_no_infrastructure_assemblies()
    {
        // The test project references only Core, so anything Core pulls in
        // transitively is copied next to this test assembly.
        var outputDirectory = AppContext.BaseDirectory;
        string[] forbiddenPrefixes =
        [
            "Skillscape.Data", "Skillscape.Web", "Microsoft.EntityFrameworkCore", "MudBlazor",
        ];

        var offending = Directory.EnumerateFiles(outputDirectory, "*.dll")
            .Select(Path.GetFileName)
            .Where(file => forbiddenPrefixes.Any(prefix => file!.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(offending);
    }
}
