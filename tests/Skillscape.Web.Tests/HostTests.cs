using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Skillscape.Web.Components;

namespace Skillscape.Web.Tests;

/// <summary>Exercises the actual ASP.NET Core pipeline in memory.</summary>
public class HostTests(WebApplicationFactory<App> factory) : IClassFixture<WebApplicationFactory<App>>
{
    /// <summary>The host prerenders the root route and enables interactive server rendering.</summary>
    [Fact]
    public async Task Home_bootstraps_interactive_server_components()
    {
        using var client = CreateClient();
        var html = await client.GetStringAsync("/");

        Assert.Contains("<title>Skillscape</title>", html, StringComparison.Ordinal);
        // A server-rendered HeadOutlet alone would leave the page itself static.
        var mainStart = html.IndexOf("<main>", StringComparison.Ordinal);
        var mainEnd = html.IndexOf("</main>", StringComparison.Ordinal);
        Assert.True(mainStart >= 0 && mainEnd > mainStart);
        Assert.Contains("\"type\":\"server\"", html[mainStart..mainEnd], StringComparison.Ordinal);
        Assert.Contains("_framework/blazor.web", html, StringComparison.Ordinal);
    }

    /// <summary>Unknown routes, including the template samples, keep their HTTP 404 status.</summary>
    [Theory]
    [InlineData("/missing-route")]
    [InlineData("/counter")]
    [InlineData("/weather")]
    public async Task Unknown_route_returns_a_not_found_page(string path)
    {
        using var client = CreateClient();
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Page not found", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private HttpClient CreateClient() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });
}
