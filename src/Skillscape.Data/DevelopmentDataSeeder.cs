using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Data.Context;
using static Skillscape.Core.Enums.Proficiency;

namespace Skillscape.Data;

/// <summary>Populates an empty local development database with synthetic profiles.</summary>
public static class DevelopmentDataSeeder
{
    /// <summary>Insert a complete example directory once, leaving existing members, history and skills alone.</summary>
    public static async Task SeedIfEmptyAsync(AppDbContext db, CancellationToken cancellationToken = default)
    {
        // Reserve the SQLite writer slot before checking, in case two hosts start together.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.TeamMembers.IgnoreQueryFilters().AnyAsync(cancellationToken) ||
            await db.Skills.AnyAsync(cancellationToken))
        {
            return;
        }

        var sql = new Skill("SQL", SkillCategory.Technical);
        var csharp = new Skill("C#", SkillCategory.Technical);
        var python = new Skill("Python", SkillCategory.Technical);
        var cloud = new Skill("Azure", SkillCategory.Technical);
        var reporting = new Skill("Power BI", SkillCategory.Technical);
        var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
        var orders = new Skill("Order fulfilment", SkillCategory.DomainKnowledge, "Example Store");
        var support = new Skill("Customer support", SkillCategory.DomainKnowledge, "Example CRM");
        var forecasting = new Skill("Forecasting", SkillCategory.DomainKnowledge);

        db.TeamMembers.AddRange(
            Member("Alex Example", "Software engineer", "Platform", (csharp, Expert), (sql, Intermediate), (cloud, Beginner)),
            Member("Blair Example", "Planner", "Operations", (forecasting, Expert), (reporting, Intermediate)),
            Member("Casey Example", "Analyst", "Finance", (payroll, Expert), (reporting, Expert), (sql, Beginner)),
            Member("Casey Example", "Support lead", "Customer care", (support, Expert), (orders, Intermediate)),
            Member("Drew Example", "Data engineer", "Analytics", (sql, Expert), (python, Expert), (forecasting, Intermediate)),
            Member("Ellis Example", "Cloud engineer", "Platform", (cloud, Expert), (python, Intermediate)),
            Member("Finley Example", "Coordinator", "Operations", (orders, Expert), (support, Beginner)),
            Member("Harper Example", "Developer", "Commerce", (orders, Beginner), (csharp, Intermediate), (cloud, Intermediate)),
            Member("Morgan Example", "Payroll officer", "Finance", (payroll, Intermediate), (reporting, Beginner)),
            Member("Riley Example", "Analyst", "Customer care", (support, Intermediate), (reporting, Expert), (python, Beginner)));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static TeamMember Member(string name, string role, string department, params (Skill Skill, Proficiency Level)[] skills)
    {
        var member = new TeamMember(name, role, department);
        foreach (var (skill, level) in skills)
        {
            member.AssignSkill(skill, level);
        }

        return member;
    }
}
