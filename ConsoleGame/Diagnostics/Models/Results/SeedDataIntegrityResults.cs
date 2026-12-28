using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Results;

public enum IngredientSource { None, Direct, Transmutation }

public sealed record ArchetypeSeedCoverage(int Id, string Name, int SkillCount, int StartingResource, int Recovery);
public sealed record MonsterSeedCoverage(int Level, ThreatLevel Threat, int TemplateCount, int Ordinary, int Support, int Ultimate, int Signature);
public sealed record ItemSeedCoverage(int Level, string Category, string Type, int Count, int HighestTier);
public sealed record IngredientSeedCoverage(Ingredient Ingredient, int DropCount, int RecipeCount, IngredientSource Source);
public sealed record DropSeedCoverage(ElementType Element, ThreatLevel Threat, int Count, decimal BaseChanceSum, IReadOnlySet<int> IngredientIds);
public sealed record RecipeSeedCoverage(int Id, string Name, int RuneId, int Requirements, long TotalQuantity, IReadOnlyList<int> MissingSourceIds);
public sealed record MapSeedCoverage(bool HasSingleEntrance, int TemplateCount, IReadOnlySet<int> ReachableRoomIds);

public sealed record SeedDataIntegrityResults(
    IReadOnlyList<ArchetypeSeedCoverage> ArchetypeCoverage,
    IReadOnlyList<MonsterSeedCoverage> MonsterCoverage,
    IReadOnlySet<int> EligibleUnassignedSkillIds,
    IReadOnlyList<ItemSeedCoverage> ItemCoverage,
    IReadOnlyList<IngredientSeedCoverage> IngredientCoverage,
    IReadOnlyList<DropSeedCoverage> DropCoverage,
    IReadOnlyDictionary<int, RecipeSeedCoverage> RecipeCoverage,
    MapSeedCoverage MapCoverage);