using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Factories;

public class ItemFactory(IItemDao itemDao, IRandomProvider randomProvider) : IItemFactory
{
    private readonly IRandomProvider _randomProvider = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly IItemDao _itemDao = itemDao ?? throw new ArgumentNullException(nameof(itemDao));

    private const decimal MinimumEquipmentAllocation = 0.30M;
    private const decimal MinimumConsumableAllocation = 0.10M;
    private const decimal ValuableBudgetAllocation = 0.40M;
    private const decimal MinimumLootCoverage = 0.60M;
    private const decimal MaximumBudgetMultiplier = 1.25M;
    private const int MaxGenerationAttemptsPerSlot = 20;
    
    private const int MaximumMerchantWeapons = 3;
    private const int MaximumMerchantArmor = 4;
    private const int MaximumMerchantConsumables = 3;

    public List<Item> GenerateLoot(int level, int numMonsters, bool campaign)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(numMonsters);

        // Temporary diagnostic call.
        // LootDiagnosticLoop();

        var valuablesMaxBudget = CalculateValuableBudget(level, numMonsters, campaign);

        return GenerateLoot(level, numMonsters, campaign, valuablesMaxBudget);
    }

    private List<Item> GenerateLoot(int level, int numMonsters, bool campaign, decimal valuablesMaxBudget)
    {
        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        if (availableItems.Count == 0)
            return [];

        var loot = GatherTribute(valuablesMaxBudget, availableItems, numMonsters);

        var totalValuableValue = loot.OfType<Valuable>().Sum(item => item.Value);

        if (totalValuableValue < valuablesMaxBudget * 0.75M && loot.Count == numMonsters)
            TryReplaceLowestValueValuableWithJackpot(loot, [.. availableItems.OfType<Valuable>()], valuablesMaxBudget);

        ApplyRandomCurses(loot, campaign);

        return loot;
    }

    private void LootDiagnosticLoop()
    {
        const int iterations = 100;

        var campaignMonsterCounts = new Dictionary<int, int>
        {
            { 1, 2 },
            { 2, 4 },
            { 3, 5 },
            { 4, 7 },
            { 5, 7 },
            { 6, 8 },
            { 7, 9 },
            { 8, 11 },
            { 9, 11 },
            { 10, 1 },
            { 11, 14 },
            { 12, 13 },
            { 13, 15 },
            { 14, 15 },
            { 15, 16 },
            { 16, 16 },
            { 17, 16 },
            { 18, 16 },
            { 19, 18 },
            { 20, 18 }
        };

        for (int level = 1; level <= 20; level++)
        {
            var numMonsters = campaignMonsterCounts[level];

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

            var minimumLootCount = (int)Math.Ceiling(
                numMonsters * MinimumLootCoverage);

            var allocations =
                CalculateLootAllocations(minimumLootCount);

            for (int iteration = 0;
                 iteration < iterations;
                 iteration++)
            {
                var targetValuableValue =
                    CalculateValuableBudget(
                        level,
                        numMonsters,
                        true);

                // Use the same randomized budget for
                // generation and diagnostic comparisons.
                var loot = GenerateLoot(
                    level,
                    numMonsters,
                    true,
                    targetValuableValue);

                var weapons = loot
                    .OfType<Weapon>()
                    .ToList();

                var armors = loot
                    .OfType<Armor>()
                    .ToList();

                var consumables = loot
                    .OfType<Consumable>()
                    .ToList();

                var valuables = loot
                    .OfType<Valuable>()
                    .ToList();

                var equipment = weapons
                    .Cast<Item>()
                    .Concat(armors)
                    .ToList();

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
                totalSellValue += loot.Sum(item => item.GetSellPrice());
                totalEquipmentSellValue += equipment.Sum(item => item.GetSellPrice());
                totalConsumableSellValue += consumables.Sum(item => item.GetSellPrice());
                totalValuableSellValue += valuables.Sum(item => item.GetSellPrice());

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
                    targetValuableValue * MaximumBudgetMultiplier)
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
            var averageLoot =
                (decimal)totalLoot / iterations;

            var averageCoverage =
                averageLoot / numMonsters * 100M;

            var valuableBudgetUtilization =
                totalTargetValuableValue > 0M
                    ? totalActualValuableValue /
                    totalTargetValuableValue * 100M
                    : 0M;

            var totalEquipment =
                totalWeapons + totalArmor;

            // Average item levels.
            var averageItemLevel =
                totalLoot > 0
                    ? (decimal)totalItemLevels / totalLoot
                    : 0M;

            var averageEquipmentLevel =
                totalEquipment > 0
                    ? (decimal)totalEquipmentLevels / totalEquipment
                    : 0M;

            var averageWeaponLevel =
                totalWeapons > 0
                    ? (decimal)totalWeaponLevels / totalWeapons
                    : 0M;

            var averageArmorLevel =
                totalArmor > 0
                    ? (decimal)totalArmorLevels / totalArmor
                    : 0M;

            var averageConsumableLevel =
                totalConsumables > 0
                    ? (decimal)totalConsumableLevels / totalConsumables
                    : 0M;

            var averageValuableLevel =
                totalValuables > 0
                    ? (decimal)totalValuableLevels / totalValuables
                    : 0M;

            // Percentage of potential sale income
            // coming from each category.
            var valuableIncomeShare =
                totalSellValue > 0M
                    ? totalValuableSellValue / totalSellValue * 100M
                    : 0M;

            var equipmentIncomeShare =
                totalSellValue > 0M
                    ? totalEquipmentSellValue / totalSellValue * 100M
                    : 0M;

            var consumableIncomeShare =
                totalSellValue > 0M
                    ? totalConsumableSellValue / totalSellValue * 100M
                    : 0M;

            System.Diagnostics.Debug.WriteLine(
                $"Level {level} ({numMonsters} monsters) | " +

                // Monetary values.
                $"Target Valuable Budget: " +
                $"{totalTargetValuableValue / iterations:F2} | " +
                $"Actual Valuable Value: " +
                $"{totalActualValuableValue / iterations:F2} | " +
                $"Valuable Budget Utilization: " +
                $"{valuableBudgetUtilization:F2}% | " +
                $"Equipment Value: " +
                $"{totalEquipmentValue / iterations:F2} | " +
                $"Consumable Value: " +
                $"{totalConsumableValue / iterations:F2} | " +
                $"Total Loot Value: " +
                $"{totalLootValue / iterations:F2} | " +

                // Potential resale income.
                $"Sale Value: " +
                $"{totalSellValue / iterations:F2} | " +
                $"Valuable Sale Value: " +
                $"{totalValuableSellValue / iterations:F2} | " +
                $"Equipment Sale Value: " +
                $"{totalEquipmentSellValue / iterations:F2} | " +
                $"Consumable Sale Value: " +
                $"{totalConsumableSellValue / iterations:F2} | " +

                // Income distribution.
                $"Valuable Income Share: " +
                $"{valuableIncomeShare:F2}% | " +
                $"Equipment Income Share: " +
                $"{equipmentIncomeShare:F2}% | " +
                $"Consumable Income Share: " +
                $"{consumableIncomeShare:F2}% | " +

                // Loot quantities.
                $"Loot: {averageLoot:F2} | " +
                $"Coverage: {averageCoverage:F2}% | " +
                $"Valuables: " +
                $"{(decimal)totalValuables / iterations:F2} | " +
                $"Weapons: " +
                $"{(decimal)totalWeapons / iterations:F2} | " +
                $"Armor: " +
                $"{(decimal)totalArmor / iterations:F2} | " +
                $"Consumables: " +
                $"{(decimal)totalConsumables / iterations:F2} | " +
                $"Cursed: " +
                $"{(decimal)totalCursed / iterations:F2} | " +

                // Allocation targets.
                $"Target Loot: {minimumLootCount} | " +
                $"Target Equipment: {allocations.Equipment} | " +
                $"Target Consumables: {allocations.Consumables} | " +
                $"Target Valuables: {allocations.Valuables} | " +

                // Allocation shortfalls.
                $"Minimum Count Shortfalls: " +
                $"{minimumCountShortfalls}/{iterations} | " +
                $"Equipment Allocation Shortfalls: " +
                $"{equipmentAllocationShortfalls}/{iterations} | " +
                $"Consumable Allocation Shortfalls: " +
                $"{consumableAllocationShortfalls}/{iterations} | " +
                $"Valuable Allocation Shortfalls: " +
                $"{valuableAllocationShortfalls}/{iterations} | " +
                $"Average Missing Equipment: " +
                $"{(decimal)totalMissingEquipment / iterations:F2} | " +
                $"Average Missing Consumables: " +
                $"{(decimal)totalMissingConsumables / iterations:F2} | " +
                $"Average Missing Valuables: " +
                $"{(decimal)totalMissingValuables / iterations:F2} | " +

                // Level progression.
                $"Average Item Level: {averageItemLevel:F2} | " +
                $"Average Equipment Level: {averageEquipmentLevel:F2} | " +
                $"Average Weapon Level: {averageWeaponLevel:F2} | " +
                $"Average Armor Level: {averageArmorLevel:F2} | " +
                $"Average Consumable Level: {averageConsumableLevel:F2} | " +
                $"Average Valuable Level: {averageValuableLevel:F2} | " +

                // Budget enforcement.
                $"Valuable Budget Overshoots: " +
                $"{budgetOvershoots}/{iterations} | " +
                $"Hard Valuable Budget Violations: " +
                $"{hardBudgetViolations}/{iterations} | " +

                // Category availability.
                $"No Equipment Drops: " +
                $"{noEquipmentDrops}/{iterations} | " +
                $"No Weapon Drops: " +
                $"{noWeaponDrops}/{iterations} | " +
                $"No Armor Drops: " +
                $"{noArmorDrops}/{iterations} | " +
                $"No Consumable Drops: " +
                $"{noConsumableDrops}/{iterations} | " +
                $"Empty Loot Results: " +
                $"{emptyLootResults}/{iterations}");
        }
    }

    private Item CreateItem(Item itemBase)
    {
        Item newItem = itemBase switch
        {
            Weapon weapon => SetBaseProperties(new Weapon(_randomProvider)
            {
                DamageType = weapon.DamageType
            }, weapon),

            Armor armor => SetBaseProperties(new Armor(_randomProvider)
            {
                ArmorType = armor.ArmorType
            }, armor),

            Consumable consumable => SetBaseProperties(new Consumable(_randomProvider)
            {
                ConsumableType = consumable.ConsumableType
            }, consumable),

            Valuable valuable => SetBaseProperties(new Valuable(_randomProvider), valuable),

            _ => throw new ArgumentException("Unknown item type", nameof(itemBase))
        };

        newItem.CalculateStatsByLevel();
        newItem.CalculateValue();

        return newItem;
    }

    private static T SetBaseProperties<T>(T item, Item itemBase) where T : Item
    {
        item.Name = itemBase.Name;
        item.Description = itemBase.Description;
        item.Weight = itemBase.Weight;
        item.RequiredLevel = itemBase.RequiredLevel;
        item.ItemType = itemBase.ItemType;
        item.IsCore = false;
        return item;
    }

    private decimal CalculateValuableBudget(int level, int numMonsters, bool campaign)
    {
        decimal baseGold = 0.75M * level * level + 14.25M;

        decimal monsterBonus = numMonsters * (3M + level * 0.3M);

        decimal total = (baseGold + monsterBonus) * ValuableBudgetAllocation;

        decimal variance = (decimal)_randomProvider.NextDouble() * 0.2M + 0.9M;

        total *= variance;

        if (campaign)
            total *= 1.2M;

        return Math.Max(total, numMonsters);
    }
    
    private static decimal CalculateAvailableBudget(decimal hardBudgetLimit, decimal currentValue, int remainingRequiredTreasures, decimal minimumTreasureValue)
    {
        var remainingBudget = hardBudgetLimit - currentValue;

        var reservedBudget = Math.Max(0, remainingRequiredTreasures) * minimumTreasureValue;

        return Math.Max(0M, remainingBudget - reservedBudget);
    }

    private static (int Equipment, int Consumables, int Valuables) CalculateLootAllocations(int minimumLootCount)
    {
        var equipment = (int)Math.Round(
            minimumLootCount * MinimumEquipmentAllocation,
            MidpointRounding.AwayFromZero);

        var consumables = (int)Math.Round(
            minimumLootCount * MinimumConsumableAllocation,
            MidpointRounding.AwayFromZero);

        var valuables =
            minimumLootCount - equipment - consumables;

        return (equipment, consumables, valuables);
    }

    private Item? GenerateEquipmentLoot(List<Weapon> weapons, List<Armor> armors)
    {
        if (weapons.Count == 0 && armors.Count == 0)
            return null;

        if (weapons.Count == 0)
            return CreateItem(armors[_randomProvider.Next(armors.Count)]);

        if (armors.Count == 0)
            return CreateItem(weapons[_randomProvider.Next(weapons.Count)]);

        return _randomProvider.Next(2) == 0
            ? CreateItem(weapons[_randomProvider.Next(weapons.Count)])
            : CreateItem(armors[_randomProvider.Next(armors.Count)]);
    }

    private Item? GenerateConsumableLoot(List<Consumable> consumables)
    {
        if (consumables.Count == 0)
            return null;

        return CreateItem(consumables[_randomProvider.Next(consumables.Count)]);
    }
    
    private void TryReplaceLowestValueValuableWithJackpot(List<Item> loot, List<Valuable> valuables, decimal valuablesMaxBudget)
    {
        if (valuables.Count == 0)
            return;

        var itemToRemove = loot.OfType<Valuable>().MinBy(item => item.Value);

        if (itemToRemove is null)
            return;

        var remainingValuableValue = loot.OfType<Valuable>()
            .Sum(item => item.Value) - itemToRemove.Value;

        var availableBudget = valuablesMaxBudget - remainingValuableValue;

        if (availableBudget <= itemToRemove.Value)
            return;

        var candidates = valuables
            .Where(template =>
                Valuable.CalculateMinimumValue(template.RequiredLevel) <= availableBudget)
            .Select(CreateItem)
            .Where(item => item.Value > itemToRemove.Value && item.Value <= availableBudget)
            .ToList();

        if (candidates.Count == 0)
            return;

        var jackpot = candidates[_randomProvider.Next(candidates.Count)];

        var replacementIndex = loot.IndexOf(itemToRemove);

        loot[replacementIndex] = jackpot;
    }

    private List<Item> GatherTribute(decimal valuablesMaxBudget, List<Item> availableItems, int numMonsters)
    {
        if (availableItems.Count == 0)
            return [];

        var loot = new List<Item>();

        var valuables = availableItems.OfType<Valuable>().ToList();
        var weapons = availableItems.OfType<Weapon>().ToList();
        var armors = availableItems.OfType<Armor>().ToList();
        var consumables = availableItems.OfType<Consumable>().ToList();

        var minimumLootCount = (int)Math.Ceiling(numMonsters * MinimumLootCoverage);

        var allocations = CalculateLootAllocations(minimumLootCount);

        var minimumValuableCount = allocations.Valuables;

        var hardBudgetLimit = valuablesMaxBudget * MaximumBudgetMultiplier;

        var minimumTreasureValue = EstimateMinimumTreasureValue(valuables);

        // Stage 1: Generate allocated equipment.
        for (int i = 0; i < allocations.Equipment; i++)
        {
            var item = GenerateEquipmentLoot(weapons, armors);

            if (item is null)
            {
                minimumValuableCount++;
                continue;
            }

            loot.Add(item);
        }

        // Stage 2: Generate allocated consumables.
        for (int i = 0; i < allocations.Consumables; i++)
        {
            var item = GenerateConsumableLoot(consumables);

            if (item is null)
            {
                minimumValuableCount++;
                continue;
            }

            loot.Add(item);
        }

        decimal currentValuableValue = 0M;
        int currentValuableCount = 0;

        // Stage 3: Generate minimum and additional valuables.
        while (loot.Count < numMonsters)
        {
            // Stop once both valuable targets have been met.
            if (currentValuableCount >= minimumValuableCount && currentValuableValue >= valuablesMaxBudget)
            {
                break;
            }

            var remainingBudget = hardBudgetLimit - currentValuableValue;

            if (remainingBudget <= 0M)
                break;

            var remainingRequiredTreasures = Math.Max(
                0,
                minimumValuableCount - currentValuableCount - 1);

            var availableBudget = CalculateAvailableBudget(
                hardBudgetLimit,
                currentValuableValue,
                remainingRequiredTreasures,
                minimumTreasureValue);

            var item = TryGenerateAffordableValuable(
                valuables,
                availableBudget);

            // Relax the reservation if no affordable
            // valuable could be generated.
            if (item is null &&
                availableBudget < remainingBudget)
            {
                item = TryGenerateAffordableValuable(
                    valuables,
                    remainingBudget);
            }

            if (item is null)
                break;

            loot.Add(item);

            currentValuableValue += item.Value;
            currentValuableCount++;
        }

        return loot;
    }

    private Valuable? TryGenerateAffordableValuable(List<Valuable> valuables, decimal availableBudget)
    {
        if (availableBudget <= 0M || valuables.Count == 0)
        {
            return null;
        }

        // Exclude templates that cannot possibly
        // generate an affordable valuable.
        var affordableTemplates = valuables
            .Where(template => Valuable.CalculateMinimumValue(template.RequiredLevel) <= availableBudget)
            .ToList();

        if (affordableTemplates.Count == 0)
            return null;

        // Attempt randomized generation.
        for (int attempt = 0; attempt < MaxGenerationAttemptsPerSlot; attempt++)
        {
            var template = affordableTemplates[_randomProvider.Next(affordableTemplates.Count)];

            var item = (Valuable)CreateItem(template);

            if (item.Value > 0M && item.Value <= availableBudget)
            {
                return item;
            }
        }

        // Prefer inexpensive valuable templates
        // when randomized generation fails.
        foreach (var template in affordableTemplates.OrderBy(item => item.RequiredLevel))
        {
            var item = (Valuable)CreateItem(template);

            if (item.Value > 0M && item.Value <= availableBudget)
            {
                return item;
            }
        }

        return null;
    }

    private static decimal EstimateMinimumTreasureValue(List<Valuable> valuables)
    {
        if (valuables.Count == 0)
            return 0M;

        var minimumLevel = valuables.Min(v => v.RequiredLevel);

        return Valuable.CalculateMinimumValue(minimumLevel);
    }

    private void ApplyRandomCurses(List<Item> loot, bool campaign)
    {
        const double normalCurseChance = 0.02;
        const double campaignCurseChance = 0.05;
        const int maxCursedItems = 2;

        double curseChance = campaign
            ? campaignCurseChance
            : normalCurseChance;

        var eligibleItems = loot.OfType<ICursable>().ToList();

        // Randomize which equipment gets considered first.
        for (int i = eligibleItems.Count - 1; i > 0; i--)
        {
            int j = _randomProvider.Next(i + 1);
            (eligibleItems[i], eligibleItems[j]) =
                (eligibleItems[j], eligibleItems[i]);
        }

        int cursedCount = 0;

        foreach (var item in eligibleItems)
        {
            if (cursedCount >= maxCursedItems)
                break;

            if (_randomProvider.NextDouble() < curseChance)
            {
                item.Curse();
                cursedCount++;
            }
        }
    }

    public List<Item> CreateMerchantItems(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        return
        [
            .. GenerateUniqueItems([.. availableItems.OfType<Consumable>()], MaximumMerchantConsumables),
            .. GenerateMerchantWeapons([.. availableItems.OfType<Weapon>()]),
            .. GenerateUniqueItems([.. availableItems.OfType<Armor>()], MaximumMerchantArmor)
        ];
    }
    
    private T? SelectMerchantTemplate<T>(List<T> availableItems) where T : Item
    {
        if (availableItems.Count == 0)
            return null;

        var selectedItem = availableItems[_randomProvider.Next(availableItems.Count)];

        availableItems.RemoveAll(item => item.Name == selectedItem.Name);

        return selectedItem;
    }
    
    private List<Item> GenerateUniqueItems<T>(List<T> availableItems, int maximumCount) where T : Item
    {
        var items = new List<Item>();

        while (items.Count < maximumCount && availableItems.Count > 0)
        {
            var template = SelectMerchantTemplate(availableItems);

            if (template is null)
                break;

            items.Add(CreateItem(template));
        }

        return items;
    }
    
    private List<Item> GenerateMerchantWeapons(List<Weapon> availableWeapons)
    {
        var selectedWeapons = new List<Weapon>();

        // Guarantee one Martial weapon if available.
        var martialWeapons = availableWeapons
            .Where(w => w.DamageType == DamageType.Martial)
            .ToList();

        var martialWeapon = SelectMerchantTemplate(martialWeapons);

        if (martialWeapon is not null)
        {
            selectedWeapons.Add(martialWeapon);

            availableWeapons.RemoveAll(w => w.Name == martialWeapon.Name);
        }

        // Guarantee one Magical weapon if available.
        var magicalWeapons = availableWeapons
            .Where(w => w.DamageType == DamageType.Magical)
            .ToList();

        var magicalWeapon = SelectMerchantTemplate(magicalWeapons);

        if (magicalWeapon is not null)
        {
            selectedWeapons.Add(magicalWeapon);

            availableWeapons.RemoveAll(w => w.Name == magicalWeapon.Name);
        }

        // Fill remaining slots randomly.
        while (selectedWeapons.Count < MaximumMerchantWeapons && availableWeapons.Count > 0)
        {
            var weapon = SelectMerchantTemplate(availableWeapons);

            if (weapon is null)
                break;

            selectedWeapons.Add(weapon);
        }

        return [..selectedWeapons.Select(CreateItem)];
    }

    public List<Item> GetMerchantGifts(ArchetypeType type, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var weaponType = type switch
        {
            ArchetypeType.Martial => DamageType.Martial,
            ArchetypeType.Magical => DamageType.Magical,

            _ => throw new ArgumentOutOfRangeException(nameof(type), "Archetype type must be Martial or Magical.")
        };

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        return
        [
            .. GenerateUniqueItems([..availableItems.OfType<Weapon>().Where(w => w.DamageType == weaponType)], 1),
            .. GenerateUniqueItems([.. availableItems.OfType<Armor>()], 1),
            .. GenerateUniqueItems([.. availableItems.OfType<Consumable>()], 1)
        ];
    }

    public Item? TargetedStockRefresh(Item soldItem, int level)
    {
        ArgumentNullException.ThrowIfNull(soldItem);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        
        if (soldItem is not (Weapon or Armor or Consumable))
            return null;

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        List<Item> matchingItems = soldItem switch
        {
            Weapon weapon => [..availableItems.OfType<Weapon>()
                .Where(w => w.DamageType == weapon.DamageType)],

            Armor => [..availableItems.OfType<Armor>()],

            Consumable => [..availableItems.OfType<Consumable>()],

            _ => []
        };

        if (matchingItems.Count == 0)
            return null;

        // Prefer a different item template.
        var alternativeItems = matchingItems
            .Where(item => !string.Equals(
                item.Name,
                soldItem.Name,
                StringComparison.Ordinal))
            .ToList();

        var candidates = alternativeItems.Count > 0
            ? alternativeItems
            : matchingItems;

        var selectedItem = candidates[_randomProvider.Next(candidates.Count)];

        return CreateItem(selectedItem);
    }
}