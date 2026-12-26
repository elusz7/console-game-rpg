using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class AdjustClericSpeedAndHealthSkills : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Cleric: Increase starting base speed.
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 5,
                column: "Speed",
                value: 2);

            // Mend Wounds: Increase healing from 15% to 25%.
            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 270,
                column: "Power",
                value: 25);

            // Restoration: Increase healing from 30% to 40%.
            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 274,
                column: "Power",
                value: 40);

            // Miraculous Recovery: Increase healing from 45% to 55%.
            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 280,
                column: "Power",
                value: 55);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 5,
                column: "Speed",
                value: 1);

            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 270,
                column: "Power",
                value: 15);

            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 274,
                column: "Power",
                value: 30);

            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumn: "Id",
                keyValue: 280,
                column: "Power",
                value: 45);
        }
    }
}