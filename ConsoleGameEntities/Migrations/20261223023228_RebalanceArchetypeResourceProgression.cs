using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class RebalanceArchetypeResourceProgression : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                columns: new[]
                {
                    "MaxResource",
                    "ResourceMultiplier",
                    "RecoveryRate",
                    "RecoveryGrowth"
                },
                values: new object[,]
                {
                    // MaxRes  ResM   RecRate  RecGrow

                    // Warrior - dependable, tactical fighter
                    { 8,       0.95M, 2,       0.20M },

                    // Bruiser - powerful attacks and concentrated bursts
                    { 6,       0.85M, 1,       0.15M },

                    // Rogue - agile fighter with efficient recovery
                    { 10,      0.95M, 2,       0.25M },

                    // Mage - large resource pool for powerful spell combinations
                    { 12,      1.35M, 2,       0.30M },

                    // Cleric - sustained combat, healing and support
                    { 8,       1.10M, 2,       0.35M }
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                columns: new[]
                {
                    "MaxResource",
                    "ResourceMultiplier",
                    "RecoveryRate",
                    "RecoveryGrowth"
                },
                values: new object[,]
                {
                    // MaxRes  ResM   RecRate  RecGrow

                    // Warrior
                    { 8,       1.00M, 2,       0.20M },

                    // Bruiser
                    { 6,       1.00M, 1,       0.15M },

                    // Rogue
                    { 10,      1.00M, 2,       0.25M },

                    // Mage
                    { 12,      1.00M, 2,       0.20M },

                    // Cleric
                    { 8,       1.00M, 2,       0.25M }
                });
        }
    }
}