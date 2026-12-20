using Skillscape.Core.Entities;

namespace Skillscape.Core.Interfaces;

/// <summary>Accesses shared skills by their normalized names.</summary>
public interface ISkillCatalog
{
    /// <summary>Atomically returns the existing catalog entry or inserts the validated candidate.</summary>
    Task<Skill> FindOrCreateAsync(Skill candidate, CancellationToken cancellationToken);

    /// <summary>Returns matching skills held by at least one active member.</summary>
    Task<IReadOnlyList<Skill>> FindByPrefixAsync(string normalizedPrefix, CancellationToken cancellationToken);
}
