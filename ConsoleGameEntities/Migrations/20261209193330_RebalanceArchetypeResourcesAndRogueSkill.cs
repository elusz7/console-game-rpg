using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class RebalanceArchetypeResourcesAndRogueSkill : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Bruiser: Increase maximum resource growth per level.
        migrationBuilder.UpdateData(
            table: "Archetypes",
            keyColumn: "Id",
            keyValue: 2,
            column: "ResourceMultiplier",
            value: 2.0M);

        // Mage: Increase starting maximum resource.
        migrationBuilder.UpdateData(
            table: "Archetypes",
            keyColumn: "Id",
            keyValue: 4,
            column: "MaxResource",
            value: 14);

        // Rogue: Opportunistic Strike.
        migrationBuilder.UpdateData(
            table: "Skills",
            keyColumn: "Id",
            keyValue: 241,
            columns: new[] { "Cost", "Cooldown" },
            values: new object[] { 3, 2 });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UpdateData(
            table: "Archetypes",
            keyColumn: "Id",
            keyValue: 2,
            column: "ResourceMultiplier",
            value: 1.0M);

        migrationBuilder.UpdateData(
            table: "Archetypes",
            keyColumn: "Id",
            keyValue: 4,
            column: "MaxResource",
            value: 12);

        migrationBuilder.UpdateData(
            table: "Skills",
            keyColumn: "Id",
            keyValue: 241,
            columns: new[] { "Cost", "Cooldown" },
            values: new object[] { 1, 1 });
    }
}