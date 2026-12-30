using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;

namespace Skillscape.Data.Context;

/// <summary>Tracks the directory and catalog for a single persistence operation.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>Team member profiles, excluding archived members by default.</summary>
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    /// <summary>Shared skill catalog entries.</summary>
    public DbSet<Skill> Skills => Set<Skill>();

    /// <summary>Active assignments with the owning profile required to record a proficiency change.</summary>
    public IQueryable<TeamMemberSkill> TeamMemberSkills => Set<TeamMemberSkill>().Include(link => link.TeamMember);

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDbFunction(() => DirectoryQuery.ContainsText(null, null));
        ConfigureMembers(modelBuilder.Entity<TeamMember>());
        ConfigureSkills(modelBuilder.Entity<Skill>());
        ConfigureAssignments(modelBuilder.Entity<TeamMemberSkill>());
    }

    private static void ConfigureMembers(EntityTypeBuilder<TeamMember> members)
    {
        // SQLite does not enforce the length in HasMaxLength on TEXT columns.
        members.ToTable("TeamMember", table =>
        {
            table.HasCheckConstraint("CK_TeamMember_Name", $"Name = trim(Name) AND length(Name) BETWEEN 1 AND {ProfileText.MaxLength}");
            table.HasCheckConstraint("CK_TeamMember_Role", $"length(Role) <= {ProfileText.MaxLength}");
            table.HasCheckConstraint("CK_TeamMember_Department", $"length(Department) <= {ProfileText.MaxLength}");
            table.HasCheckConstraint("CK_TeamMember_IsArchived", "IsArchived IN (0, 1)");
        });
        members.HasKey(member => member.Id);
        members.Property(member => member.Id).ValueGeneratedNever();
        members.Property(member => member.Name).HasMaxLength(ProfileText.MaxLength).IsRequired();
        members.Property(member => member.Role).HasMaxLength(ProfileText.MaxLength);
        members.Property(member => member.Department).HasMaxLength(ProfileText.MaxLength);
        // Reject an edit if another writer changed or archived this profile after it was read.
        members.Property(member => member.IsArchived).HasDefaultValue(false).IsConcurrencyToken();
        members.Property(member => member.UpdatedAt).IsConcurrencyToken();
        members.HasIndex(member => member.Name);
        members.HasIndex(member => member.IsArchived);
        members.HasQueryFilter(member => !member.IsArchived);
    }

    private static void ConfigureSkills(EntityTypeBuilder<Skill> skills)
    {
        skills.ToTable("Skill", table =>
        {
            // Core normalizes Unicode. SQLite's built-in lower() checks ASCII only.
            table.HasCheckConstraint("CK_Skill_Name", $"Name = lower(trim(Name)) AND length(Name) BETWEEN 1 AND {ProfileText.MaxLength}");
            table.HasCheckConstraint("CK_Skill_DisplayName", $"DisplayName = trim(DisplayName) AND length(DisplayName) BETWEEN 1 AND {ProfileText.MaxLength}");
            table.HasCheckConstraint("CK_Skill_Category", $"Category IN ({(int)SkillCategory.Technical}, {(int)SkillCategory.DomainKnowledge})");
            table.HasCheckConstraint("CK_Skill_BusinessApplication",
                $"BusinessApplication IS NULL OR (Category = {(int)SkillCategory.DomainKnowledge} AND length(BusinessApplication) <= {ProfileText.MaxLength})");
        });
        skills.HasKey(skill => skill.Id);
        skills.Property(skill => skill.Id).ValueGeneratedNever();
        skills.Property(skill => skill.Name).HasMaxLength(ProfileText.MaxLength).IsRequired();
        skills.Property(skill => skill.DisplayName).HasMaxLength(ProfileText.MaxLength).IsRequired();
        skills.Property(skill => skill.BusinessApplication).HasMaxLength(ProfileText.MaxLength);
        skills.HasIndex(skill => skill.Name).IsUnique();
        skills.HasIndex(skill => skill.Category);
    }

    private static void ConfigureAssignments(EntityTypeBuilder<TeamMemberSkill> assignments)
    {
        assignments.ToTable("TeamMemberSkill", table => table.HasCheckConstraint("CK_TeamMemberSkill_Proficiency",
            $"Proficiency IN ({(int)Proficiency.Beginner}, {(int)Proficiency.Intermediate}, {(int)Proficiency.Expert})"));
        assignments.HasKey(link => new { link.TeamMemberId, link.SkillId });
        assignments.HasOne(link => link.TeamMember).WithMany(member => member.Skills)
            .HasForeignKey(link => link.TeamMemberId).OnDelete(DeleteBehavior.Cascade);
        assignments.HasOne(link => link.Skill).WithMany(skill => skill.TeamMembers)
            .HasForeignKey(link => link.SkillId).OnDelete(DeleteBehavior.Restrict);
        assignments.HasIndex(link => link.SkillId);
        assignments.HasIndex(link => link.Proficiency);
        assignments.HasQueryFilter(link => !link.TeamMember.IsArchived);
    }
}
