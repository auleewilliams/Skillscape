using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using Skillscape.Data.Context;
using Skillscape.Web.Components;
using Skillscape.Web.Components.Directory;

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
        await using (var app = new TestHost(ConnectionString, seed: false))
        {
            var contexts = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            Assert.True(File.Exists(DatabasePath));
            await using var writer = await contexts.CreateDbContextAsync();
            await using var reader = await contexts.CreateDbContextAsync();
            Assert.NotSame(writer, reader);
            Assert.NotEmpty(await reader.Database.GetAppliedMigrationsAsync());
            Assert.Empty(await reader.Database.GetPendingMigrationsAsync());
            Assert.Equal(1, await reader.Database.SqlQueryRaw<int>(
                "SELECT foreign_keys AS Value FROM pragma_foreign_keys").SingleAsync());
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

    /// <summary>Development supplies a useful synthetic directory once, retaining the original rows on restart.</summary>
    [Fact]
    public async Task Development_seeds_ten_members_with_shared_skills_once()
    {
        Guid[] originalIds;
        await using (var app = new TestHost(ConnectionString, "Development"))
        {
            using var client = CreateClient(app);
            var document = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync("/"));
            Assert.Equal(10, document.QuerySelectorAll("main .member-card").Length);
            await using var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            var members = await db.TeamMembers.Include(m => m.Skills).ThenInclude(link => link.Skill).ToArrayAsync();
            originalIds = members.Select(m => m.Id).Order().ToArray();
            Assert.Equal(10, originalIds.Length);
            Assert.All(members, member => Assert.NotEmpty(member.Skills));
            var assignments = members.SelectMany(m => m.Skills).ToArray();
            Assert.Equal(Enum.GetValues<SkillCategory>(), assignments.Select(a => a.Skill.Category).Distinct().Order());
            Assert.Equal(Enum.GetValues<Proficiency>(), assignments.Select(a => a.Proficiency).Distinct().Order());
            Assert.Contains(assignments, assignment => assignment.Skill.BusinessApplication is not null);
            Assert.Contains(assignments.GroupBy(a => a.SkillId), group => group.Select(a => a.Proficiency).Distinct().Count() == 3);
        }

        await using var restarted = new TestHost(ConnectionString, "Development");
        await using var reader = await restarted.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.Equal(originalIds, (await reader.TeamMembers.Select(m => m.Id).ToArrayAsync()).Order());
    }

    /// <summary>Only Development can seed, and local users can opt out to try an empty directory.</summary>
    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    public async Task Startup_can_leave_a_new_database_empty(string environment, bool seed)
    {
        await using var app = new TestHost(ConnectionString, environment, seed);
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

        Assert.False(await db.TeamMembers.IgnoreQueryFilters().AnyAsync());
        Assert.False(await db.Skills.AnyAsync());
    }

    /// <summary>An empty directory can still hold history or an unused catalog. Neither should trigger seeding.</summary>
    [Theory]
    [InlineData("archive")]
    [InlineData("active")]
    [InlineData("catalog")]
    public async Task Development_never_adds_examples_to_existing_data(string existing)
    {
        await using (var app = new TestHost(ConnectionString, seed: false))
        {
            await using var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            if (existing == "catalog")
            {
                db.Skills.Add(new Skill("SQL", SkillCategory.Technical));
            }
            else
            {
                var member = new TeamMember("Existing");
                if (existing == "archive")
                {
                    member.Archive();
                }
                db.TeamMembers.Add(member);
            }
            await db.SaveChangesAsync();
        }

        await using var restarted = new TestHost(ConnectionString, "Development");
        await using var reader = await restarted.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.Equal(existing == "catalog" ? 1 : 0, await reader.Skills.CountAsync());
        Assert.Equal(existing == "catalog" ? 0 : 1, await reader.TeamMembers.IgnoreQueryFilters().CountAsync());
        Assert.Equal(existing == "active" ? 1 : 0, await reader.TeamMembers.CountAsync());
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

    /// <summary>The application service is shared inside one scope and isolated across scopes.</summary>
    [Fact]
    public async Task Team_member_service_is_scoped()
    {
        await using var app = new TestHost(ConnectionString, seed: false);
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();
        var service = first.ServiceProvider.GetRequiredService<TeamMemberService>();
        Assert.Same(service, first.ServiceProvider.GetRequiredService<TeamMemberService>());
        Assert.NotSame(service, second.ServiceProvider.GetRequiredService<TeamMemberService>());
        Assert.Empty(await service.GetActiveMembersAsync());
        var skills = first.ServiceProvider.GetRequiredService<SkillService>();
        Assert.Same(skills, first.ServiceProvider.GetRequiredService<SkillService>());
        Assert.NotSame(skills, second.ServiceProvider.GetRequiredService<SkillService>());
    }

    /// <summary>Remember filters on the return trip without sharing a search with other viewers.</summary>
    [Fact]
    public async Task Directory_controls_are_scoped_to_one_viewer()
    {
        await using var app = new TestHost(ConnectionString);
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();
        var controls = first.ServiceProvider.GetRequiredService<DirectoryState>();
        controls.Search = "Example";
        controls.Page = 2;

        Assert.Same(controls, first.ServiceProvider.GetRequiredService<DirectoryState>());
        var other = second.ServiceProvider.GetRequiredService<DirectoryState>();
        Assert.Null(other.Search);
        Assert.Equal(1, other.Page);
    }

    /// <summary>The host prerenders the root route and enables interactive server rendering.</summary>
    [Fact]
    public async Task Directory_bootstraps_interactive_server_components()
    {
        await using var app = new TestHost(ConnectionString, seed: false);
        using var client = CreateClient(app);
        var html = await client.GetStringAsync("/");

        Assert.Contains("<title>Team directory | Skillscape</title>", html, StringComparison.Ordinal);
        var document = await new HtmlParser().ParseDocumentAsync(html);
        var appRoot = Assert.Single(document.QuerySelectorAll("#app"));
        // The providers and HeadOutlet alone must not satisfy the interactivity check.
        Assert.Contains("\"type\":\"server\"", appRoot.InnerHtml, StringComparison.Ordinal);
        Assert.Contains("Skillscape", Assert.Single(appRoot.QuerySelectorAll("header")).TextContent);
        Assert.Equal("Team directory", Assert.Single(appRoot.QuerySelectorAll("main h1")).TextContent);
        Assert.Contains("Add the first team member", appRoot.TextContent);
        // Text entered in the prerendered field would be lost when the interactive circuit takes over.
        var search = Assert.Single(appRoot.QuerySelectorAll("input[aria-label='Search directory']"));
        Assert.True(search.HasAttribute("disabled"));
        Assert.Equal("Connecting…", search.GetAttribute("placeholder"));
        Assert.NotNull(appRoot.QuerySelector("main a[href='/member/new']"));
        Assert.Contains("_framework/blazor.web", html, StringComparison.Ordinal);
    }

    /// <summary>Each directory request gets one read. Failures stay local to that response and preserve the retry UI.</summary>
    [Fact]
    public async Task Prerender_reads_once_per_directory_request_and_recovers_after_failure()
    {
        var reader = new Mock<ITeamDirectoryReader>(MockBehavior.Strict);
        reader.SetupSequence(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("private database error"))
            .ReturnsAsync(new DirectoryResult([], [], 0, 0, 1));
        await using var host = new TestHost(ConnectionString);
        await using var app = host.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton(reader.Object)));
        using var client = CreateClient(app);

        var failed = await client.GetStringAsync("/");
        Assert.Contains("Retry", failed);
        Assert.DoesNotContain("private database error", failed);
        Assert.Contains("Add Team Member", await client.GetStringAsync("/member/new"));
        Assert.Contains("Add the first team member", await client.GetStringAsync("/"));
        reader.Verify(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>Follow both directory links and confirm that archived members cannot be read by ID.</summary>
    [Fact]
    public async Task Directory_uses_the_migrated_database_and_only_links_active_entries()
    {
        await using var app = new TestHost(ConnectionString, seed: false);
        using var client = CreateClient(app);
        var factory = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        var active = new TeamMember("Example One", "Analyst", "Delivery");
        active.AssignSkill(new Skill("Example skill", SkillCategory.Technical), Proficiency.Expert);
        active.AssignSkill(new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP"), Proficiency.Beginner);
        var former = new TeamMember("Former teammate");
        former.AssignSkill(new Skill("Retired system", SkillCategory.DomainKnowledge), Proficiency.Intermediate);
        former.Archive();
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.TeamMembers.AddRange(active, former);
            await db.SaveChangesAsync();
        }

        var document = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync("/"));
        var card = Assert.Single(document.QuerySelectorAll("main a[href^='/member/']:not([href='/member/new'])"));
        Assert.Equal($"/member/{active.Id}", card.GetAttribute("href"));
        Assert.Contains("Example One", document.Body!.TextContent);
        Assert.Contains("Example skill", document.Body.TextContent);
        Assert.DoesNotContain(former.Name, document.Body.TextContent);

        var profile = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync(card.GetAttribute("href")));
        Assert.Equal(active.Name, Assert.Single(profile.QuerySelectorAll("main h1")).TextContent);
        Assert.Equal(["Technical", "Domain Knowledge"], profile.QuerySelectorAll("main h2").Select(h => h.TextContent.Trim()));
        Assert.Contains("Example skill", profile.Body!.TextContent);
        Assert.Contains("Payroll (Example ERP)", profile.Body.TextContent);
        Assert.NotNull(profile.QuerySelector("main a[href='/']"));
        var editLink = Assert.Single(profile.QuerySelectorAll($"main a[href='/member/{active.Id}/edit']"));
        var edit = await client.GetStringAsync(editLink.GetAttribute("href"));
        Assert.Contains("Edit Profile", edit);
        Assert.Contains("Example One", edit);
        Assert.Contains("Example skill", edit);
        var missing = await client.GetStringAsync($"/member/{former.Id}");
        Assert.Contains("Member not found", missing);
        Assert.DoesNotContain(former.Name, missing);
        Assert.DoesNotContain("Retired system", missing);
        Assert.DoesNotContain("/edit\"", missing);
        var add = await client.GetStringAsync("/member/new");
        Assert.Contains("Add Team Member", add);
        Assert.Contains("Add another skill", add);
        Assert.Contains("href=\"/\"", add);
    }

    /// <summary>Local MudBlazor assets linked by the document are actually served by this host.</summary>
    [Theory]
    [InlineData("link[rel=stylesheet]", "href", ".css", "text/css")]
    [InlineData("script[src]", "src", ".js", "javascript")]
    public async Task Shell_assets_are_available_locally(string selector, string attribute, string extension, string contentType)
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
        var document = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync("/"));
        var asset = Assert.Single(document.QuerySelectorAll(selector)
            .Select(node => node.GetAttribute(attribute)), url => url?.StartsWith("_content/MudBlazor/") == true);
        Assert.EndsWith(extension, asset, StringComparison.Ordinal);

        using var response = await client.GetAsync(asset);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(contentType, response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>Unknown routes, including the template samples, keep their HTTP 404 status.</summary>
    [Theory]
    [InlineData("/missing-route")]
    [InlineData("/counter")]
    [InlineData("/weather")]
    [InlineData("/member/not-a-guid")]
    [InlineData("/member/not-a-guid/edit")]
    public async Task Unknown_route_returns_a_not_found_page(string path)
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var document = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync());
        Assert.Equal("Page not found", Assert.Single(document.QuerySelectorAll("main h1")).TextContent);
        Assert.NotNull(document.QuerySelector("nav a[href='/']"));
    }

    /// <summary>Validate Kestrel configuration without opening any network sockets.</summary>
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("192.0.2.10")]
    public async Task Kestrel_rejects_non_loopback_bindings(string address)
    {
        await using var app = new TestHost(ConnectionString);
        var options = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;
        options.ListenLocalhost(7206);
        var error = Assert.Throws<InvalidOperationException>(() => options.Listen(IPAddress.Parse(address), 7206));
        Assert.Contains("loopback", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A local Host header alone cannot grant access to any part of the application.</summary>
    [Theory]
    [InlineData("192.0.2.1", "127.0.0.1", "/")]
    [InlineData("2001:db8::1", "::1", "/member/new")]
    [InlineData("::ffff:192.0.2.1", "::1", "/_blazor")]
    [InlineData("127.0.0.1", "192.0.2.1", "/")]
    [InlineData(null, "127.0.0.1", "/")]
    [InlineData("127.0.0.1", null, "/")]
    public async Task Requests_require_loopback_connections(string? remote, string? local, string path)
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app, connection =>
        {
            connection.RemoteIpAddress = remote is null ? null : IPAddress.Parse(remote);
            connection.LocalIpAddress = local is null ? null : IPAddress.Parse(local);
        });
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Keep host filtering in effect independently of the peer address.</summary>
    [Theory]
    [InlineData("localhost;127.0.0.1;[::1]")]
    [InlineData("*")]
    public async Task Local_connection_still_requires_a_local_host_name(string allowedHosts)
    {
        await using var host = new TestHost(ConnectionString, "Production");
        await using var app = host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["AllowedHosts"] = allowedHosts })));
        using var client = CreateClient(app);
        using var response = await client.GetAsync("https://unrelated.example/");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Do not serve content when HTTPS redirection can't discover a secure port.</summary>
    [Fact]
    public async Task Http_without_a_redirect_target_fails_closed()
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
        using var response = await client.GetAsync("http://localhost/");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Preserve local HTTP to HTTPS redirects when the secure port is known.</summary>
    [Fact]
    public async Task Http_redirects_to_the_configured_https_port()
    {
        await using var host = new TestHost(ConnectionString);
        await using var app = host.WithWebHostBuilder(builder => builder.UseSetting("HTTPS_PORT", "7206"));
        using var client = CreateClient(app);
        using var response = await client.GetAsync("http://localhost/member/new");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal(new Uri("https://localhost:7206/member/new"), response.Headers.Location);
    }

    /// <summary>Only the local page's origin may open the interactive transport from a browser.</summary>
    [Theory]
    [InlineData("https://localhost:7206", HttpStatusCode.OK)]
    [InlineData("https://unrelated.example", HttpStatusCode.Forbidden)]
    [InlineData("https://localhost:7207", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:7206", HttpStatusCode.Forbidden)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    public async Task Blazor_negotiation_checks_the_browser_origin(string origin, HttpStatusCode expected)
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app, connection =>
        {
            connection.RemoteIpAddress = IPAddress.IPv6Loopback;
            connection.LocalIpAddress = IPAddress.IPv6Loopback;
        });
        client.DefaultRequestHeaders.Add("Origin", origin);
        using var response = await client.PostAsync("https://localhost:7206/_blazor/negotiate?negotiateVersion=1", null);
        Assert.Equal(expected, response.StatusCode);
    }

    /// <summary>WebSocket connections can skip the negotiate endpoint.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("https://unrelated.example")]
    public async Task Blazor_websocket_requires_a_matching_browser_origin(string? origin)
    {
        await using var app = new TestHost(ConnectionString);
        var client = app.Server.CreateWebSocketClient();
        var uri = new Uri("wss://localhost:7206/_blazor");
        client.ConfigureRequest = request =>
        {
            request.HttpContext.Connection.LocalIpAddress = IPAddress.Loopback;
            request.HttpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
            if (origin is not null)
            {
                request.Headers.Origin = origin;
            }
        };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(uri, CancellationToken.None));
        Assert.Contains("403", error.Message);

        origin = "https://localhost:7206";
        using var socket = await client.ConnectAsync(uri, CancellationToken.None);
        Assert.Equal(System.Net.WebSockets.WebSocketState.Open, socket.State);
    }

    /// <summary>A local reverse proxy must not grant network clients access to the demo.</summary>
    [Theory]
    [InlineData("Forwarded", "for=192.0.2.1")]
    [InlineData("X-Forwarded-For", "192.0.2.1")]
    [InlineData("X-Forwarded-Proto", "https")]
    [InlineData("X-Original-Proto", "http")]
    public async Task Forwarded_requests_are_rejected(string header, string value)
    {
        await using var app = new TestHost(ConnectionString);
        using var client = CreateClient(app);
        client.DefaultRequestHeaders.Add(header, value);
        using var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static HttpClient CreateClient(WebApplicationFactory<App> app, Action<ConnectionInfo>? configure = null)
        => new(app.Server.CreateHandler(context =>
        {
            context.Connection.LocalIpAddress = IPAddress.Loopback;
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            configure?.Invoke(context.Connection);
        }))
        {
            BaseAddress = new Uri("https://localhost")
        };

    private sealed class TestHost(string connectionString, string environment = "Development", bool? seed = null) : WebApplicationFactory<App>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            var settings = new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = connectionString };
            if (seed.HasValue)
            {
                settings["SeedDevelopmentData"] = seed.Value.ToString();
            }
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
        }
    }
}
