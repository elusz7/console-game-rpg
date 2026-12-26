using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Analysis;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsoleGame.Diagnostics;

public static class SeedDataIntegrityDiagnostic
{
    private const int MaximumCampaignLevel = 20;
    private const int AuditStages = 9;

    public static void SeedDataIntegrityDiagnosticLoop(IServiceProvider services, int maximumLevel = 30,
        bool failOnErrors = true, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        using var scope = services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<GameContext>();
        var itemDao = scope.ServiceProvider.GetRequiredService<IItemDao>();
        var audit = new SeedDataAudit();

        SeedDataIntegrityReporter.PrintHeader(maximumLevel, db.Database.ProviderName);

        var reporter = new DiagnosticProgressReporter("SeedDataIntegrity", AuditStages, progress);

        reporter.Report($"Maximum level: {maximumLevel} | Database provider: {db.Database.ProviderName} | {AuditStages} audit stages");

        // Stage 1: Database migrations.
        if (db.Database.IsRelational())
        {
            var applied = db.Database.GetAppliedMigrations().ToList();
            var pending = db.Database.GetPendingMigrations().ToList();

            SeedDataIntegrityReporter.PrintMigrations(applied.LastOrDefault(), pending.Count);

            SeedDataIntegrityValidator.ValidateMigrations(audit, pending);

            reporter.Advance($"Database migrations evaluated | {applied.Count} applied | {pending.Count} pending | {audit.Errors.Count} cumulative errors");
        }
        else
        {
            reporter.Advance("Database migration validation skipped: non-relational provider.");
        }

        // Stage 2: Load seed definitions.
        var archetypes = db.Archetypes.AsNoTracking().ToList();
        var skills = db.Skills.AsNoTracking().ToList();
        var monsters = db.Monsters.AsNoTracking().ToList();
        var items = db.Items.AsNoTracking().Where(i => i.IsCore && i.InventoryId == null && i.MonsterId == null).ToList();
        var rooms = db.Rooms.AsNoTracking().ToList();
        var runes = db.Runes.AsNoTracking().ToList();
        var ingredients = db.Ingredients.AsNoTracking().ToList();
        var recipes = db.Recipes.AsNoTracking().Include(r => r.Ingredients).ToList();
        var drops = db.MonsterDrops.AsNoTracking().ToList();

        SeedDataIntegrityReporter.PrintDefinitionCounts(archetypes.Count, skills.Count, monsters.Count,
            items.Count, rooms.Count, runes.Count, ingredients.Count, recipes.Count, drops.Count);

        var totalDefinitions = (long)archetypes.Count + skills.Count + monsters.Count + items.Count +
                               rooms.Count + runes.Count + ingredients.Count + recipes.Count + drops.Count;

        reporter.Advance($"Seed definitions loaded | {totalDefinitions:N0} total definitions");

        // Stage 3: Analyze item availability and seed relationships.
        reporter.Report("Loading level-specific item pools and analyzing seed data...");

        var itemPools = Enumerable.Range(1, maximumLevel)
            .ToDictionary(level => level, itemDao.GetItemsAvailableAtLevel);

        var results = SeedDataIntegrityAnalyzer.Analyze(archetypes, skills, monsters, itemPools,
            ingredients, recipes, drops, rooms, maximumLevel);

        reporter.Advance($"Seed data analysis completed | {itemPools.Count} level-specific item pools");

        // Stage 4: Character validation.
        SeedDataIntegrityValidator.ValidateCharacters(audit, archetypes, skills, monsters, results);

        SeedDataIntegrityReporter.PrintCharacters(results);

        reporter.Advance($"Character audit completed | {archetypes.Count} archetypes | {skills.Count} skills | {monsters.Count} monsters | {audit.Errors.Count} cumulative errors");

        // Stage 5: Item validation.
        SeedDataIntegrityValidator.ValidateItems(audit, items, results);

        SeedDataIntegrityReporter.PrintItems(results);

        reporter.Advance($"Item audit completed | {items.Count} core item definitions | {audit.Errors.Count} cumulative errors");

        // Stage 6: Rune and ingredient economy validation.
        SeedDataIntegrityValidator.ValidateRunes(audit, runes, ingredients, recipes, drops, results);

        SeedDataIntegrityReporter.PrintCrafting(results);

        reporter.Advance($"Crafting audit completed | {runes.Count} runes | {ingredients.Count} ingredients | {recipes.Count} recipes | {drops.Count} drop definitions | {audit.Errors.Count} cumulative errors");

        // Stage 7: Room validation.
        SeedDataIntegrityValidator.ValidateRooms(audit, rooms, results);

        SeedDataIntegrityReporter.PrintRooms(results);

        reporter.Advance($"Room audit completed | {rooms.Count} room definitions | {audit.Errors.Count} cumulative errors");

        // Stage 8: Archetype progression analysis.
        var campaignLevel = Math.Min(maximumLevel, MaximumCampaignLevel);

        reporter.Report($"Evaluating archetype combat and skill progression through level {campaignLevel}...");

        var profileHelper = new DiagnosticArchetypeProfileHelper(itemPools, campaignLevel);

        ArchetypeProgressionDiagnostic.Run(audit, archetypes, skills, profileHelper.GetProductionCombatProfile,
            profileHelper.GetProductionSkillDamage, campaignLevel);

        reporter.Advance($"Archetype progression audit completed | Levels 1-{campaignLevel} | {audit.Errors.Count} cumulative errors");
        
        // Stage 9: Final audit summary.
        SeedDataIntegrityReporter.PrintSummary(audit);

        reporter.Advance($"Audit summary generated | {audit.Errors.Count} total errors");

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Seed data integrity audit stage count mismatch.");

        if (audit.Errors.Count == 0)
        {
            reporter.Report($"All {reporter.Completed} audit stages completed with no validation errors.");
        }
        else
        {
            reporter.Report($"All {reporter.Completed} audit stages completed with {audit.Errors.Count} validation errors. See diagnostic report.");
        }

        if (failOnErrors && audit.Errors.Count > 0)
            throw new InvalidOperationException($"Seed data integrity audit found {audit.Errors.Count} errors. See diagnostic report.");
    }
}