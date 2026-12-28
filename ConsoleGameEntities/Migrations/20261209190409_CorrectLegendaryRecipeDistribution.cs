using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class CorrectLegendaryRecipeDistribution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Tempest Rune (Weapon)
        // Astral Horn Fragment -> Void Reaper Fang
        migrationBuilder.UpdateData(
            table: "RecipeIngredients",
            keyColumn: "Id",
            keyValue: 241,
            column: "IngredientId",
            value: 78);

        // Tempest Rune (Armor)
        // Astral Horn Fragment -> Void Reaper Fang
        migrationBuilder.UpdateData(
            table: "RecipeIngredients",
            keyColumn: "Id",
            keyValue: 246,
            column: "IngredientId",
            value: 78);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UpdateData(
            table: "RecipeIngredients",
            keyColumn: "Id",
            keyValue: 241,
            column: "IngredientId",
            value: 82);

        migrationBuilder.UpdateData(
            table: "RecipeIngredients",
            keyColumn: "Id",
            keyValue: 246,
            column: "IngredientId",
            value: 82);
    }
}