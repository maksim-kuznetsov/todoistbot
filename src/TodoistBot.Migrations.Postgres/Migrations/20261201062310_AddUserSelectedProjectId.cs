using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TodoistBot.Migrations.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddUserSelectedProjectId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SelectedProjectId",
                table: "Users",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SelectedProjectId",
                table: "Users");
        }
    }
}
