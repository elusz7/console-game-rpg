using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class RenameArchetypeResources : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                column: "ResourceName",
                values: new object[]
                {
                    "Resolve", // Warrior
                    "Rage",    // Bruiser
                    "Focus",   // Rogue
                    "Arcana",  // Mage
                    "Faith"    // Cleric
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                column: "ResourceName",
                values: new object[]
                {
                    "Stamina", // Warrior
                    "Stamina", // Bruiser
                    "Stamina", // Rogue
                    "Mana",    // Mage
                    "Mana"     // Cleric
                });
        }
    }
}