using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    /// <inheritdoc />
    public partial class Step15_PersistenceIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Players_Archetypes_ArchetypeId",
                table: "Players");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Rooms",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_CI_AS",
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Skill_AtMostOneOwner",
                table: "Skills",
                sql: "[ArchetypeId] IS NULL OR [MonsterId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Runes_RuneType_Element_Rarity",
                table: "Runes",
                columns: new[] { "RuneType", "Element", "Rarity" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_Name",
                table: "Rooms",
                column: "Name",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Item_AtMostOneOwner",
                table: "Items",
                sql: "[InventoryId] IS NULL OR [MonsterId] IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryRune_Quantity_Positive",
                table: "InventoryRunes",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryRune_Tier_Range",
                table: "InventoryRunes",
                sql: "[Tier] BETWEEN 1 AND 3");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryIngredient_Quantity_Positive",
                table: "InventoryIngredients",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Inventory_Capacity_Nonnegative",
                table: "Inventories",
                sql: "CAST([Capacity] AS decimal(18,2)) >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Inventory_Gold_Nonnegative",
                table: "Inventories",
                sql: "CAST([Gold] AS decimal(18,2)) >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_EssenceRarity",
                table: "Ingredients",
                column: "EssenceRarity",
                unique: true,
                filter: "[ComponentType] = 1 AND [EssenceRarity] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Players_Archetypes_ArchetypeId",
                table: "Players",
                column: "ArchetypeId",
                principalTable: "Archetypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Players_Archetypes_ArchetypeId",
                table: "Players");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Skill_AtMostOneOwner",
                table: "Skills");

            migrationBuilder.DropIndex(
                name: "IX_Runes_RuneType_Element_Rarity",
                table: "Runes");

            migrationBuilder.DropIndex(
                name: "IX_Rooms_Name",
                table: "Rooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Item_AtMostOneOwner",
                table: "Items");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryRune_Quantity_Positive",
                table: "InventoryRunes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryRune_Tier_Range",
                table: "InventoryRunes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryIngredient_Quantity_Positive",
                table: "InventoryIngredients");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Inventory_Capacity_Nonnegative",
                table: "Inventories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Inventory_Gold_Nonnegative",
                table: "Inventories");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_EssenceRarity",
                table: "Ingredients");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Rooms",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddForeignKey(
                name: "FK_Players_Archetypes_ArchetypeId",
                table: "Players",
                column: "ArchetypeId",
                principalTable: "Archetypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
