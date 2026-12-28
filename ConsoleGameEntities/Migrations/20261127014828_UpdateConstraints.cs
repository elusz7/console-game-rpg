using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    /// <inheritdoc />
    public partial class UpdateConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EquippedRunes_Items_ArmorId",
                table: "EquippedRunes");

            migrationBuilder.DropForeignKey(
                name: "FK_EquippedRunes_Items_WeaponId",
                table: "EquippedRunes");

            migrationBuilder.DropIndex(
                name: "IX_EquippedRunes_InventoryId_RuneId_Tier",
                table: "EquippedRunes");

            migrationBuilder.AlterColumn<string>(
                name: "RuneType",
                table: "Runes",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(13)",
                oldMaxLength: 13);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Runes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Recipes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Ingredients",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RecipeIngredient_Quantity_Positive",
                table: "RecipeIngredients",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MonsterDrop_DropRate_Range",
                table: "MonsterDrops",
                sql: "[DropRate] >= 0 AND [DropRate] <= 100");

            migrationBuilder.CreateIndex(
                name: "IX_EquippedRunes_InventoryId_RuneId_Tier",
                table: "EquippedRunes",
                columns: new[] { "InventoryId", "RuneId", "Tier" });

            migrationBuilder.AddForeignKey(
                name: "FK_EquippedRunes_Items_ArmorId",
                table: "EquippedRunes",
                column: "ArmorId",
                principalTable: "Items",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EquippedRunes_Items_WeaponId",
                table: "EquippedRunes",
                column: "WeaponId",
                principalTable: "Items",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EquippedRunes_Items_ArmorId",
                table: "EquippedRunes");

            migrationBuilder.DropForeignKey(
                name: "FK_EquippedRunes_Items_WeaponId",
                table: "EquippedRunes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RecipeIngredient_Quantity_Positive",
                table: "RecipeIngredients");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MonsterDrop_DropRate_Range",
                table: "MonsterDrops");

            migrationBuilder.DropIndex(
                name: "IX_EquippedRunes_InventoryId_RuneId_Tier",
                table: "EquippedRunes");

            migrationBuilder.AlterColumn<string>(
                name: "RuneType",
                table: "Runes",
                type: "nvarchar(13)",
                maxLength: 13,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(32)",
                oldMaxLength: 32);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Runes",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Recipes",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Ingredients",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.CreateIndex(
                name: "IX_EquippedRunes_InventoryId_RuneId_Tier",
                table: "EquippedRunes",
                columns: new[] { "InventoryId", "RuneId", "Tier" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_EquippedRunes_Items_ArmorId",
                table: "EquippedRunes",
                column: "ArmorId",
                principalTable: "Items",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_EquippedRunes_Items_WeaponId",
                table: "EquippedRunes",
                column: "WeaponId",
                principalTable: "Items",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
