using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TodoistBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTodoistOAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"State\" = 'AwaitingTodoistAuthorization' "
                + "WHERE \"State\" = 'AwaitingTodoistToken';");

            migrationBuilder.CreateTable(
                name: "TodoistAuthorizationRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    StateHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TodoistAuthorizationRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TodoistAuthorizationRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TodoistBindings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    TodoistUserId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    AccessTokenProtected = table.Column<string>(type: "TEXT", maxLength: 4096, nullable: false),
                    RefreshTokenProtected = table.Column<string>(type: "TEXT", maxLength: 4096, nullable: false),
                    AccessTokenExpiresAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    GrantedScopes = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    LinkedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    LastValidatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    UnlinkRequestTokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    UnlinkRequestExpiresAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    Version = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TodoistBindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TodoistBindings_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TodoistAuthorizationRequests_ExpiresAtUtc",
                table: "TodoistAuthorizationRequests",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_TodoistAuthorizationRequests_StateHash",
                table: "TodoistAuthorizationRequests",
                column: "StateHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TodoistAuthorizationRequests_UserId",
                table: "TodoistAuthorizationRequests",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TodoistBindings_UserId",
                table: "TodoistBindings",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TodoistAuthorizationRequests");

            migrationBuilder.DropTable(
                name: "TodoistBindings");

            // Откат изменения данных из Up: без этого при развёртывании предыдущей версии
            // строка 'AwaitingTodoistAuthorization' не разберётся в прежний enum DialogState.
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"State\" = 'AwaitingTodoistToken' "
                + "WHERE \"State\" = 'AwaitingTodoistAuthorization';");
        }
    }
}
