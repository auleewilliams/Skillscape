using Skillscape.Core.Entities;

namespace Skillscape.Core.Interfaces;

/// <summary>Accesses shared skills by their normalized names.</summary>
public interface ISkillCatalog
{
    /// <summary>Atomically returns the existing catalog entry or inserts the validated candidate.</summary>
    Task<Skill> FindOrCreateAsync(Skill candidate, CancellationToken cancellationToken);

    /// <summary>Returns up to the requested number of matching skills in name order, limited to active use.</summary>
    Task<IReadOnlyList<Skill>> FindByPrefixAsync(string normalizedPrefix, int limit, CancellationToken cancellationToken);
}
