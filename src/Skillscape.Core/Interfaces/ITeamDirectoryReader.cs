using Skillscape.Core.Models;

namespace Skillscape.Core.Interfaces;

/// <summary>Reads the member and assignment data used by the team directory.</summary>
public interface ITeamDirectoryReader
{
    /// <summary>Materializes a consistent snapshot of the active directory for one operation.</summary>
    Task<DirectoryResult> ReadAsync(DirectoryQuery query, CancellationToken cancellationToken = default);
}
