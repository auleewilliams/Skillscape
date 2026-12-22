using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skillscape.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddArchivedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                table: "TeamMember",
                type: "TEXT",
                nullable: true);

            // Before this column existed, archiving was the last change to a member.
            migrationBuilder.Sql("UPDATE TeamMember SET ArchivedAt = UpdatedAt WHERE IsArchived = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "TeamMember");
        }
    }
}
