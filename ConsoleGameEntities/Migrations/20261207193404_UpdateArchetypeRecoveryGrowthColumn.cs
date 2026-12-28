using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateArchetypeRecoveryGrowthColumn : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "RecoveryGrowth",
                table: "Archetypes",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                columns: new[]
                {
                    "AttackMultiplier", "MagicMultiplier", "DefenseMultiplier",
                    "ResistanceMultiplier", "SpeedMultiplier", "MaxResource",
                    "ResourceMultiplier", "RecoveryRate", "RecoveryGrowth"
                },
                values: new object[,]
                {
                    // AtkM  MagM  DefM   ResM   SpdM   MaxRes  ResM   RecRate  RecGrow

                    // Warrior
                    {  3.0M, 0M,   3.0M,  2.0M,  0.4M,  8,      1.0M,  2,       0.20M },

                    // Bruiser
                    {  4.0M, 0M,   1.5M,  1.0M,  0.8M,  6,      1.0M,  1,       0.15M },

                    // Rogue
                    { 2.5M, 0M, 2.0M, 2.0M, 1.05M, 10, 1.0M, 2, 0.25M },

                    // Mage
                    {  0M,   4.0M, 1.0M,  3.0M,  0.78M,  12,     1.0M,  2,       0.20M },

                    // Cleric
                    {  0M,   2.5M, 2.5M,  2.5M,  0.4M,  8,      1.0M,  2,       0.25M }
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Restore original archetype progression values
            // before converting RecoveryGrowth back to int.
            migrationBuilder.UpdateData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 1, 2, 3, 4, 5 },
                columns: new[]
                {
                    "AttackMultiplier", "MagicMultiplier", "DefenseMultiplier",
                    "ResistanceMultiplier", "SpeedMultiplier", "MaxResource",
                    "ResourceMultiplier", "RecoveryRate", "RecoveryGrowth"
                },
                values: new object[,]
                {
                    // AtkM  MagM  DefM   ResM   SpdM   MaxRes  ResM   RecRate  RecGrow

                    // Warrior
                    {  0.4M, 0M,   0.6M,  0.3M,  0.2M,  5,      0.3M,  2,       2M },

                    // Bruiser
                    {  0.6M, 0M,   0.2M,  0.2M,  0.4M,  4,      0.4M,  1,       2M },

                    // Rogue
                    {  0.2M, 0M,   0.4M,  0.4M,  0.6M,  8,      0.5M,  1,       1M },

                    // Mage
                    {  0M,   0.5M, 0.2M,  0.6M,  0.4M,  8,      0.5M,  1,       1M },

                    // Cleric
                    {  0M,   0.3M, 0.6M,  0.5M,  0.2M,  5,      0.3M,  2,       2M }
                });

            migrationBuilder.AlterColumn<int>(
                name: "RecoveryGrowth",
                table: "Archetypes",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(5,2)",
                oldPrecision: 5,
                oldScale: 2);
        }
    }
}