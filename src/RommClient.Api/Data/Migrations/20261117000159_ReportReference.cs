using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RommClient.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReportReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Area",
                table: "reports",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "reports",
                type: "character varying(9)",
                maxLength: 9,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_Reference",
                table: "reports",
                column: "Reference",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_reports_Reference",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "Area",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "reports");
        }
    }
}
