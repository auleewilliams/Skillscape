using Skillscape.Core.Entities;
using Skillscape.Core.Models;

namespace Skillscape.Core.Interfaces;

/// <summary>Reads and saves one active member and their assignments at a time.</summary>
public interface IMemberProfileStore
{
    /// <summary>Lists the names of other active members for a non-blocking duplicate check.</summary>
    Task<IReadOnlyList<string>> ReadNamesAsync(Guid? exceptMemberId, CancellationToken cancellationToken);

    /// <summary>Loads an active member with their skills, or null if unavailable.</summary>
    Task<TeamMember?> FindAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Resolves catalog entries and applies the change in one transaction.</summary>
    Task<TeamMember> SaveAsync(ProfileChange change, CancellationToken cancellationToken);
}
