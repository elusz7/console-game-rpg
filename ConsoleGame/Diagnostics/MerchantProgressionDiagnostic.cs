using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Reporting.MerchantProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.MerchantProgressionValidator;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticMerchantSamplingHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class MerchantProgressionDiagnostic
{
    private static readonly decimal[] BudgetMultipliers = [10M, 20M, 40M];

    public static void MerchantProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, int maximumRefreshes = 3, int repeatPurchases = 5,
        Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        if (maximumRefreshes is < 0 or > 10)
            throw new ArgumentOutOfRangeException(nameof(maximumRefreshes));

        if (repeatPurchases is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(repeatPurchases));

        using var scope = services.CreateScope();

        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IItemFactory>();
        var dao = provider.GetRequiredService<IItemDao>();
        var randomProvider = provider.GetRequiredService<IRandomProvider>();

        var random = new System.Random(selectionSeed);
        var needs = CreateNeeds();

        if (needs.Count == 0 || needs.Select(n => n.Name).Distinct().Count() != needs.Count)
            throw new InvalidOperationException("Invalid merchant need definitions.");

        PrintHeader(iterations, maximumLevel, selectionSeed, maximumRefreshes, repeatPurchases);

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        var reporter = new DiagnosticProgressReporter("MerchantProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {needs.Count} merchant needs | {BudgetMultipliers.Length} budget profiles | {maximumRefreshes} maximum refreshes | {repeatPurchases} repeated purchases | {totalIterations:N0} sampling iterations");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var pool = dao.GetItemsAvailableAtLevel(level).ToList();

            var highest = needs.ToDictionary(n => n.Name, n => n.HighestTier(pool));

            var budgets = BudgetMultipliers.Select(multiplier => multiplier * level).ToArray();

            if (budgets.Any(b => b <= 0M) || budgets.Distinct().Count() != budgets.Length)
                throw new InvalidOperationException($"Level {level}: invalid merchant budget profiles.");

            var stats = new MerchantProgressionStats(needs, budgets, maximumRefreshes);

            for (var i = 0; i < iterations; i++)
            {
                EvaluateStockAndSearches(factory, randomProvider, level, maximumRefreshes,
                    needs, highest, budgets, stats);

                EvaluateTargetedRestock(factory, randomProvider, random, level,
                    needs, highest, stats);

                EvaluateHealthPurchases(factory, randomProvider, level, repeatPurchases, stats);

                EvaluateGifts(factory, level, stats);

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations} | {needs.Count} merchant needs | {pool.Count} eligible templates");
            }

            ValidateLevel(level, iterations, maximumRefreshes, repeatPurchases, needs, budgets, highest, stats);

            PrintLevel(level, pool, needs, highest, budgets, repeatPurchases, stats);

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Merchant progression iteration count mismatch.");

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} merchant sampling iterations completed and passed validation.");
    }

    private static void EvaluateStockAndSearches(IItemFactory factory, IRandomProvider randomProvider,
        int level, int maximumRefreshes, List<MerchantNeed> needs,
        Dictionary<string, int> highest, decimal[] budgets, MerchantProgressionStats stats)
    {
        var floor = NewFloor(factory, randomProvider, level);

        var (offers, fees) = SampleRefreshSequence(floor, maximumRefreshes);

        if (offers.Count != maximumRefreshes + 1 || fees.Count != maximumRefreshes || fees.Any(f => f < 0))
            throw new InvalidOperationException($"Level {level}: invalid merchant refresh sequence.");

        if (offers.SelectMany(stock => stock).Any(item => item.GetBuyPrice() < 0M))
            throw new InvalidOperationException($"Level {level}: negative merchant offer price.");

        var initial = new MerchantStockSnapshot(offers[0]);

        stats.RecordInitialStock(initial, needs, highest, level);
        stats.RecordRefreshFees(fees);

        foreach (var need in needs)
        {
            bool Desired(Item item) => need.IsDesired(item, highest[need.Name]);

            var availability = GetCumulativeAvailability(offers, Desired);

            stats.RecordAvailability(need.Name, availability);

            foreach (var budget in budgets)
            {
                var result = Search(offers, fees, Desired, budget);

                result.Validate();
                stats.Searches[(need.Name, budget)].Add(result);
            }
        }
    }

    private static void EvaluateTargetedRestock(IItemFactory factory, IRandomProvider randomProvider,
        System.Random random, int level, List<MerchantNeed> needs,
        Dictionary<string, int> highest, MerchantProgressionStats stats)
    {
        foreach (var need in needs)
        {
            var floor = NewFloor(factory, randomProvider, level);

            var candidates = floor.Merchant.GetMerchantItems().Where(need.Matches).ToList();

            var purchased = PickItem(candidates, random);

            if (purchased == null)
                continue;

            var result = PurchaseAndRestock(floor, purchased);

            stats.Restock[need.Name].Add(result, need, level, highest[need.Name]);
        }
    }

    private static void EvaluateHealthPurchases(IItemFactory factory, IRandomProvider randomProvider,
        int level, int repeatPurchases, MerchantProgressionStats stats)
    {
        var floor = NewFloor(factory, randomProvider, level);

        var result = PurchaseChain(floor, ConsumableType.Health, repeatPurchases);

        stats.HealthPurchases.Add(result);
    }

    private static void EvaluateGifts(IItemFactory factory, int level, MerchantProgressionStats stats)
    {
        foreach (var type in stats.Gifts.Keys)
        {
            var gifts = factory.GetMerchantGifts(type, level);

            stats.RecordGift(type, gifts, level);
        }
    }
}