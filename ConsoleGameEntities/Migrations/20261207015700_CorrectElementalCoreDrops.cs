using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    /// <inheritdoc />
    public partial class CorrectElementalCoreDrops : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Affinity",
                table: "Monsters",
                type: "int",
                nullable: true);
            
            SwapElementalCoreDrops(migrationBuilder, 8, 9);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Affinity",
                table: "Monsters");
            
            SwapElementalCoreDrops(migrationBuilder, 9, 8);
        }
        
        private static void SwapElementalCoreDrops(MigrationBuilder migrationBuilder, int lightningCoreId, int iceCoreId)
        {
            migrationBuilder.Sql($@"
            UPDATE MonsterDrops
            SET IngredientId = {iceCoreId}
            WHERE Element = 1 AND IngredientId = {lightningCoreId};

            UPDATE MonsterDrops
            SET IngredientId = {lightningCoreId}
            WHERE Element = 2 AND IngredientId = {iceCoreId};
        ");
        }
    }
}
