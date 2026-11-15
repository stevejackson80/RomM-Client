using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RommClient.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AppVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Os = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Architecture = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Message = table.Column<string>(type: "text", nullable: false),
                    Steps = table.Column<string>(type: "text", nullable: true),
                    Details = table.Column<string>(type: "text", nullable: true),
                    Platform = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Emulator = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true),
                    Rating = table.Column<int>(type: "integer", nullable: true),
                    Contact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Forward = table.Column<int>(type: "integer", nullable: false),
                    ForwardAttempts = table.Column<int>(type: "integer", nullable: false),
                    NextForwardAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IssueNumber = table.Column<int>(type: "integer", nullable: true),
                    IssueUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ForwardError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reports_Forward_NextForwardAt",
                table: "reports",
                columns: new[] { "Forward", "NextForwardAt" });

            migrationBuilder.CreateIndex(
                name: "IX_reports_Kind_CreatedAt",
                table: "reports",
                columns: new[] { "Kind", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reports");
        }
    }
}
