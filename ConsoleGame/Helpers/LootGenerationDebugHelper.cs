using ConsoleGame.Factories;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class LootGenerationDebugHelper(ILogger<LootGenerationDebugHelper> logger)
{
    private readonly ILogger<LootGenerationDebugHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public void LootDiagnosticLoop(ItemFactory itemFactory, int iterations = 100)
    {
        ArgumentNullException.ThrowIfNull(itemFactory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        _logger.LogInformation("Starting loot generation diagnostics. Floors: {FloorCount}, Iterations per floor: {IterationCount}", 20, iterations);
        
        for (int level = 1; level <= 20; level++)
        {
            var numMonsters = MonsterFactory.GetCampaignMonsterCount(level);

            // Generated monetary values.
            decimal totalTargetValuableValue = 0M;
            decimal totalActualValuableValue = 0M;
            decimal totalEquipmentValue = 0M;
            decimal totalConsumableValue = 0M;
            decimal totalLootValue = 0M;

            // Potential resale income.
            decimal totalSellValue = 0M;
            decimal totalEquipmentSellValue = 0M;
            decimal totalConsumableSellValue = 0M;
            decimal totalValuableSellValue = 0M;

            // Loot quantities.
            int totalLoot = 0;
            int totalValuables = 0;
            int totalWeapons = 0;
            int totalArmor = 0;
            int totalConsumables = 0;
            int totalCursed = 0;

            // Item level progression.
            long totalItemLevels = 0;
            long totalEquipmentLevels = 0;
            long totalWeaponLevels = 0;
            long totalArmorLevels = 0;
            long totalConsumableLevels = 0;
            long totalValuableLevels = 0;

            // Allocation shortfalls.
            int minimumCountShortfalls = 0;
            int equipmentAllocationShortfalls = 0;
            int consumableAllocationShortfalls = 0;
            int valuableAllocationShortfalls = 0;

            int totalMissingEquipment = 0;
            int totalMissingConsumables = 0;
            int totalMissingValuables = 0;

            // Budget and generation diagnostics.
            int budgetOvershoots = 0;
            int hardBudgetViolations = 0;
            int noEquipmentDrops = 0;
            int noWeaponDrops = 0;
            int noArmorDrops = 0;
            int noConsumableDrops = 0;
            int emptyLootResults = 0;

            var minimumLootCount = (int)Math.Ceiling(numMonsters * ItemFactory.MINIMUM_LOOT_COVERAGE);
            var allocations = ItemFactory.CalculateLootAllocations(minimumLootCount);

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                var targetValuableValue = itemFactory.CalculateValuableBudget(level, numMonsters, true);

                // Use the same randomized budget for generation and diagnostic comparisons.
                var loot = itemFactory.GenerateLoot(level, numMonsters, true, targetValuableValue);

                var weapons = loot.OfType<Weapon>().ToList();
                var armors = loot.OfType<Armor>().ToList();
                var consumables = loot.OfType<Consumable>().ToList();
                var valuables = loot.OfType<Valuable>().ToList();
                var equipment = weapons.Cast<Item>().Concat(armors).ToList();

                // Calculate generated values.
                var actualValuableValue =
                    valuables.Sum(item => item.Value);

                var actualEquipmentValue =
                    equipment.Sum(item => item.Value);

                var actualConsumableValue =
                    consumables.Sum(item => item.Value);

                totalTargetValuableValue +=
                    targetValuableValue;

                totalActualValuableValue +=
                    actualValuableValue;

                totalEquipmentValue +=
                    actualEquipmentValue;

                totalConsumableValue +=
                    actualConsumableValue;

                totalLootValue +=
                    loot.Sum(item => item.Value);

                // Calculate potential resale income.
                var equipmentSellValue = equipment.Sum(item => item.GetSellPrice());
                var consumableSellValue = consumables.Sum(item => item.GetSellPrice());
                var valuableSellValue = valuables.Sum(item => item.GetSellPrice());

                totalEquipmentSellValue += equipmentSellValue;
                totalConsumableSellValue += consumableSellValue;
                totalValuableSellValue += valuableSellValue;
                totalSellValue += equipmentSellValue + consumableSellValue + valuableSellValue;

                // Track generated quantities.
                totalLoot += loot.Count;
                totalWeapons += weapons.Count;
                totalArmor += armors.Count;
                totalConsumables += consumables.Count;
                totalValuables += valuables.Count;

                totalCursed += loot
                    .OfType<ICursable>()
                    .Count(item => item.IsCursed());

                // Track level progression.
                totalItemLevels += loot.Sum(item => (long)item.RequiredLevel);

                totalEquipmentLevels += equipment.Sum(item => (long)item.RequiredLevel);

                totalWeaponLevels += weapons.Sum(item => (long)item.RequiredLevel);

                totalArmorLevels += armors.Sum(item => (long)item.RequiredLevel);

                totalConsumableLevels += consumables.Sum(item => (long)item.RequiredLevel);

                totalValuableLevels += valuables.Sum(item => (long)item.RequiredLevel);

                // Check allocation targets.
                if (equipment.Count < allocations.Equipment)
                {
                    equipmentAllocationShortfalls++;

                    totalMissingEquipment +=
                        allocations.Equipment - equipment.Count;
                }

                if (consumables.Count < allocations.Consumables)
                {
                    consumableAllocationShortfalls++;

                    totalMissingConsumables +=
                        allocations.Consumables - consumables.Count;
                }

                if (valuables.Count < allocations.Valuables)
                {
                    valuableAllocationShortfalls++;

                    totalMissingValuables +=
                        allocations.Valuables - valuables.Count;
                }

                if (loot.Count < minimumLootCount)
                    minimumCountShortfalls++;

                // Only valuables are subject to the budget.
                if (actualValuableValue > targetValuableValue)
                    budgetOvershoots++;

                if (actualValuableValue >
                    targetValuableValue * ItemFactory.MAXIMUM_BUDGET_MULTIPLIER)
                {
                    hardBudgetViolations++;
                }

                // Track missing loot categories.
                if (equipment.Count == 0)
                    noEquipmentDrops++;

                if (weapons.Count == 0)
                    noWeaponDrops++;

                if (armors.Count == 0)
                    noArmorDrops++;

                if (consumables.Count == 0)
                    noConsumableDrops++;

                if (loot.Count == 0)
                    emptyLootResults++;
            }

            // Average quantities and coverage.
            var averageLoot = (decimal)totalLoot / iterations;
            var averageCoverage = averageLoot / numMonsters * 100M;
            var valuableBudgetUtilization = totalTargetValuableValue > 0M ? totalActualValuableValue / totalTargetValuableValue * 100M : 0M;

            var totalEquipment = totalWeapons + totalArmor;

            // Average item levels.
            var averageItemLevel = totalLoot > 0 ? (decimal)totalItemLevels / totalLoot : 0M;
            var averageEquipmentLevel = totalEquipment > 0 ? (decimal)totalEquipmentLevels / totalEquipment : 0M;
            var averageWeaponLevel = totalWeapons > 0 ? (decimal)totalWeaponLevels / totalWeapons : 0M;
            var averageArmorLevel = totalArmor > 0 ? (decimal)totalArmorLevels / totalArmor : 0M;
            var averageConsumableLevel = totalConsumables > 0 ? (decimal)totalConsumableLevels / totalConsumables : 0M;
            var averageValuableLevel = totalValuables > 0 ? (decimal)totalValuableLevels / totalValuables : 0M;

            // Percentage of potential sale income coming from each category.
            var valuableIncomeShare = totalSellValue > 0M ? totalValuableSellValue / totalSellValue * 100M : 0M;
            var equipmentIncomeShare = totalSellValue > 0M ? totalEquipmentSellValue / totalSellValue * 100M : 0M;
            var consumableIncomeShare = totalSellValue > 0M ? totalConsumableSellValue / totalSellValue * 100M : 0M;
            
                // Monetary values.
                _logger.LogInformation("Floor {FloorLevel} loot valuation. Monsters: {MonsterCount}, Target valuable budget: {TargetValuableBudget:F2}, Actual valuable value: {ActualValuableValue:F2}, Budget utilization: {BudgetUtilization:F2}%, Equipment value: {EquipmentValue:F2}, Consumable value: {ConsumableValue:F2}, Total loot value: {TotalLootValue:F2}",
                    level, numMonsters, totalTargetValuableValue / iterations, totalActualValuableValue / iterations, valuableBudgetUtilization, totalEquipmentValue / iterations, totalConsumableValue / iterations, totalLootValue / iterations);

                // Potential resale income.
                _logger.LogInformation("Floor {FloorLevel} potential resale income. Total: {TotalSellValue:F2}, Valuables: {ValuableSellValue:F2}, Equipment: {EquipmentSellValue:F2}, Consumables: {ConsumableSellValue:F2}, Valuable income share: {ValuableIncomeShare:F2}%, Equipment income share: {EquipmentIncomeShare:F2}%, Consumable income share: {ConsumableIncomeShare:F2}%",
                    level, totalSellValue / iterations, totalValuableSellValue / iterations, totalEquipmentSellValue / iterations, totalConsumableSellValue / iterations, valuableIncomeShare, equipmentIncomeShare, consumableIncomeShare);

                // Loot quantities.
                _logger.LogInformation("Floor {FloorLevel} loot composition. Average loot: {AverageLoot:F2}, Coverage: {AverageCoverage:F2}%, Valuables: {AverageValuables:F2}, Weapons: {AverageWeapons:F2}, Armor: {AverageArmor:F2}, Consumables: {AverageConsumables:F2}, Cursed: {AverageCursed:F2}",
                    level, averageLoot, averageCoverage, (decimal)totalValuables / iterations, (decimal)totalWeapons / iterations, (decimal)totalArmor / iterations, (decimal)totalConsumables / iterations, (decimal)totalCursed / iterations);

                // Allocation targets.
                _logger.LogInformation("Floor {FloorLevel} allocation targets. Minimum loot: {MinimumLootCount}, Equipment: {TargetEquipmentCount}, Consumables: {TargetConsumableCount}, Valuables: {TargetValuableCount}",
                    level, minimumLootCount, allocations.Equipment, allocations.Consumables, allocations.Valuables);

                // Allocation shortfalls.
                _logger.LogInformation("Floor {FloorLevel} allocation shortfalls across {Iterations} simulations. Minimum loot: {MinimumCountShortfalls}, Equipment: {EquipmentShortfalls}, Consumables: {ConsumableShortfalls}, Valuables: {ValuableShortfalls}, Average missing equipment: {AverageMissingEquipment:F2}, Average missing consumables: {AverageMissingConsumables:F2}, Average missing valuables: {AverageMissingValuables:F2}",
                    level, iterations, minimumCountShortfalls, equipmentAllocationShortfalls, consumableAllocationShortfalls, valuableAllocationShortfalls, (decimal)totalMissingEquipment / iterations, (decimal)totalMissingConsumables / iterations, (decimal)totalMissingValuables / iterations);
                
                // Level progression.
                _logger.LogInformation("Floor {FloorLevel} item progression. Average item level: {AverageItemLevel:F2}, Equipment: {AverageEquipmentLevel:F2}, Weapons: {AverageWeaponLevel:F2}, Armor: {AverageArmorLevel:F2}, Consumables: {AverageConsumableLevel:F2}, Valuables: {AverageValuableLevel:F2}",
                    level, averageItemLevel, averageEquipmentLevel, averageWeaponLevel, averageArmorLevel, averageConsumableLevel, averageValuableLevel);

                // Budget enforcement.
                _logger.LogInformation("Floor {FloorLevel} generation diagnostics across {Iterations} simulations. Budget overshoots: {BudgetOvershoots}, Hard budget violations: {HardBudgetViolations}, No equipment: {NoEquipmentDrops}, No weapons: {NoWeaponDrops}, No armor: {NoArmorDrops}, No consumables: {NoConsumableDrops}, Empty loot: {EmptyLootResults}",
                    level, iterations, budgetOvershoots, hardBudgetViolations, noEquipmentDrops, noWeaponDrops, noArmorDrops, noConsumableDrops, emptyLootResults);
                
                // Report unexpected budget violations.
                if (hardBudgetViolations > 0)
                {
                    _logger.LogWarning("Floor {FloorLevel} violated the hard valuable budget in {ViolationCount} of {IterationCount} simulations.", level, hardBudgetViolations, iterations);
                }
        }
        
        _logger.LogInformation("Completed loot generation diagnostics. Total simulations: {SimulationCount}", 20L * iterations);
    }
}