#:project ../../../src/Skillscape.Data/Skillscape.Data.csproj
#:property PublishAot=false

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Data.Context;

// Local US1 walkthrough. Only write a new file in the supplied scratch directory.
if (args is not [var scratch] || !Directory.Exists(scratch))
{
    Console.Error.WriteLine("Pass an existing, empty scratch directory.");
    return 1;
}

var path = Path.Combine(scratch, "skillscape.db");
try
{
    using var freshFile = File.Open(path, FileMode.CreateNew, FileAccess.Write);
}
catch (IOException) when (File.Exists(path))
{
    Console.Error.WriteLine("A database already exists here. Use a fresh scratch directory.");
    return 1;
}

var connection = new SqliteConnectionStringBuilder { DataSource = path };
var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection.ToString()).Options;
await using var db = new AppDbContext(options);
await db.Database.MigrateAsync();

var sql = new Skill("SQL", SkillCategory.Technical);
var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
var alex = new TeamMember("Alex Example", "Engineer", "Platform");
alex.AssignSkill(sql, Proficiency.Beginner);
alex.AssignSkill(new Skill("Azure", SkillCategory.Technical), Proficiency.Intermediate);
var analyst = new TeamMember("Casey Example", "Analyst", "Operations");
analyst.AssignSkill(sql, Proficiency.Intermediate);
analyst.AssignSkill(payroll, Proficiency.Beginner);
var manager = new TeamMember("Casey Example", "Payroll manager", "Finance");
manager.AssignSkill(payroll, Proficiency.Expert);
var zoe = new TeamMember("Zoë Example", "Data engineer", "Analytics");
zoe.AssignSkill(sql, Proficiency.Expert);
var archived = new TeamMember("Archived Example");
archived.AssignSkill(new Skill("Legacy system", SkillCategory.DomainKnowledge), Proficiency.Expert);
archived.Archive();

db.TeamMembers.AddRange(alex, analyst, manager, new TeamMember("Sam Example"), zoe, archived);
await db.SaveChangesAsync();
Console.WriteLine($"Created the example directory in {path}");
return 0;
