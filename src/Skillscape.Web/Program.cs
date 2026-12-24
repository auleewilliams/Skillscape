using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Services;
using Skillscape.Data;
using Skillscape.Data.Context;
using Skillscape.Data.Repositories;
using Skillscape.Web;
using Skillscape.Web.Components;
using Skillscape.Web.Components.Directory;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.ConfigureEndpointDefaults(LocalAccess.RequireLoopback));
builder.Services.AddHostFiltering(options =>
{
    options.AllowedHosts = ["localhost", "127.0.0.1", "[::1]"];
    options.AllowEmptyHosts = false;
});
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSingleton<DirectoryUpdates>();
builder.Services.AddScoped<DirectoryState>();
builder.Services.AddScoped<ITeamDirectoryReader, TeamDirectoryReader>();
builder.Services.AddScoped<IMemberProfileStore, MemberProfileStore>();
builder.Services.AddScoped<ISkillCatalog, SkillCatalog>();
builder.Services.AddScoped<TeamMemberService>();
builder.Services.AddScoped<SkillService>();
builder.Services.AddDbContextFactory<AppDbContext>((services, options) =>
{
    var setting = services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection");
    var connection = new SqliteConnectionStringBuilder(setting);
    if (string.IsNullOrWhiteSpace(connection.DataSource))
    {
        throw new InvalidOperationException("Specify a SQLite data source in ConnectionStrings:DefaultConnection.");
    }

    // Resolve relative files the same way for dotnet run and EF tooling.
    if (connection.Mode != SqliteOpenMode.Memory && connection.DataSource != ":memory:" &&
        !connection.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
    {
        var root = services.GetRequiredService<IHostEnvironment>().ContentRootPath;
        connection.DataSource = Path.GetFullPath(connection.DataSource, root);
    }

    options.UseSqlite(connection.ToString());
});

var app = builder.Build();

await using (var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment() && app.Configuration.GetValue("SeedDevelopmentData", true))
    {
        await DevelopmentDataSeeder.SeedIfEmptyAsync(db);
    }

    TeamDirectoryReader.PrepareSkillQuery(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseWebSockets();
app.Use(LocalAccess.RequireDirectHttps);
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
