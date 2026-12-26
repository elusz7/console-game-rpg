using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;

namespace ConsoleGame.Diagnostics.Reporting;

public static class SeedDataIntegrityReporter
{
    public static void PrintHeader(int maximumLevel, string? provider) 
    {
        Console.WriteLine("================ SEED DATA INTEGRITY DIAGNOSTIC ================");
        Console.WriteLine($"Read-only definition audit; coverage levels 1-{maximumLevel}; provider={provider}");
    }

    public static void PrintMigrations(string? latest, int pending) => Console.WriteLine($"Latest applied migration: {latest ?? "None"}; pending: {pending}");

    public static void PrintDefinitionCounts(int archetypes, int skills, int monsters, int items, int rooms, int runes, int ingredients, int recipes, int drops)
        => Console.WriteLine($"Archetypes={archetypes}; skills={skills}; monsters={monsters}; core items={items}; rooms={rooms}; runes={runes}; ingredients={ingredients}; recipes={recipes}; drop rows={drops}");

    public static void PrintCharacters(SeedDataIntegrityResults results)
    {
        foreach (var r in results.ArchetypeCoverage)
            Console.WriteLine($"Archetype #{r.Id} {r.Name}: skills={r.SkillCount}; starting resource={r.StartingResource}; recovery={r.Recovery}");
        Console.WriteLine("\nMONSTER AND UNASSIGNED SKILL COVERAGE (eligible templates; not guaranteed assignments)");
        foreach (var r in results.MonsterCoverage)
            Console.WriteLine($"L{r.Level:D2} {r.Threat,-7} templates={r.TemplateCount,4} ordinary={r.Ordinary,4} support={r.Support,4} ultimate={r.Ultimate,4} signature={r.Signature,4}");
    }

    public static void PrintItems(SeedDataIntegrityResults results)
    {
        Console.WriteLine("\nPRODUCTION ITEM POOL COVERAGE");
        foreach (var r in results.ItemCoverage.Where(r => r.Category != "Valuable"))
            Console.WriteLine($"L{r.Level} {r.Category}/{r.Type}: count={r.Count}; highest tier={r.HighestTier}");
    }

    public static void PrintCrafting(SeedDataIntegrityResults results)
    {
        Console.WriteLine("\nINGREDIENT SOURCE COVERAGE (template eligibility, not campaign availability or affordability)");
        foreach (var r in results.IngredientCoverage)
            Console.WriteLine($"#{r.Ingredient.Id} {r.Ingredient.Name} | {r.Ingredient.ComponentType}/{r.Ingredient.EssenceRarity} | drop rows={r.DropCount}; recipes={r.RecipeCount}; source={r.Source}");
        foreach (var r in results.DropCoverage)
            Console.WriteLine($"Drops {r.Element}/{r.Threat}: {r.Count} rows; sum of independent base chances={r.BaseChanceSum:F2}% (not a probability of any drop)");
        Console.WriteLine("\nRECIPE COVERAGE");
        foreach (var r in results.RecipeCoverage.Values.OrderBy(r => r.Id))
            Console.WriteLine($"#{r.Id} {r.Name}: rune=#{r.RuneId}; requirements={r.Requirements}; total quantity={r.TotalQuantity}; missing source IDs={string.Join(", ", r.MissingSourceIds)}");
    }

    public static void PrintRooms(SeedDataIntegrityResults results)
    {
        var map = results.MapCoverage;
        if (map.HasSingleEntrance) Console.WriteLine($"Configured map reachable from entrance: {map.ReachableRoomIds.Count}/{map.TemplateCount} templates.");
    }

    public static void PrintSummary(SeedDataAudit audit)
    {
        foreach (var (section, key, message) in audit.Errors.OrderBy(x => x.Section).ThenBy(x => x.Key))
            Console.WriteLine($"ERROR [{section}] {key}: {message}");
        foreach (var (section, key, message) in audit.Warnings.OrderBy(x => x.Section).ThenBy(x => x.Key))
            Console.WriteLine($"WARNING [{section}] {key}: {message}");
        Console.WriteLine($"\nErrors: {audit.Errors.Count:N0}; warnings: {audit.Warnings.Count:N0}");
        Console.WriteLine(audit.Errors.Count == 0 ? "STRUCTURAL AUDIT PASSED" : "STRUCTURAL AUDIT FAILED");
        Console.WriteLine("================ END SEED DATA INTEGRITY ================");
    }
}
