using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Random;
using ConsoleGameEntities.Models.Items;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRuneProgressionHelper;
using static ConsoleGame.Diagnostics.Reporting.IngredientEconomyReporter;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class IngredientEconomyDiagnostic
{
    public static void IngredientEconomyDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null,
        AdaptiveProgressionOptions? adaptiveOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        adaptiveOptions ??= new();
        adaptiveOptions.Validate();

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IMonsterFactory>();
        var dropDao = provider.GetRequiredService<IMonsterDropDao>();
        var ingredients = provider.GetRequiredService<IIngredientDao>().GetAllIngredients();
        var recipes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes();
        var crafting = provider.GetRequiredService<ICraftingService>();
        var runeCatalog = new DiagnosticRuneRecipeCatalog(recipes, ingredients);

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore).OrderBy(a => a.Id).ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        // Preserve the existing synthetic Adaptive player archetype.
        var archetype = archetypes[0];

        // Shared reference profiles are independent of crafting strategy.
        var scalingProfiles = Enumerable.Range(1, maximumLevel)
            .ToDictionary(level => level, level => CreateReferenceProfile(archetypes, level));

        foreach (var profile in scalingProfiles.Values)
            profile.Validate();

        var elements = Enum.GetValues<ElementType>();
        var threats = Enum.GetValues<ThreatLevel>();

        var random = new System.Random(selectionSeed);

        var drops = (from element in elements
                     from threat in threats
                     select (Element: element, Threat: threat))
            .ToDictionary(k => k, k => dropDao.GetDropsByElementTypeAndThreatLevel(k.Element, k.Threat));

        foreach (var drop in drops.Values.SelectMany(entries => entries))
        {
            if (drop.DropRate is < 0M or > 100M)
                throw new InvalidOperationException($"Invalid ingredient drop rate: {drop.IngredientId}.");
        }

        var baseline = Enumerable.Range(0, maximumLevel + 1)
            .Select(_ => new IngredientEconomyStats()).ToArray();

        var active = Enumerable.Range(0, maximumLevel + 1)
            .Select(_ => new IngredientEconomyStats()).ToArray();

        var adaptive = Enumerable.Range(0, maximumLevel + 1)
            .Select(_ => new IngredientEconomyStats()).ToArray();

        var combinations = CreateSpecializations(elements);

        if (combinations.Count == 0 || combinations.Count != checked(elements.Length * (elements.Length - 1)) ||
            combinations.Distinct().Count() != combinations.Count || combinations.Any(c => c.Weapon == c.Armor))
            throw new InvalidOperationException("Invalid ingredient economy specialization coverage.");

        PrintHeader(iterations, maximumLevel, selectionSeed, ingredients.Count,
            recipes.Count, drops.Values.Sum(x => x.Count), combinations.Count,
            adaptiveOptions.MaxCraftsPerOperation, archetype.Name);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine($"Core archetypes contributing to scaling: {archetypes.Count}");
        Console.WriteLine("Monster populations and ingredient drops are matched across all three strategies.");

        var reporter = new DiagnosticProgressReporter("IngredientEconomy", iterations, progress, Math.Max(1, iterations / 100));

        reporter.Report($"{iterations:N0} matched campaigns | {maximumLevel} floors | Baseline / Dual-element / Adaptive | {combinations.Count} specializations");

        long completedFloors = 0;
        long matchedDrops = 0;

        for (var i = 0; i < iterations; i++)
        {
            var specialization = combinations[i % combinations.Count];

            var progression = new RuneProgressionState
            {
                WeaponElement = specialization.Weapon,
                ArmorElement = specialization.Armor,
                PreferWeapon = true
            };

            var candidates = GetSpecializedRecipes(recipes, progression);

            var raw = NewPlayer();
            var player = NewPlayer();
            var adaptivePlayer = NewAdaptivePlayer(archetype, unchecked(selectionSeed * 397 ^ i * 7919));

            var previouslyFullyRuned = false;

            for (var level = 1; level <= maximumLevel; level++)
            {
                progression.CraftedThisFloor = false;

                var scalingProfile = scalingProfiles[level];

                // Generate one population shared by all three crafting strategies.
                var population = factory.GenerateMonsters(level, true, level * 5, scalingProfile);

                if (population.Count == 0)
                    throw new InvalidOperationException($"Campaign {i + 1}, level {level}: empty ingredient population.");

                var b = baseline[level];
                var a = active[level];
                var d = adaptive[level];

                while (adaptivePlayer.Level < level)
                    adaptivePlayer.LevelUp();

                b.BeginFloor(raw, population.Count);
                a.BeginFloor(player, population.Count);
                d.BeginFloor(adaptivePlayer, population.Count);

                foreach (var monster in population)
                {
                    var affinity = monster.Affinity;
                    
                    foreach (var drop in drops[(affinity, monster.ThreatLevel)])
                    {
                        // Keep the production probability boundary and a single shared RNG roll.
                        if (!IngredientDropCalculator.IsSuccessfulDrop(
                                (double)drop.DropRate, monster.Level, random.NextDouble()))
                            continue;

                        raw.AddIngredient(drop.Ingredient, 1);
                        player.AddIngredient(drop.Ingredient, 1);
                        adaptivePlayer.AddIngredient(drop.Ingredient, 1);

                        b.RecordDrop(drop.Ingredient);
                        a.RecordDrop(drop.Ingredient);
                        d.RecordDrop(drop.Ingredient);
                        matchedDrops = checked(matchedDrops + 1);
                    }
                }

                var result = ManageRuneAcquisition(player, crafting, candidates, ingredients,
                    progression, traceCombat: false, fuseBeforeCrafting: false, catalog: runeCatalog);

                a.RecordProgression(result);

                b.RecordInventory(raw, candidates, progression);
                a.RecordInventory(player, candidates, progression);

                // Fresh counters for this floor; the existing Adaptive helper owns all crafting decisions.
                var adaptiveStats = new CombatEnduranceStats();

                ManageAdaptiveRunes(adaptivePlayer, crafting, recipes, ingredients, adaptiveStats, adaptiveOptions, traceCombat: false, investmentContext: null, catalog: runeCatalog);

                d.RecordAdaptiveProgression(adaptiveStats, adaptiveOptions.MaxCraftsPerOperation);
                d.RecordInventory(adaptivePlayer, recipes, progression: null);

                var fullyRuned = d.RecordAdaptiveEquipment(adaptivePlayer);

                if (fullyRuned && !previouslyFullyRuned)
                {
                    d.FirstFullyRuned++;
                    previouslyFullyRuned = true;
                }

                adaptivePlayer.ClearActionItems();
                completedFloors = checked(completedFloors + 1);
            }

            reporter.Advance($"Campaign {i + 1}/{iterations} | Weapon: {specialization.Weapon} | Armor: {specialization.Armor} | {maximumLevel} floors | 3 strategies");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Ingredient economy campaign count mismatch.");

        reporter.Report("Campaign simulations completed. Validating all three strategies...");

        IngredientEconomyValidator.Validate(baseline, active, iterations, maximumLevel, adaptive, adaptiveOptions.MaxCraftsPerOperation);

        if (completedFloors != checked((long)iterations * maximumLevel) ||
            baseline.Sum(row => (long)row.Drops) != matchedDrops ||
            active.Sum(row => (long)row.Drops) != matchedDrops ||
            adaptive.Sum(row => (long)row.Drops) != matchedDrops)
            throw new InvalidOperationException("Ingredient economy matched workload does not reconcile.");

        Print("BASELINE — NO CRAFTING", baseline, iterations, ingredients);
        Print("ACTIVE — DUAL-ELEMENT CRAFTING", active, iterations, ingredients);

        Print("ADAPTIVE — EQUIPMENT-AWARE CRAFTING", adaptive, iterations, ingredients, adaptive: true);
        PrintAdaptiveComparison(active, adaptive, iterations);

        PrintFooter();

        reporter.Report($"{completedFloors:N0} matched floors | {matchedDrops:N0} successful drops per strategy");

        reporter.Report($"All {reporter.Completed:N0} matched campaigns completed and passed validation.");
    }

    private static Player NewAdaptivePlayer(Archetype archetype, int seed)
    {
        // Fixed, artificial equipment: no starter runes, no merchant or combat RNG.
        var random = new EnchantmentSuccessRandom(seed);

        var player = new Player(random)
        {
            Name = "Adaptive ingredient diagnostic",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();
        player.Inventory.Capacity = 1000000M;

        var weapon = new Weapon(random)
        {
            Name = "Diagnostic weapon",
            ItemType = "Weapon",
            RequiredLevel = 1,
            DamageType = DamageType.Hybrid,
            AttackPower = 1,
            Durability = Item.MAX_DURABILITY,
            Weight = 1,
            Value = 1
        };

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        foreach (var slot in Enum.GetValues<ArmorType>())
        {
            var armor = new Armor(random)
            {
                Name = $"Diagnostic {slot}",
                ItemType = "Armor",
                RequiredLevel = 1,
                ArmorType = slot,
                DefensePower = 1,
                Resistance = 1,
                Durability = Item.MAX_DURABILITY,
                Weight = 1,
                Value = 1
            };

            player.Inventory.AddItem(armor);
            player.Equip(armor);
        }

        player.ClearActionItems();

        return player;
    }

    private static Player NewPlayer()
    {
        return new Player
        {
            Name = "Ingredient diagnostic",
            Inventory = new Inventory()
        };
    }

    private static List<(ElementType Weapon, ElementType Armor)> CreateSpecializations(ElementType[] elements)
    {
        var combinations = new List<(ElementType Weapon, ElementType Armor)>();

        for (var i = 0; i < elements.Length * (elements.Length - 1); i++)
        {
            var weapon = elements[i % elements.Length];
            var alternatives = elements.Where(e => e != weapon).ToArray();

            var armor = alternatives[(i / elements.Length) % alternatives.Length];

            combinations.Add((weapon, armor));
        }

        return combinations;
    }
}