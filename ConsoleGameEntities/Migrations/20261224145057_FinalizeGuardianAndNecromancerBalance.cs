using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class FinalizeGuardianAndNecromancerBalance : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Guardian - slightly reduce health progression while
            // preserving its defensive endurance identity.
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 6,
                column: "HealthBase",
                value: 11);

            // Necromancer - improve early magical offense and
            // magical survivability throughout progression.
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 7,
                columns: new[]
                {
                    "MagicBonus",
                    "ResistanceMultiplier"
                },
                values: new object[]
                {
                    3.50M,
                    3.50M
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 6,
                column: "HealthBase",
                value: 12);

            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValue: 7,
                columns: new[]
                {
                    "MagicBonus",
                    "ResistanceMultiplier"
                },
                values: new object[]
                {
                    3.00M,
                    3.25M
                });
        }
    }
}