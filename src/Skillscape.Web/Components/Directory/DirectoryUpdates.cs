namespace Skillscape.Web.Components.Directory;

/// <summary>Signals open directories in this Blazor host to read committed changes with their own filters.</summary>
public sealed class DirectoryUpdates
{
    /// <summary>Identifies the saved member without sharing profile data or contexts between circuits.</summary>
    public event Action<Guid>? ProfileSaved;

    /// <summary>Notify viewers only after a registration or edit has committed.</summary>
    public void NotifySaved(Guid memberId) => ProfileSaved?.Invoke(memberId);
}
