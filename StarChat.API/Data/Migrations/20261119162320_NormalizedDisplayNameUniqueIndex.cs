using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarChat.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizedDisplayNameUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_DisplayName",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "AspNetUsers");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedDisplayName",
                table: "AspNetUsers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            // Nomes que só diferem em maiúsculas já existentes impediriam o índice único: o mais antigo (menor Id) fica, os demais ganham sufixo.
            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" u
                SET "DisplayName" = left(u."DisplayName", 41) || ' #' || left(u."Id", 6)
                FROM (
                    SELECT "Id", row_number() OVER (PARTITION BY upper("DisplayName") ORDER BY "Id") AS rn
                    FROM "AspNetUsers"
                ) d
                WHERE u."Id" = d."Id" AND d.rn > 1;
                """);

            // Preenche a coluna nova no mesmo formato do código (ApplicationUser.NormalizeDisplayName = ToUpperInvariant).
            migrationBuilder.Sql("""UPDATE "AspNetUsers" SET "NormalizedDisplayName" = upper("DisplayName");""");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_NormalizedDisplayName",
                table: "AspNetUsers",
                column: "NormalizedDisplayName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_NormalizedDisplayName",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NormalizedDisplayName",
                table: "AspNetUsers");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_DisplayName",
                table: "AspNetUsers",
                column: "DisplayName",
                unique: true);
        }
    }
}
