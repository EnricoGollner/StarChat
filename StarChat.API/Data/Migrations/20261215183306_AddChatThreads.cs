using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarChat.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddChatThreads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ThreadRootId",
                table: "ChatMessages",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChatThreadReads",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    RootMessageId = table.Column<long>(type: "bigint", nullable: false),
                    LastReadMessageId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatThreadReads", x => new { x.UserId, x.RootMessageId });
                    table.ForeignKey(
                        name: "FK_ChatThreadReads_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChatThreadReads_ChatMessages_RootMessageId",
                        column: x => x.RootMessageId,
                        principalTable: "ChatMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ThreadRootId",
                table: "ChatMessages",
                column: "ThreadRootId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatThreadReads_RootMessageId",
                table: "ChatThreadReads",
                column: "RootMessageId");

            migrationBuilder.AddForeignKey(
                name: "FK_ChatMessages_ChatMessages_ThreadRootId",
                table: "ChatMessages",
                column: "ThreadRootId",
                principalTable: "ChatMessages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatMessages_ChatMessages_ThreadRootId",
                table: "ChatMessages");

            migrationBuilder.DropTable(
                name: "ChatThreadReads");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_ThreadRootId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "ThreadRootId",
                table: "ChatMessages");
        }
    }
}
