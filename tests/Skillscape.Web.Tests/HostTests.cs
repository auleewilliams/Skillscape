using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Data.Context;
using Skillscape.Web.Components;

namespace Skillscape.Web.Tests;

/// <summary>Exercises the ASP.NET Core pipeline against a temporary SQLite file per test.</summary>
public sealed class HostTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("skillscape-tests-");
    private string DatabasePath => Path.Combine(_directory.FullName, "test.db");
    private string ConnectionString => new SqliteConnectionStringBuilder { DataSource = DatabasePath, Pooling = false }.ToString();

    /// <summary>Removes only the temporary directory created for this test.</summary>
    public void Dispose() => _directory.Delete(recursive: true);

    /// <summary>The host migrates before serving, supplies independent contexts and preserves existing rows.</summary>
    [Fact]
    public async Task Startup_migrates_the_configured_file_and_can_restart()
    {
        var member = new TeamMember("Example");
        await using (var app = new TestHost(ConnectionString))
        {
            var contexts = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            Assert.True(File.Exists(DatabasePath));
            await using var writer = await contexts.CreateDbContextAsync();
            await using var reader = await contexts.CreateDbContextAsync();
            Assert.NotSame(writer, reader);
            Assert.NotEmpty(await reader.Database.GetAppliedMigrationsAsync());
            Assert.Empty(await reader.Database.GetPendingMigrationsAsync());
            writer.TeamMembers.Add(member);
            Assert.Empty(reader.ChangeTracker.Entries());
            await writer.SaveChangesAsync();
            Assert.Equal(member.Id, await reader.TeamMembers.Select(m => m.Id).SingleAsync());
        }

        await using var restarted = new TestHost(ConnectionString);
        var factory = restarted.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(member.Id, await db.TeamMembers.Select(m => m.Id).SingleAsync());
    }

    /// <summary>A missing data source should stop startup before the first request.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Pooling=False")]
    public async Task Startup_rejects_an_unconfigured_database(string setting)
    {
        await using var app = new TestHost(setting);
        var error = Assert.Throws<InvalidOperationException>(() => app.Services);
        Assert.Contains("ConnectionStrings:DefaultConnection", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Verify registration without constructing UI services outside a Blazor circuit.</summary>
    [Fact]
    public async Task Host_registers_mudblazor_services()
    {
        await using var app = new TestHost(ConnectionString);
        var services = app.Services.GetRequiredService<IServiceProviderIsService>();
        Assert.True(services.IsService(typeof(IDialogService)));
        Assert.True(services.IsService(typeof(ISnackbar)));
    }

    /// <summary>The host prerenders the root route and enables interactive server rendering.</summary>
    [Fact]
    public async Task Home_bootstraps_interactive_server_components()
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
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
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Page not found", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(TestHost app) => app.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    private sealed class TestHost(string connectionString) : WebApplicationFactory<App>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString
                }));
        }
    }
}
