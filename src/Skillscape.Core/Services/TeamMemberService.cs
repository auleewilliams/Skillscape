using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;

namespace Skillscape.Core.Services;

/// <summary>Applies the visibility, matching and ordering rules for the team directory.</summary>
public sealed class TeamMemberService(ITeamDirectoryReader reader)
{
    /// <summary>Returns active profiles in name order, including members with no assigned skills.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> GetActiveMembersAsync(CancellationToken cancellationToken = default)
        => (await BrowseAsync(cancellationToken: cancellationToken)).Members;

    /// <summary>Matches part of an active member's name, ignoring case and surrounding whitespace.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> SearchByNameAsync(string? name, CancellationToken cancellationToken = default)
    {
        var query = new DirectoryQuery(name, null, null, namesOnly: true, page: 1, pageSize: int.MaxValue);
        return (await reader.ReadAsync(query, cancellationToken)).Members;
    }

    /// <summary>Returns members and assignments in the given category without modifying their profiles.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> FilterByCategoryAsync(SkillCategory category, CancellationToken cancellationToken = default)
        => (await BrowseAsync(category: category, cancellationToken: cancellationToken)).Members;

    /// <summary>Combines name or skill text with an optional category and exact skill selection.</summary>
    public Task<DirectoryResult> BrowseAsync(
        string? search = null,
        SkillCategory? category = null,
        string? skillName = null,
        int page = 1,
        int pageSize = int.MaxValue,
        Guid? memberId = null,
        CancellationToken cancellationToken = default)
        => reader.ReadAsync(new DirectoryQuery(search, category, skillName, namesOnly: false, page, pageSize, memberId), cancellationToken);
}
