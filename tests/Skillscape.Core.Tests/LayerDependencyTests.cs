using System.Reflection;
using Microsoft.Extensions.DependencyModel;

namespace Skillscape.Core.Tests;

/// <summary>Checks that the domain stays independent of infrastructure and UI code.</summary>
public class LayerDependencyTests
{
    /// <summary>Checks both declared dependencies and compiled references to shared frameworks.</summary>
    [Theory]
    [InlineData("Skillscape.Data")]
    [InlineData("Skillscape.Web")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.Data.Sqlite")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("MudBlazor")]
    public void Core_does_not_depend_on_infrastructure(string forbiddenPrefix)
    {
        var context = DependencyContext.Load(typeof(LayerDependencyTests).Assembly);
        Assert.NotNull(context);
        var core = Assert.Single(context.RuntimeLibraries, library => library.Name == "Skillscape.Core");
        var compiled = Assembly.Load(core.Name).GetReferencedAssemblies();

        Assert.DoesNotContain(core.Dependencies, dependency =>
            dependency.Name.StartsWith(forbiddenPrefix, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(compiled, reference =>
            reference.Name!.StartsWith(forbiddenPrefix, StringComparison.OrdinalIgnoreCase));
    }
}
