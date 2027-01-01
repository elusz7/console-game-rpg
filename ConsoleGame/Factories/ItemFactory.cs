using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Factories;

public class ItemFactory(IItemDao itemDao, IRandomProvider randomProvider, ILogger<ItemFactory> logger) : IItemFactory
{
    private readonly IItemDao _itemDao = itemDao ?? throw new ArgumentNullException(nameof(itemDao));

    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly ILogger<ItemFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private const decimal MinimumEquipmentAllocation = 0.30M;
    private const decimal MinimumConsumableAllocation = 0.10M;
    private const decimal ValuableBudgetAllocation = 0.40M;
    internal const decimal MINIMUM_LOOT_COVERAGE = 0.60M;
    internal const decimal MAXIMUM_BUDGET_MULTIPLIER = 1.25M;
    private const int MaxGenerationAttemptsPerSlot = 20;

    private const int MaximumMerchantWeapons = 3;
    private const int MaximumMerchantArmor = 4;

    public List<Item> GenerateLoot(int level, int numMonsters, bool campaign)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(numMonsters);

        _logger.LogDebug("Generating loot for floor {FloorLevel}. Monsters: {MonsterCount}, Campaign: {Campaign}",
            level, numMonsters, campaign);

        var valuablesMaxBudget = CalculateValuableBudget(level, numMonsters, campaign);

        _logger.LogDebug(
            "Calculated valuable budget for floor {FloorLevel}: {ValuableBudget:F2}. Hard budget limit: {HardBudgetLimit:F2}",
            level, valuablesMaxBudget, valuablesMaxBudget * MAXIMUM_BUDGET_MULTIPLIER);

