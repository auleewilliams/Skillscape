using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skillscape.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Skill",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Category = table.Column<int>(type: "INTEGER", nullable: false),
                    BusinessApplication = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Skill", x => x.Id);
                    table.CheckConstraint("CK_Skill_BusinessApplication", "BusinessApplication IS NULL OR (Category = 2 AND length(BusinessApplication) <= 200)");
                    table.CheckConstraint("CK_Skill_Category", "Category IN (1, 2)");
                    table.CheckConstraint("CK_Skill_DisplayName", "DisplayName = trim(DisplayName) AND length(DisplayName) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_Skill_Name", "Name = lower(trim(Name)) AND length(Name) BETWEEN 1 AND 200");
                });

            migrationBuilder.CreateTable(
                name: "TeamMember",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Department = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamMember", x => x.Id);
                    table.CheckConstraint("CK_TeamMember_Department", "length(Department) <= 200");
                    table.CheckConstraint("CK_TeamMember_IsArchived", "IsArchived IN (0, 1)");
                    table.CheckConstraint("CK_TeamMember_Name", "Name = trim(Name) AND length(Name) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_TeamMember_Role", "length(Role) <= 200");
                });

            migrationBuilder.CreateTable(
                name: "TeamMemberSkill",
                columns: table => new
                {
                    TeamMemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SkillId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Proficiency = table.Column<int>(type: "INTEGER", nullable: false),
                    LastUpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamMemberSkill", x => new { x.TeamMemberId, x.SkillId });
                    table.CheckConstraint("CK_TeamMemberSkill_Proficiency", "Proficiency IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_TeamMemberSkill_Skill_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skill",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeamMemberSkill_TeamMember_TeamMemberId",
                        column: x => x.TeamMemberId,
                        principalTable: "TeamMember",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Skill_Category",
                table: "Skill",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_Skill_Name",
                table: "Skill",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeamMember_IsArchived",
                table: "TeamMember",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMember_Name",
                table: "TeamMember",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberSkill_Proficiency",
                table: "TeamMemberSkill",
                column: "Proficiency");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberSkill_SkillId",
                table: "TeamMemberSkill",
                column: "SkillId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeamMemberSkill");

            migrationBuilder.DropTable(
                name: "Skill");

            migrationBuilder.DropTable(
                name: "TeamMember");
        }
    }
}
