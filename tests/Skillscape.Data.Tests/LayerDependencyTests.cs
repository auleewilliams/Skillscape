using Microsoft.Extensions.DependencyModel;

namespace Skillscape.Data.Tests;

/// <summary>Checks the Data project's resolved runtime dependencies.</summary>
public class LayerDependencyTests
{
    /// <summary>Data depends on Core and SQLite, with EF tools confined to development.</summary>
    [Fact]
    public void Data_provides_the_sqlite_provider_without_shipping_design_tools()
    {
        var dependencies = GetDataDependencies();

        Assert.Contains("Skillscape.Core", dependencies);
        Assert.Contains("Microsoft.EntityFrameworkCore.Sqlite", dependencies);
        Assert.DoesNotContain("Microsoft.EntityFrameworkCore.Tools", dependencies);
        Assert.DoesNotContain("Microsoft.EntityFrameworkCore.Design", dependencies);
    }

    /// <summary>Web and its UI dependencies must stay outside the persistence layer.</summary>
    [Fact]
    public void Data_does_not_depend_on_the_ui()
    {
        var dependencies = GetDataDependencies();

        Assert.DoesNotContain("Skillscape.Web", dependencies);
        Assert.DoesNotContain("MudBlazor", dependencies);
        Assert.DoesNotContain(dependencies, name => name.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal));
    }

    private static string[] GetDataDependencies()
    {
        var context = DependencyContext.Load(typeof(LayerDependencyTests).Assembly);
        Assert.NotNull(context);
        var data = Assert.Single(context.RuntimeLibraries, library => library.Name == "Skillscape.Data");
        return data.Dependencies.Select(dependency => dependency.Name).ToArray();
    }
}
