using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarChat.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileBannerAndAccent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccentColor",
                table: "AspNetUsers",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BannerKey",
                table: "AspNetUsers",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccentColor",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "BannerKey",
                table: "AspNetUsers");
        }
    }
}
