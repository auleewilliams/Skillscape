using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Skillscape.Core.Entities;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using Skillscape.Web.Components.Directory;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Use real controls and application services, with the persistence boundaries under test control.</summary>
public abstract class ProfileFormTestContext : BunitContext, IAsyncLifetime
{
    private protected readonly Mock<IMemberProfileStore> Profiles = new(MockBehavior.Strict);
    private protected readonly Mock<ISkillCatalog> Catalog = new(MockBehavior.Strict);
    private protected readonly Mock<ITeamDirectoryReader> Reader = new(MockBehavior.Strict);
    private protected readonly IRenderedComponent<MudSnackbarProvider> Notifications;
    private protected readonly IRenderedComponent<MudPopoverProvider> Popovers;
    private protected readonly LogRecorder Log;
    private protected TeamMember? Current;
    private protected TeamMember? Saved;
    private protected TeamMember[] Directory = [];
    private protected Skill[] Skills = [];
    private protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    /// <summary>Keep the form independent of the member until the store receives a save.</summary>
    protected ProfileFormTestContext()
    {
        Profiles.Setup(p => p.ReadNamesAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? exceptId, CancellationToken _) => Directory.Where(m => m.Id != exceptId).Select(m => m.Name).ToArray());
        Profiles.Setup(p => p.FindAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Current);
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProfileChange change, CancellationToken _) => Saved = change.Apply(Current, Skills.ToDictionary(s => s.Name)));
        Catalog.Setup(c => c.FindByPrefixAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string prefix, int limit, CancellationToken _) =>
                Skills.Where(s => s.Name.StartsWith(prefix, StringComparison.Ordinal)).Take(limit).ToArray());

        Services.AddMudServices();
        Services.AddSingleton<DirectoryUpdates>();
        Services.AddScoped<DirectoryState>();
        Services.AddSingleton(Profiles.Object);
        Services.AddSingleton(Catalog.Object);
        Services.AddSingleton(Reader.Object);
        Services.AddScoped<TeamMemberService>();
        Services.AddScoped<SkillService>();
        Log = LogRecorder.Register(Services);
        JSInterop.Mode = JSRuntimeMode.Loose;
        SetRendererInfo(new RendererInfo("Server", true));
        Popovers = Render<MudPopoverProvider>();
        Notifications = Render<MudSnackbarProvider>();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    private protected static Task ClickAsync(IRenderedComponent<IComponent> page, string label)
        => page.InvokeAsync(() => page.FindAll("button").Single(button => button.TextContent.Trim() == label).ClickAsync(new()));

    private protected static Task EnterAsync(IRenderedComponent<IComponent> page, string label, string text)
        => page.InvokeAsync(() => page.Find($"input[aria-label='{label}']").InputAsync(new ChangeEventArgs { Value = text }));

    /// <summary>Expect one entry with the original exception and none of the personal details in the form.</summary>
    private protected void AssertLogged(LogLevel level, string message, Exception expected)
    {
        var entry = Assert.Single(Log.Entries);
        Assert.Equal((level, message), (entry.Level, entry.Message));
        Assert.Same(expected, entry.Exception);
    }

    private protected void AssertNoSave()
        => Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Never);
}