        return GenerateLoot(level, numMonsters, campaign, valuablesMaxBudget);
    }


    internal List<Item> GenerateLoot(int level, int numMonsters, bool campaign, decimal valuablesMaxBudget)
    {
        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        _logger.LogDebug("Retrieved {AvailableTemplateCount} item templates for floor {FloorLevel}.",
            availableItems.Count, level);

        if (availableItems.Count == 0)
        {
            _logger.LogDebug("Skipping loot generation for floor {FloorLevel}: No item templates available.", level);
            return [];
        }

        var loot = GatherTribute(valuablesMaxBudget, availableItems, numMonsters);

        var totalValuableValue = loot.OfType<Valuable>().Sum(item => item.Value);

        if (totalValuableValue < valuablesMaxBudget * 0.75M && loot.Count == numMonsters)
        {
            _logger.LogDebug(
                "Loot qualifies for jackpot replacement on floor {FloorLevel}. Valuable value: {ValuableValue:F2}, Jackpot threshold: {JackpotThreshold:F2}",
                level, totalValuableValue, valuablesMaxBudget * 0.75M);

            TryReplaceLowestValueValuableWithJackpot(loot, [.. availableItems.OfType<Valuable>()], valuablesMaxBudget);
        }

        ApplyRandomCurses(loot, campaign);

        LogLootSummary(level, numMonsters, valuablesMaxBudget, loot);

        return loot;
    }


    private void LogLootSummary(int level, int numMonsters, decimal valuablesMaxBudget, List<Item> loot)
    {
        var valuables = loot.OfType<Valuable>().ToList();
        var actualValuableValue = valuables.Sum(item => item.Value);
        var hardBudgetLimit = valuablesMaxBudget * MAXIMUM_BUDGET_MULTIPLIER;

        if (actualValuableValue > hardBudgetLimit)
        {
            _logger.LogWarning(
                "Valuable budget exceeded hard limit for floor {FloorLevel}. Actual value: {ValuableValue:F2}, Hard budget limit: {HardBudgetLimit:F2}",
                level, actualValuableValue, hardBudgetLimit);
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var weapons = loot.OfType<Weapon>().ToList();
            var armors = loot.OfType<Armor>().ToList();
            var consumables = loot.OfType<Consumable>().ToList();

            var equipmentCount = weapons.Count + armors.Count;
            var equipmentValue = weapons.Sum(item => item.Value) + armors.Sum(item => item.Value);
            var consumableValue = consumables.Sum(item => item.Value);
            var totalLootValue = loot.Sum(item => item.Value);

            var minimumLootCount = (int)Math.Ceiling(numMonsters * MINIMUM_LOOT_COVERAGE);
            var allocations = CalculateLootAllocations(minimumLootCount);

            var coverage = (decimal)loot.Count / numMonsters * 100M;
            var budgetUtilization = valuablesMaxBudget > 0M ? actualValuableValue / valuablesMaxBudget * 100M : 0M;

            var cursedCount = loot.OfType<ICursable>().Count(item => item.IsCursed());

            var averageItemLevel = loot.Count > 0 ? loot.Average(item => (decimal)item.RequiredLevel) : 0M;

            _logger.LogDebug(
                "Generated {LootCount} loot items for floor {FloorLevel}. Monsters: {MonsterCount}, Minimum loot: {MinimumLootCount}, Coverage: {LootCoverage:F2}%",
                loot.Count, level, numMonsters, minimumLootCount, coverage);

            _logger.LogDebug(
                "Loot composition for floor {FloorLevel}. Weapons: {WeaponCount}, Armor: {ArmorCount}, Consumables: {ConsumableCount}, Valuables: {ValuableCount}, Cursed: {CursedCount}",
                level, weapons.Count, armors.Count, consumables.Count, valuables.Count, cursedCount);

            _logger.LogDebug(
                "Loot allocations for floor {FloorLevel}. Equipment: {EquipmentCount}/{TargetEquipmentCount}, Consumables: {ConsumableCount}/{TargetConsumableCount}, Valuables: {ValuableCount}/{TargetValuableCount}",
                level, equipmentCount, allocations.Equipment, consumables.Count, allocations.Consumables,
                valuables.Count, allocations.Valuables);

            _logger.LogDebug(
                "Loot valuation for floor {FloorLevel}. Valuable budget: {ValuableBudget:F2}, Actual valuable value: {ValuableValue:F2}, Budget utilization: {BudgetUtilization:F2}%, Equipment value: {EquipmentValue:F2}, Consumable value: {ConsumableValue:F2}, Total loot value: {TotalLootValue:F2}",
                level, valuablesMaxBudget, actualValuableValue, budgetUtilization, equipmentValue, consumableValue,
                totalLootValue);

            _logger.LogDebug("Loot progression for floor {FloorLevel}. Average item level: {AverageItemLevel:F2}",
                level, averageItemLevel);

            if (loot.Count < minimumLootCount)
            {
                _logger.LogDebug(
                    "Loot coverage shortfall for floor {FloorLevel}. Generated: {LootCount}, Required: {MinimumLootCount}, Missing: {MissingLootCount}",
                    level, loot.Count, minimumLootCount, minimumLootCount - loot.Count);
            }
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var item in loot)
            {
                _logger.LogTrace(
                    "Generated loot item {ItemName} for floor {FloorLevel}. Type: {ItemType}, Required level: {RequiredLevel}, Value: {ItemValue:F2}",
                    item.Name, level, item.ItemType, item.RequiredLevel, item.Value);
            }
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

    internal decimal CalculateValuableBudget(int level, int numMonsters, bool campaign)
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

    private static decimal CalculateAvailableBudget(decimal hardBudgetLimit, decimal currentValue,
        int remainingRequiredTreasures, decimal minimumTreasureValue)
    {
        var remainingBudget = hardBudgetLimit - currentValue;

        var reservedBudget = Math.Max(0, remainingRequiredTreasures) * minimumTreasureValue;

        return Math.Max(0M, remainingBudget - reservedBudget);
    }

    internal static (int Equipment, int Consumables, int Valuables) CalculateLootAllocations(int minimumLootCount)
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


    private void TryReplaceLowestValueValuableWithJackpot(List<Item> loot, List<Valuable> valuables,
        decimal valuablesMaxBudget)
    {
        if (valuables.Count == 0)
        {
            _logger.LogTrace("Skipping jackpot replacement: No valuable templates available.");
            return;
        }

        var itemToRemove = loot.OfType<Valuable>().MinBy(item => item.Value);

        if (itemToRemove is null)
        {
            _logger.LogTrace("Skipping jackpot replacement: Loot contains no valuables.");
            return;
        }

        var remainingValuableValue = loot.OfType<Valuable>().Sum(item => item.Value) - itemToRemove.Value;

        var availableBudget = valuablesMaxBudget - remainingValuableValue;

        if (availableBudget <= itemToRemove.Value)
        {
            _logger.LogTrace(
                "Skipping jackpot replacement: Available budget of {AvailableBudget:F2} cannot improve valuable worth {CurrentValue:F2}.",
                availableBudget, itemToRemove.Value);
            return;
        }

        var candidates = valuables
            .Where(template => Valuable.CalculateMinimumValue(template.RequiredLevel) <= availableBudget)
            .Select(CreateItem)
            .Where(item => item.Value > itemToRemove.Value && item.Value <= availableBudget)
            .ToList();

        if (candidates.Count == 0)
        {
            _logger.LogTrace(
                "Skipping jackpot replacement: No suitable replacement candidates within budget of {AvailableBudget:F2}.",
                availableBudget);
            return;
        }

        var jackpot = candidates[_randomProvider.Next(candidates.Count)];

        var replacementIndex = loot.IndexOf(itemToRemove);

        loot[replacementIndex] = jackpot;

        _logger.LogDebug(
            "Jackpot replacement completed. Replaced {OriginalItemName} worth {OriginalValue:F2} with {JackpotItemName} worth {JackpotValue:F2}. Value increase: {ValueIncrease:F2}",
            itemToRemove.Name, itemToRemove.Value, jackpot.Name, jackpot.Value, jackpot.Value - itemToRemove.Value);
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

        _logger.LogDebug(
            "Available loot templates. Weapons: {WeaponTemplateCount}, Armor: {ArmorTemplateCount}, Consumables: {ConsumableTemplateCount}, Valuables: {ValuableTemplateCount}",
            weapons.Count, armors.Count, consumables.Count, valuables.Count);

        var minimumLootCount = (int)Math.Ceiling(numMonsters * MINIMUM_LOOT_COVERAGE);

        var allocations = CalculateLootAllocations(minimumLootCount);

        var minimumValuableCount = allocations.Valuables;

        var hardBudgetLimit = valuablesMaxBudget * MAXIMUM_BUDGET_MULTIPLIER;

        var minimumTreasureValue = EstimateMinimumTreasureValue(valuables);

        _logger.LogDebug(
            "Loot allocation targets. Minimum loot: {MinimumLootCount}, Maximum loot: {MaximumLootCount}, Equipment: {TargetEquipmentCount}, Consumables: {TargetConsumableCount}, Valuables: {TargetValuableCount}",
            minimumLootCount, numMonsters, allocations.Equipment, allocations.Consumables, allocations.Valuables);

        _logger.LogDebug(
            "Valuable generation budget. Target: {ValuableBudget:F2}, Hard limit: {HardBudgetLimit:F2}, Minimum treasure value: {MinimumTreasureValue:F2}",
            valuablesMaxBudget, hardBudgetLimit, minimumTreasureValue);

        int equipmentShortfall = 0;
        int consumableShortfall = 0;

        // Stage 1: Generate allocated equipment.
        for (int i = 0; i < allocations.Equipment; i++)
        {
            var item = GenerateEquipmentLoot(weapons, armors);

            if (item is null)
            {
                minimumValuableCount++;
                equipmentShortfall++;
                continue;
            }

            loot.Add(item);
        }

        if (equipmentShortfall > 0)
        {
            _logger.LogDebug(
                "Equipment allocation shortfall. Requested: {TargetEquipmentCount}, Missing: {MissingEquipmentCount}. Missing slots reassigned to valuables.",
                allocations.Equipment, equipmentShortfall);
        }

        // Stage 2: Generate allocated consumables.
        for (int i = 0; i < allocations.Consumables; i++)
        {
            var item = GenerateConsumableLoot(consumables);

            if (item is null)
            {
                minimumValuableCount++;
                consumableShortfall++;
                continue;
            }

            loot.Add(item);
        }

        if (consumableShortfall > 0)
        {
            _logger.LogDebug(
                "Consumable allocation shortfall. Requested: {TargetConsumableCount}, Missing: {MissingConsumableCount}. Missing slots reassigned to valuables.",
                allocations.Consumables, consumableShortfall);
        }

        _logger.LogDebug(
            "Adjusted minimum valuable count: {MinimumValuableCount}. Equipment slots reassigned: {EquipmentShortfall}, Consumable slots reassigned: {ConsumableShortfall}",
            minimumValuableCount, equipmentShortfall, consumableShortfall);

        decimal currentValuableValue = 0M;
        int currentValuableCount = 0;

        // Stage 3: Generate minimum and additional valuables.
        while (loot.Count < numMonsters)
        {
            // Stop once both valuable targets have been met.
            if (currentValuableCount >= minimumValuableCount && currentValuableValue >= valuablesMaxBudget)
            {
                _logger.LogDebug("Valuable generation stopped: Minimum valuable count and target budget reached.");
                break;
            }

            var remainingBudget = hardBudgetLimit - currentValuableValue;

            if (remainingBudget <= 0M)
            {
                _logger.LogDebug("Valuable generation stopped: Hard budget limit reached.");
                break;
            }

            var remainingRequiredTreasures = Math.Max(0, minimumValuableCount - currentValuableCount - 1);

            var availableBudget = CalculateAvailableBudget(hardBudgetLimit, currentValuableValue,
                remainingRequiredTreasures, minimumTreasureValue);

            var item = TryGenerateAffordableValuable(valuables, availableBudget);

            // Relax the reservation if no affordable
            // valuable could be generated.
            if (item is null && availableBudget < remainingBudget)
            {
                _logger.LogTrace(
                    "Relaxing valuable budget reservation. Reserved budget available: {AvailableBudget:F2}, Remaining budget: {RemainingBudget:F2}",
                    availableBudget, remainingBudget);

                item = TryGenerateAffordableValuable(valuables, remainingBudget);
            }

            if (item is null)
            {
                _logger.LogDebug(
                    "Valuable generation stopped: No affordable valuable could be generated. Remaining budget: {RemainingBudget:F2}",
                    remainingBudget);
                break;
            }

            loot.Add(item);

            currentValuableValue += item.Value;
            currentValuableCount++;
        }

        if (loot.Count >= numMonsters)
        {
            _logger.LogDebug("Valuable generation stopped: Maximum loot count of {MaximumLootCount} reached.",
                numMonsters);
        }

        if (currentValuableCount < minimumValuableCount)
        {
            _logger.LogDebug(
                "Valuable allocation shortfall. Generated: {ValuableCount}, Required: {MinimumValuableCount}, Missing: {MissingValuableCount}",
                currentValuableCount, minimumValuableCount, minimumValuableCount - currentValuableCount);
        }

        _logger.LogDebug(
            "Completed tribute generation. Loot count: {LootCount}, Valuable count: {ValuableCount}, Valuable value: {ValuableValue:F2}",
            loot.Count, currentValuableCount, currentValuableValue);

        return loot;
    }


    private Valuable? TryGenerateAffordableValuable(List<Valuable> valuables, decimal availableBudget)
    {
        if (availableBudget <= 0M || valuables.Count == 0)
        {
            _logger.LogTrace(
                "Cannot generate affordable valuable. Available budget: {AvailableBudget:F2}, Available templates: {ValuableTemplateCount}",
                availableBudget, valuables.Count);
            return null;
        }

        // Exclude templates that cannot possibly
        // generate an affordable valuable.
        var affordableTemplates = valuables
            .Where(template => Valuable.CalculateMinimumValue(template.RequiredLevel) <= availableBudget)
            .ToList();

        if (affordableTemplates.Count == 0)
        {
            _logger.LogTrace("No valuable templates fit the available budget of {AvailableBudget:F2}.",
                availableBudget);
            return null;
        }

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

        _logger.LogTrace(
            "Randomized valuable generation exhausted {AttemptCount} attempts. Falling back to inexpensive templates.",
            MaxGenerationAttemptsPerSlot);

        // Prefer inexpensive valuable templates
        // when randomized generation fails.
        foreach (var template in affordableTemplates.OrderBy(item => item.RequiredLevel))
        {
            var item = (Valuable)CreateItem(template);

            if (item.Value > 0M && item.Value <= availableBudget)
            {
                _logger.LogTrace(
                    "Fallback generated affordable valuable {ItemName}. Value: {ItemValue:F2}, Available budget: {AvailableBudget:F2}",
                    item.Name, item.Value, availableBudget);

                return item;
            }
        }

        _logger.LogTrace(
            "Valuable generation fallback failed. Available budget: {AvailableBudget:F2}, Affordable templates: {AffordableTemplateCount}",
            availableBudget, affordableTemplates.Count);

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

        double curseChance = campaign ? campaignCurseChance : normalCurseChance;

        var eligibleItems = loot.OfType<ICursable>().ToList();

        _logger.LogDebug(
            "Applying random curses. Campaign: {Campaign}, Curse chance: {CurseChance:P0}, Eligible items: {EligibleItemCount}, Maximum curses: {MaxCursedItems}",
            campaign, curseChance, eligibleItems.Count, maxCursedItems);

        // Randomize which equipment gets considered first.
        for (int i = eligibleItems.Count - 1; i > 0; i--)
        {
            int j = _randomProvider.Next(i + 1);

            (eligibleItems[i], eligibleItems[j]) = (eligibleItems[j], eligibleItems[i]);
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

                if (_logger.IsEnabled(LogLevel.Trace) && item is Item cursedItem)
                {
                    _logger.LogTrace(
                        "Applied curse to loot item {ItemName}. Item type: {ItemType}, Required level: {RequiredLevel}",
                        cursedItem.Name, cursedItem.ItemType, cursedItem.RequiredLevel);
                }
            }
        }

        _logger.LogDebug(
            "Completed random curse application. Cursed items: {CursedItemCount}, Eligible items: {EligibleItemCount}",
            cursedCount, eligibleItems.Count);
    }


    public List<Item> CreateMerchantItems(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        _logger.LogDebug("Generating merchant inventory for floor {FloorLevel}.", level);

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        var availableConsumables = availableItems.OfType<Consumable>().ToList();
        var availableWeapons = availableItems.OfType<Weapon>().ToList();
        var availableArmor = availableItems.OfType<Armor>().ToList();

        _logger.LogDebug(
            "Available merchant templates for floor {FloorLevel}. Weapons: {WeaponTemplateCount}, Armor: {ArmorTemplateCount}, Consumables: {ConsumableTemplateCount}",
            level, availableWeapons.Count, availableArmor.Count, availableConsumables.Count);

        List<Item> items =
        [
            .. GenerateMerchantConsumables(availableConsumables),
            .. GenerateMerchantWeapons(availableWeapons),
            .. GenerateUniqueItems(availableArmor, MaximumMerchantArmor)
        ];

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var weaponCount = items.OfType<Weapon>().Count();
            var armorCount = items.OfType<Armor>().Count();
            var consumableCount = items.OfType<Consumable>().Count();

            _logger.LogDebug(
                "Generated merchant inventory for floor {FloorLevel}. Total items: {ItemCount}, Weapons: {WeaponCount}/{MaximumWeapons}, Armor: {ArmorCount}/{MaximumArmor}, Consumables: {ConsumableCount}",
                level, items.Count, weaponCount, MaximumMerchantWeapons, armorCount, MaximumMerchantArmor,
                consumableCount);
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var item in items)
            {
                _logger.LogTrace(
                    "Generated merchant item {ItemName} for floor {FloorLevel}. Type: {ItemType}, Required level: {RequiredLevel}, Value: {ItemValue:F2}",
                    item.Name, level, item.ItemType, item.RequiredLevel, item.Value);
            }
        }

        return items;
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

    private List<Item> GenerateMerchantConsumables(List<Consumable> availableConsumables)
    {
        var selectedConsumables = new List<Item>();

        var durability = SelectMerchantTemplate<Item>([
            .. availableConsumables.Where(c => c.ConsumableType == ConsumableType.Durability)
        ]);

        var health = SelectMerchantTemplate<Item>([
            .. availableConsumables.Where(c => c.ConsumableType == ConsumableType.Health)
        ]);

        var resource = SelectMerchantTemplate<Item>([
            .. availableConsumables.Where(c => c.ConsumableType == ConsumableType.Resource)
        ]);

        if (durability is not null)
            selectedConsumables.Add(durability);

        if (health is not null)
            selectedConsumables.Add(health);

        if (resource is not null)
            selectedConsumables.Add(resource);

        return [.. selectedConsumables.Select(CreateItem)];
    }

    private List<Item> GenerateMerchantWeapons(List<Weapon> availableWeapons)
    {
        var selectedWeapons = new List<Weapon>();

        // Guarantee one Martial weapon if available.
        var martialWeapons = availableWeapons.Where(w => w.DamageType == DamageType.Martial).ToList();

        var martialWeapon = SelectMerchantTemplate(martialWeapons);

        if (martialWeapon is not null)
        {
            selectedWeapons.Add(martialWeapon);

            availableWeapons.RemoveAll(w => w.Name == martialWeapon.Name);

            _logger.LogTrace("Selected guaranteed Martial merchant weapon {WeaponName}.", martialWeapon.Name);
        }
        else
        {
            _logger.LogDebug("No Martial weapon templates available for guaranteed merchant selection.");
        }

        // Guarantee one Magical weapon if available.
        var magicalWeapons = availableWeapons.Where(w => w.DamageType == DamageType.Magical).ToList();

        var magicalWeapon = SelectMerchantTemplate(magicalWeapons);

        if (magicalWeapon is not null)
        {
            selectedWeapons.Add(magicalWeapon);

            availableWeapons.RemoveAll(w => w.Name == magicalWeapon.Name);

            _logger.LogTrace("Selected guaranteed Magical merchant weapon {WeaponName}.", magicalWeapon.Name);
        }
        else
        {
            _logger.LogDebug("No Magical weapon templates available for guaranteed merchant selection.");
        }

        // Fill remaining slots randomly.
        while (selectedWeapons.Count < MaximumMerchantWeapons && availableWeapons.Count > 0)
        {
            var weapon = SelectMerchantTemplate(availableWeapons);

            if (weapon is null)
                break;

            selectedWeapons.Add(weapon);
        }

        List<Item> items = [.. selectedWeapons.Select(CreateItem)];

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Generated {WeaponCount} merchant weapons. Martial: {MartialCount}, Magical: {MagicalCount}, Hybrid: {HybridCount}",
                items.Count,
                selectedWeapons.Count(w => w.DamageType == DamageType.Martial),
                selectedWeapons.Count(w => w.DamageType == DamageType.Magical),
                selectedWeapons.Count(w => w.DamageType == DamageType.Hybrid));
        }

        return items;
    }

    public List<Item> GetMerchantGifts(ArchetypeType type, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (!Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type));

        DamageType? weaponType = type switch
        {
            ArchetypeType.Martial => DamageType.Martial,
            ArchetypeType.Magical => DamageType.Magical,
            ArchetypeType.Hybrid => null,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        _logger.LogDebug(
            "Generating merchant gifts for archetype {ArchetypeType} at level {FloorLevel}. Required weapon type: {DamageType}",
            type, level, weaponType);

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        var availableWeapons = availableItems.OfType<Weapon>()
            .Where(w => PlayerEquipmentManager.IsWeaponDamageTypeCompatible(type, w.DamageType))
            .Where(w => weaponType == null || w.DamageType == weaponType)
            .ToList();

        List<Item> gifts =
        [
            .. GenerateUniqueItems([.. availableWeapons], 1),
            .. GenerateUniqueItems([.. availableItems.OfType<Armor>()], 1),
            .. GenerateUniqueItems([.. availableItems.OfType<Consumable>()], 1)
        ];

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Generated {GiftCount} merchant gifts for archetype {ArchetypeType} at level {FloorLevel}. Weapons: {WeaponCount}, Armor: {ArmorCount}, Consumables: {ConsumableCount}",
                gifts.Count, type, level, gifts.OfType<Weapon>().Count(),
                gifts.OfType<Armor>().Count(),
                gifts.OfType<Consumable>().Count());
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var gift in gifts)
            {
                _logger.LogTrace(
                    "Generated merchant gift {ItemName} for archetype {ArchetypeType}. Type: {ItemType}, Required level: {RequiredLevel}, Value: {ItemValue:F2}",
                    gift.Name, type, gift.ItemType, gift.RequiredLevel, gift.Value);
            }
        }

        return gifts;
    }

    public Item? TargetedStockRefresh(Item soldItem, int level)
    {
        ArgumentNullException.ThrowIfNull(soldItem);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        _logger.LogDebug(
            "Refreshing merchant stock for sold item {SoldItemName} at floor {FloorLevel}. Item type: {ItemType}",
            soldItem.Name, level, soldItem.ItemType);

        if (soldItem is not (Weapon or Armor or Consumable))
        {
            _logger.LogDebug(
                "Skipping targeted stock refresh for item {SoldItemName}: Item type {ItemType} is not eligible.",
                soldItem.Name, soldItem.ItemType);
            return null;
        }

        var availableItems = _itemDao.GetItemsAvailableAtLevel(level);

        List<Item> matchingItems = soldItem switch
        {
            Weapon weapon => [.. availableItems.OfType<Weapon>().Where(w => w.DamageType == weapon.DamageType)],

            Armor => [.. availableItems.OfType<Armor>()],

            Consumable consumable =>
                [.. availableItems.OfType<Consumable>().Where(c => c.ConsumableType == consumable.ConsumableType)],

            _ => []
        };

        _logger.LogDebug("Found {MatchingTemplateCount} matching merchant templates for sold item {SoldItemName}.",
            matchingItems.Count, soldItem.Name);

        if (matchingItems.Count == 0)
        {
            _logger.LogDebug(
                "Skipping targeted stock refresh for item {SoldItemName}: No matching templates available.",
                soldItem.Name);
            return null;
        }

        // Prefer a different item template.
        var alternativeItems = matchingItems
            .Where(item => !string.Equals(item.Name, soldItem.Name, StringComparison.Ordinal))
            .ToList();

        var candidates = alternativeItems.Count > 0 ? alternativeItems : matchingItems;

        if (alternativeItems.Count == 0)
        {
            _logger.LogDebug(
                "No alternative templates available for sold item {SoldItemName}. Allowing original item template.",
                soldItem.Name);
        }

        var selectedItem = candidates[_randomProvider.Next(candidates.Count)];

        var replacement = CreateItem(selectedItem);

        _logger.LogDebug(
            "Targeted stock refresh completed for floor {FloorLevel}. Sold item: {SoldItemName}, Replacement: {ReplacementItemName}, Replacement level: {ReplacementRequiredLevel}, Alternative selected: {AlternativeSelected}",
            level, soldItem.Name, replacement.Name, replacement.RequiredLevel, alternativeItems.Count > 0);

        return replacement;
    }

    public static int CalculateMinimumLootCount(int monsterCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(monsterCount);


        return (int)Math.Ceiling(monsterCount * MINIMUM_LOOT_COVERAGE);
    }

    public static decimal CalculateMaximumValuableBudget(decimal budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);

        return budget * MAXIMUM_BUDGET_MULTIPLIER;
    }

    public List<Item> GenerateDungeonLoot(int level, ArchetypeType archetypeType, int eliteCount, int regularMonsterCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegative(eliteCount);
        ArgumentOutOfRangeException.ThrowIfNegative(regularMonsterCount);

        if (!Enum.IsDefined(archetypeType))
            throw new ArgumentOutOfRangeException(nameof(archetypeType));

        _logger.LogDebug(
            "Generating dungeon loot at level {DungeonLevel}. Archetype: {ArchetypeType}, Elites: {EliteCount}, Regular monsters: {RegularMonsterCount}",
            level, archetypeType, eliteCount, regularMonsterCount);

        List<Item> generatedLoot = [];

        var reward = SelectDungeonReward(level, archetypeType);

        if (reward is not null)
            generatedLoot.Add(reward);

        var consumables = SelectDungeonConsumables(level, eliteCount);
        generatedLoot.AddRange(consumables);

        var valuables = SelectDungeonValuables(level, regularMonsterCount);
        generatedLoot.AddRange(valuables);

        _logger.LogDebug(
            "Generated dungeon loot at level {DungeonLevel}. Total items: {LootCount}, Boss reward: {HasBossReward}, Consumables: {ConsumableCount}, Valuables: {ValuableCount}, Total value: {TotalLootValue:F2}",
            level, generatedLoot.Count, reward is not null,
            consumables.Count, valuables.Count, generatedLoot.Sum(item => item.Value));

        return generatedLoot;
    }
    
    private Item? SelectDungeonReward(int level, ArchetypeType archetypeType)
    {
        var rewardOptions = _itemDao.GetDungeonReward(level, archetypeType);

        if (rewardOptions.Count == 0)
        {
            _logger.LogWarning(
                "No compatible dungeon boss reward templates available. Dungeon level: {DungeonLevel}, Archetype: {ArchetypeType}",
                level, archetypeType);

            return null;
        }

        var reward = CreateItem(rewardOptions[_randomProvider.Next(rewardOptions.Count)]);

        _logger.LogDebug(
            "Generated dungeon boss reward {ItemName}. Dungeon level: {DungeonLevel}, Required level: {RequiredLevel}, Item type: {ItemType}, Value: {ItemValue:F2}",
            reward.Name, level, reward.RequiredLevel, reward.ItemType, reward.Value);

        return reward;
    }

    private List<Item> SelectDungeonConsumables(int level, int eliteCount)
    {
        if (eliteCount == 0)
            return [];

        var availableConsumables = _itemDao.GetHealingConsumablesAtLevel(level);

        if (availableConsumables.Count == 0)
        {
            _logger.LogDebug(
                "No healing consumable templates available for dungeon level {DungeonLevel}.",
                level);

            return [];
        }

        var numAllowedConsumables = Math.Max(1, eliteCount / 2);

        List<Item> selectedConsumables = [];

        for (var c = 0; c < numAllowedConsumables; c++)
        {
            var template = availableConsumables[_randomProvider.Next(availableConsumables.Count)];

            selectedConsumables.Add(CreateItem(template));
        }

        _logger.LogDebug(
            "Generated {ConsumableCount} healing consumables for {EliteCount} elite monsters.",
            selectedConsumables.Count, eliteCount);

        return selectedConsumables;
    }

    private List<Item> SelectDungeonValuables(int level, int regularMonsterCount)
    {
        if (regularMonsterCount == 0)
            return [];

        var availableValuables = _itemDao.GetValuablesAvailableAtLevel(level);

        if (availableValuables.Count == 0)
        {
            _logger.LogDebug(
                "No valuable templates available for dungeon level {DungeonLevel}.",
                level);

            return [];
        }

        var valuableMin = Math.Max(1, (int)Math.Ceiling(regularMonsterCount / 4M));
        var valuableMax = Math.Max(valuableMin, regularMonsterCount / 2);

        var numAllowedValuables = _randomProvider.Next(valuableMin, valuableMax + 1);

        List<Item> selectedValuables = [];

        for (var v = 0; v < numAllowedValuables; v++)
        {
            var template = availableValuables[_randomProvider.Next(availableValuables.Count)];

            selectedValuables.Add(CreateItem(template));
        }

        _logger.LogDebug(
            "Generated {ValuableCount} valuables for {RegularMonsterCount} regular monsters. Minimum: {MinimumValuables}, Maximum: {MaximumValuables}",
            selectedValuables.Count, regularMonsterCount, valuableMin, valuableMax);

        return selectedValuables;
    }
}