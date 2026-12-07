using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class CorrectEssenceRaritySeedData : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            UPDATE Ingredients
            SET EssenceRarity = CASE Id
                WHEN 1 THEN 0 -- Common
                WHEN 2 THEN 1 -- Uncommon
                WHEN 3 THEN 2 -- Rare
                WHEN 4 THEN 3 -- Epic
                WHEN 5 THEN 4 -- Legendary
                WHEN 6 THEN 5 -- Mythic
            END
            WHERE Id BETWEEN 1 AND 6
              AND ComponentType = 1;
        ");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            UPDATE Ingredients
            SET EssenceRarity = NULL
            WHERE Id BETWEEN 1 AND 6
              AND ComponentType = 1;
        ");
    }
}