
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class RebalanceRuneRecipeIngredients : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ============================================================
        // RARE RUNE RECIPE CORRECTIONS
        // ============================================================

        // Blaze Rune (Weapon)
        // Polished Fang -> Seared Scale
        UpdateIngredient(migrationBuilder, 87, 46, 5);

        // Thorn Rune (Armor)
        // Seared Scale -> Crystalline Heartstone
        UpdateIngredient(migrationBuilder, 124, 59, 1);


        // ============================================================
        // EPIC RUNE INGREDIENT REDISTRIBUTION
        // ============================================================

        // Lava Rune (Armor)
        // Dragonbone Splinter -> Titanhide Fragment
        UpdateIngredient(migrationBuilder, 154, 57, 7);

        // Void Rune (Armor)
        // Runebound Eye Orb -> Eldritch Scale
        UpdateIngredient(migrationBuilder, 214, 47, 7);


        // ============================================================
        // LEGENDARY RUNE RECIPE CORRECTIONS
        // ============================================================

        // Tempest Rune (Weapon)
        // Increase Soulfire Essence from 1 to 2.
        // Thunderstrike Claw -> Astral Horn Fragment
        UpdateIngredient(migrationBuilder, 240, 81, 2);
        UpdateIngredient(migrationBuilder, 241, 82, 1);

        // Tempest Rune (Armor)
        // Thunderstrike Claw -> Astral Horn Fragment
        UpdateIngredient(migrationBuilder, 246, 82, 1);

        // Quake Rune (Weapon)
        // Increase Primordial Bone Shard from 1 to 2.
        // Wildroot Bark -> Eternal Dragon Scale
        UpdateIngredient(migrationBuilder, 249, 84, 2);
        UpdateIngredient(migrationBuilder, 251, 76, 1);

        // Quake Rune (Armor)
        // Wildroot Bark -> Eternal Dragon Scale
        UpdateIngredient(migrationBuilder, 256, 76, 1);

        // Divine Rune (Weapon)
        // Celestial Heartstone -> Celestial Phoenix Claw
        UpdateIngredient(migrationBuilder, 261, 77, 1);

        // Divine Rune (Armor)
        // Celestial Heartstone -> Celestial Phoenix Claw
        UpdateIngredient(migrationBuilder, 266, 77, 2);


        // ============================================================
        // MYTHIC RUNE RECIPE CORRECTIONS
        // ============================================================

        // Raijin Rune (Weapon)
        // Thunderstrike Claw x2 -> Stormforged Talon x5
        // Retain Stormspark Tendril x1.
        UpdateIngredient(migrationBuilder, 300, 80, 5);

        // Raijin Rune (Armor)
        // Thunderstrike Claw x2 -> Stormforged Talon x5
        // Stormspark Tendril -> Thunderstrike Claw
        UpdateIngredient(migrationBuilder, 305, 80, 5);
        UpdateIngredient(migrationBuilder, 306, 96, 1);

        // Gaia Rune (Weapon)
        // Wildroot Bark x2 -> Celestial Heart of Gaia x5
        // Retain Verdant Heartwood x1.
        UpdateIngredient(migrationBuilder, 310, 88, 5);

        // Gaia Rune (Armor)
        // Wildroot Bark x2 -> Celestial Heart of Gaia x5
        // Verdant Heartwood -> Wildroot Bark
        UpdateIngredient(migrationBuilder, 315, 88, 5);
        UpdateIngredient(migrationBuilder, 316, 98, 1);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // ============================================================
        // REVERT MYTHIC RUNE RECIPE CORRECTIONS
        // ============================================================

        // Gaia Rune (Armor)
        UpdateIngredient(migrationBuilder, 316, 97, 1);
        UpdateIngredient(migrationBuilder, 315, 98, 2);

        // Gaia Rune (Weapon)
        UpdateIngredient(migrationBuilder, 310, 98, 2);

        // Raijin Rune (Armor)
        UpdateIngredient(migrationBuilder, 306, 95, 1);
        UpdateIngredient(migrationBuilder, 305, 96, 2);

        // Raijin Rune (Weapon)
        UpdateIngredient(migrationBuilder, 300, 96, 2);


        // ============================================================
        // REVERT LEGENDARY RUNE RECIPE CORRECTIONS
        // ============================================================

        // Divine Rune (Armor)
        UpdateIngredient(migrationBuilder, 266, 75, 2);

        // Divine Rune (Weapon)
        UpdateIngredient(migrationBuilder, 261, 75, 1);

        // Quake Rune (Armor)
        UpdateIngredient(migrationBuilder, 256, 98, 1);

        // Quake Rune (Weapon)
        UpdateIngredient(migrationBuilder, 251, 98, 1);
        UpdateIngredient(migrationBuilder, 249, 84, 1);

        // Tempest Rune (Armor)
        UpdateIngredient(migrationBuilder, 246, 96, 1);

        // Tempest Rune (Weapon)
        UpdateIngredient(migrationBuilder, 241, 96, 1);
        UpdateIngredient(migrationBuilder, 240, 81, 1);


        // ============================================================
        // REVERT EPIC RUNE INGREDIENT REDISTRIBUTION
        // ============================================================

        // Void Rune (Armor)
        UpdateIngredient(migrationBuilder, 214, 55, 7);

        // Lava Rune (Armor)
        UpdateIngredient(migrationBuilder, 154, 53, 7);


        // ============================================================
        // REVERT RARE RUNE RECIPE CORRECTIONS
        // ============================================================

        // Thorn Rune (Armor)
        UpdateIngredient(migrationBuilder, 124, 46, 1);

        // Blaze Rune (Weapon)
        UpdateIngredient(migrationBuilder, 87, 30, 5);
    }

    private static void UpdateIngredient(MigrationBuilder migrationBuilder, int recipeIngredientId, int ingredientId, int quantity)
    {
        migrationBuilder.UpdateData(
            table: "RecipeIngredients",
            keyColumn: "Id",
            keyValue: recipeIngredientId,
            columns: new[] { "IngredientId", "Quantity" },
            values: new object[] { ingredientId, quantity });
    }
}
