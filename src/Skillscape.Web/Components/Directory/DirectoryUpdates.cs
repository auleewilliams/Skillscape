namespace Skillscape.Web.Components.Directory;

/// <summary>Signals open directories and profiles in this Blazor host to read committed changes.</summary>
public sealed class DirectoryUpdates
{
    /// <summary>Identifies the saved member without sharing profile data or contexts between circuits.</summary>
    public event Action<Guid>? ProfileSaved;

    /// <summary>Notify viewers only after a registration, edit or archive has committed.</summary>
    public void NotifySaved(Guid memberId) => ProfileSaved?.Invoke(memberId);
}
