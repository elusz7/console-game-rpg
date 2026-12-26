using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats.Items;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Reporting.ConsumableProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.ConsumableProgressionValidator;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class ConsumableProgressionDiagnostic
{
    private static readonly int[] Deficits = [25, 50, 75, 100];

    public static void ConsumableProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var dao = provider.GetRequiredService<IItemDao>();
        var factory = provider.GetRequiredService<IItemFactory>();

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore)
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        var random = new System.Random(selectionSeed);
        var types = Enum.GetValues<ConsumableType>();
        var levels = Enumerable.Range(1, maximumLevel).ToArray();

        var pools = levels.ToDictionary(l => l, l => dao.GetItemsAvailableAtLevel(l).OfType<Consumable>().ToList());

        var core = dao.GetAllItems().OfType<Consumable>()
            .Where(c => c is { IsCore: true, RequiredLevel: >= 1 } && c.RequiredLevel <= maximumLevel)
            .ToList();

        PrintHeader(iterations, maximumLevel, selectionSeed);

        var exactTierGroups = core.Select(c => (c.RequiredLevel, c.ConsumableType)).Distinct().Count();
        var totalIterations = checked((exactTierGroups + levels.Length) * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        var reporter = new DiagnosticProgressReporter("ConsumableProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{exactTierGroups} exact-tier groups | {levels.Length} levels | {archetypes.Count} archetypes | {types.Length} consumable types | {totalIterations:N0} sampling iterations");

        reporter.Report("Evaluating exact consumable tiers...");

        EvaluateExactTiers(core, iterations, random, reporter);

        reporter.Report("Exact-tier evaluation completed. Evaluating level progression...");

        // Independent player progression paths per archetype and iteration.
        var players = archetypes.Select(a => Enumerable.Range(0, iterations).Select(_ =>
        {
            var p = new Player
            {
                Name = $"Diagnostic {a.Name}",
                ArchetypeId = a.Id,
                Archetype = a.CreateRuntimeArchetype(1)
            };

            p.Initialize();

            return p;
        }).ToArray()).ToArray();

        foreach (var level in levels)
        {
            Console.WriteLine($"\n================ LEVEL {level:D2} ================");

            var itemRows = new Dictionary<(ConsumableType Type, string Profile), ConsumableItemStats>();
            var useRows = new Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats>();
            var stocks = types.ToDictionary(t => t, _ => new ConsumableStockStats());

            var candidates = BuildCandidates(level, types, pools);

            for (var i = 0; i < iterations; i++)
            {
                var currentPlayers = players.Select(group => group[i]).ToList();

                foreach (var player in currentPlayers)
                {
                    while (player.Level < level)
                        player.LevelUp();
                }

                foreach (var (key, templates) in candidates)
                {
                    var template = PickItem(templates, random);

                    if (template == null)
                        continue;

                    var consumable = GenerateConsumable(template);

                    Get(itemRows, key).Add(consumable);

                    EvaluateRestoration(consumable, key.Profile, currentPlayers, useRows);
                }

                EvaluateMerchantStock(factory, level, types, candidates, stocks);
                
                reporter.Advance($"Level progression | L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations}");
            }

            ValidateLevel(level, iterations, candidates, itemRows, useRows, stocks);

            PrintItems(level, itemRows);
            PrintUses(useRows);
            PrintEfficiency(useRows);
            PrintStocks(stocks);

            Console.WriteLine($"\nLevel {level:D2} validation: PASSED");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Consumable progression iteration count mismatch.");

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} sampling iterations completed and passed validation.");
    }

    private static void EvaluateExactTiers(List<Consumable> core, int iterations, System.Random random,
        DiagnosticProgressReporter reporter)
    {
        PrintExactTierHeader();

        var groups = core.GroupBy(c => (c.RequiredLevel, c.ConsumableType))
            .OrderBy(g => g.Key.RequiredLevel)
            .ThenBy(g => g.Key.ConsumableType);

        foreach (var group in groups)
        {
            var templates = group.ToList();
            var stats = new ConsumableItemStats();

            for (var i = 0; i < iterations; i++)
            {
                var template = PickItem(templates, random)
                               ?? throw new InvalidOperationException("Missing consumable template.");

                stats.Add(GenerateConsumable(template));

                reporter.Advance($"Exact tier | L{group.Key.RequiredLevel:D2} | {group.Key.ConsumableType} | Iteration {i + 1}/{iterations}");
            }

            stats.Validate(iterations);

            PrintItem(group.Key.RequiredLevel, group.Key.ConsumableType, templates.Count.ToString(), stats);
        }
    }

    private static Dictionary<(ConsumableType Type, string Profile), List<Consumable>> BuildCandidates(
        int level, IEnumerable<ConsumableType> types, Dictionary<int, List<Consumable>> pools)
    {
        var candidates = new Dictionary<(ConsumableType Type, string Profile), List<Consumable>>();

        foreach (var type in types)
        {
            var available = pools[level].Where(c => c.ConsumableType == type).ToList();

            candidates[(type, "Current")] = HighestTier(available);
            candidates[(type, "Random")] = available;
            candidates[(type, "Lagged")] = pools[Math.Max(1, level - GEAR_LAG)]
                .Where(c => c.ConsumableType == type)
                .ToList();

            Console.WriteLine(
                $"{type}: eligible templates={available.Count}; tiers={string.Join(",", available.Select(c => c.RequiredLevel).Distinct().OrderBy(x => x))}; exact-level templates={available.Count(c => c.RequiredLevel == level)}");
        }

        return candidates;
    }

    private static void EvaluateRestoration(Consumable consumable, string profile, List<Player> players,
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> rows)
    {
        ValidateConsumable(consumable, consumable.ConsumableType);
        var price = PricePerCharge(consumable);
        ArgumentOutOfRangeException.ThrowIfNegative(price);

        foreach (var pct in Deficits)
        {
            if (consumable.ConsumableType == ConsumableType.Durability)
            {
                EvaluateDurability(consumable, profile, pct, price, rows);
                continue;
            }

            foreach (var player in players)
                EvaluatePlayerRestoration(player, consumable, profile, pct, price, rows);
        }
    }

    private static void EvaluateDurability(Consumable consumable, string profile, int pct, decimal price,
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> rows)
    {
        var missing = Missing(Item.MAX_DURABILITY, pct, minimumRemaining: 1);

        Item[] equipment =
        [
            new Weapon { Name = "Diagnostic weapon" },
            new Armor { Name = "Diagnostic armor" }
        ];

        foreach (var gear in equipment)
        {
            gear.Durability = Item.MAX_DURABILITY - missing;

            var result = RestoreDurability(gear, CopyConsumable(consumable));
            ValidateRestoration(result, ConsumableType.Durability, Item.MAX_DURABILITY, missing);
            var target = gear is Weapon ? "Weapon" : "Armor";

            Get(rows, (ConsumableType.Durability, profile, target, pct)).Add(result, price);
        }
    }

    private static void EvaluatePlayerRestoration(Player player, Consumable consumable, string profile,
        int pct, decimal price,
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> rows)
    {
        var type = consumable.ConsumableType;

        var capacity = type switch
        {
            ConsumableType.Health => player.MaxHealth,
            ConsumableType.Resource => player.Archetype.MaxResource,
            _ => throw new InvalidOperationException("Unsupported player consumable type.")
        };

        var missing = Missing(capacity, pct, type == ConsumableType.Health ? 1 : 0);

        if (missing == 0)
            return;

        ConsumableUseResult result;

        try
        {
            if (type == ConsumableType.Health)
            {
                player.CurrentHealth = capacity - missing;

                result = RestoreHealth(player, CopyConsumable(consumable));
            }
            else
            {
                player.Archetype.InitializeResource();
                player.Archetype.UseResource(missing);

                result = RestoreResource(player, CopyConsumable(consumable));
            }

            ValidateRestoration(result, type, capacity, missing);
            var recovery = type == ConsumableType.Resource ? player.Archetype.RecoveryRate : 0;

            Get(rows, (type, profile, player.Archetype.Name, pct)).Add(result, price, recovery);
        }
        finally
        {
            if (type == ConsumableType.Health)
                player.CurrentHealth = capacity;
            else
                player.Archetype.InitializeResource();

            player.ClearActionItems();
        }
    }

    private static void ValidateRestoration(ConsumableUseResult result, ConsumableType type, int capacity, int missing)
    {
        result.Validate();
        if (result.Capacity != capacity || result.Deficit != missing)
            throw new InvalidOperationException("Consumable benchmark restoration does not match its requested deficit.");

        // Existing progression scenarios do not apply healing-reduction effects.
        // Repair and resource restoration are integral; effect-free health charges are also integral.
        if (result.PowerPreventedByEffects != 0M || result.RoundingAdjustment != 0M)
            throw new InvalidOperationException($"Unexpected prevention or rounding in the effect-free {type} benchmark.");
    }

    private static void EvaluateMerchantStock(IItemFactory factory, int level, IEnumerable<ConsumableType> types,
        Dictionary<(ConsumableType Type, string Profile), List<Consumable>> candidates,
        Dictionary<ConsumableType, ConsumableStockStats> stocks)
    {
        var stock = factory.CreateMerchantItems(level).OfType<Consumable>().ToList();

        foreach (var type in types)
        {
            var top = candidates[(type, "Current")];
            var highest = top.Select(c => c.RequiredLevel).DefaultIfEmpty(0).Max();

            stocks[type].Add(stock.Where(c => c.ConsumableType == type).ToList(), highest);
        }
    }
}