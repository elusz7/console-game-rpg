
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class NormalizeElementalMonsterDrops : Migration
{
    private static readonly (int Start, int End)[] PartTiers =
    [
        (13, 29),  // Common
        (30, 46),  // Uncommon
        (47, 60),  // Rare
        (61, 75),  // Epic
        (76, 90),  // Legendary
        (91, 102)  // Mythic
    ];

    private static readonly decimal[][] DropRates =
    [
        [15M, 8M, 3M, 0M, 0M, 0M],       // Low
        [25M, 20M, 12M, 5M, 0M, 0M],     // Medium
        [35M, 30M, 30M, 20M, 8M, 0M],    // High
        [50M, 40M, 40M, 40M, 30M, 25M],  // Elite
        [65M, 55M, 50M, 50M, 55M, 50M]   // Boss
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        DeleteMonsterPartDrops(migrationBuilder, normalized: false);
        InsertMonsterPartDrops(migrationBuilder, normalized: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        DeleteMonsterPartDrops(migrationBuilder, normalized: true);
        InsertMonsterPartDrops(migrationBuilder, normalized: false);
    }

    private static IEnumerable<(int Element, int Threat, int IngredientId, decimal Rate)> GetMonsterPartDrops(bool normalized)
    {
        for (int threat = 0; threat < DropRates.Length; threat++)
        {
            for (int tier = 0; tier < PartTiers.Length; tier++)
            {
                decimal rate = DropRates[threat][tier];

                if (rate <= 0) continue;

                var (start, end) = PartTiers[tier];

                for (int ingredientId = start; ingredientId <= end; ingredientId++)
                {
                    var elements = normalized
                        ? GetNormalizedElements(tier, threat, ingredientId - start)
                        : GetOriginalElements(tier, threat);

                    foreach (int element in elements)
                        yield return (element, threat, ingredientId, rate);
                }
            }
        }
    }

    private static int[] GetOriginalElements(int tier, int threat)
    {
        int start = (tier * 3 + threat) % 6;

        return [start, (start + 1) % 6, (start + 2) % 6];
    }

    private static int[] GetNormalizedElements(int tier, int threat, int ingredientIndex)
    {
        // Preserve the elemental identity of Mythic components.
        if (tier == 5)
        {
            // Recipe order: Fire, Ice, Lightning, Nature, Radiance, Abyssal.
            // Stored enum order: Fire, Lightning, Ice, Nature, Radiance, Abyssal.
            int[] affinities = [0, 2, 1, 3, 4, 5];

            int affinity = affinities[ingredientIndex / 2];

            return ingredientIndex % 2 == 0
                ? [affinity, (affinity + 1) % 6, (affinity + 2) % 6]
                : [affinity, (affinity + 3) % 6, (affinity + 4) % 6];
        }

        // Every adjacent ingredient pair receives complementary affinities.
        // Rotate between pairs and threat levels for additional variety.
        int start = (ingredientIndex / 2 + threat + tier * 3) % 6;
        int offset = ingredientIndex % 2 == 0 ? 0 : 3;

        return
        [
            (start + offset) % 6,
            (start + offset + 1) % 6,
            (start + offset + 2) % 6
        ];
    }

    private static void DeleteMonsterPartDrops(MigrationBuilder migrationBuilder, bool normalized)
    {
        foreach (var drop in GetMonsterPartDrops(normalized))
        {
            migrationBuilder.DeleteData(
                table: "MonsterDrops",
                keyColumns: new[] { "Element", "ThreatLevel", "IngredientId" },
                keyValues: new object[] { drop.Element, drop.Threat, drop.IngredientId });
        }
    }

    private static void InsertMonsterPartDrops(MigrationBuilder migrationBuilder, bool normalized)
    {
        foreach (var drop in GetMonsterPartDrops(normalized))
        {
            migrationBuilder.InsertData(
                table: "MonsterDrops",
                columns: new[] { "Element", "ThreatLevel", "IngredientId", "DropRate" },
                values: new object[] { drop.Element, drop.Threat, drop.IngredientId, drop.Rate });
        }
    }
}
