using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.PlayableCharacters;

public class Player(IRandomProvider randomProvider) : IPlayer
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly PlayerCombatBehavior _combat = new(randomProvider);
    private readonly ActionLogger _actionLogger = new();

    public Player() : this(new RandomProvider())
    {
    }

    #region Persisted Properties

    public int Id { get; set; }
    public int Level { get; set; }
    public string Name { get; set; }
    public int MaxHealth { get; set; }

    public int ArchetypeId { get; set; }
    public virtual Archetype Archetype { get; set; } = null!;

    public virtual Inventory Inventory { get; set; } = null!;

    public int? RoomId { get; set; }
    public virtual Room? CurrentRoom { get; set; }

    #endregion

    #region Runtime Properties

    [NotMapped] public int CurrentHealth { get; set; }
    [NotMapped] public decimal DodgeChance { get; set; } = 0.01M;

    [NotMapped] public ActiveEffectManager ActiveEffectManager { get; } = new();
    [NotMapped] public IReadOnlyDictionary<long, string> ActionItems => _actionLogger.ActionItems;
    [NotMapped] public List<IEquippable> Equipment { get; set; } = [];

    public event Action<Player, ITargetable, AttackResolutionResult, int>? BasicAttackResolved;

    #endregion

    #region Statistics

    public decimal GetBaseStat(StatType stat) => PlayerStatCalculator.GetBaseStat(this, stat);

    public decimal GetStat(StatType stat) => PlayerStatCalculator.GetStat(this, stat);

    public decimal GetEffectiveDodgeChance() => PlayerStatCalculator.GetEffectiveDodgeChance(this);

    public PlayerDamageModifiers GetDamageModifiers(ElementType? element) => PlayerStatCalculator.GetDamageModifiers(this, element);

    #endregion

    #region Combat

    public void ConfigureDamageResolver(ILogger<DamageResolver> logger) => _combat.ConfigureDamageResolver(logger);

    public AttackResolutionResult Attack(ITargetable target)
    {
        ArgumentNullException.ThrowIfNull(target);

        var targetHealthBefore = target switch
        {
            Player playerTarget => playerTarget.CurrentHealth,
            Monsters.Monster monsterTarget => monsterTarget.CurrentHealth,
            _ => 0
        };

        var result = _combat.Attack(this, target);

        BasicAttackResolved?.Invoke(this, target, result, targetHealthBefore);

        return result;
    }

    public virtual AttackResolutionResult TakeDamage(AttackDamage attack) => _combat.TakeDamage(this, attack);

    public DoTEffectResult ApplyElementalDamage(decimal damage, ElementType element) => PlayerCombatBehavior.ApplyElementalDamage(this, damage, element);

    public virtual void Heal(decimal regainedHealth) => PlayerCombatBehavior.Heal(this, regainedHealth);

    #endregion

    #region Equipment

    public void Equip(Item item) => PlayerEquipmentManager.Equip(this, item);

    public void Unequip(Item item) => PlayerEquipmentManager.Unequip(this, item);

    public void RebuildEquipment() => PlayerEquipmentManager.RebuildEquipment(this);

    public void EquipRune(IEquippable item, InventoryRune rune) => PlayerEquipmentManager.EquipRune(this, item, rune);

    #endregion

    #region Initialization and Progression

    public void Initialize()
    {
        Level = 1;
        DodgeChance = 0.01M;
        MaxHealth = HealthProgressionCalculator.CalculateInitialHealth(Archetype.HealthBase);

        Inventory = new Inventory
        {
            Gold = _random.Next(15, 24),
            Capacity = (decimal)Math.Round((_random.NextDouble() * 10 + 15), 2),
            Items = [],
            Runes = [],
            Ingredients = [],
            Player = this
        };

        foreach (var skill in Archetype.Skills)
        {
            skill.InitializeSkill(Level);
        }

        CurrentHealth = MaxHealth;
        Archetype.InitializeResource();
    }

    public void LevelUp()
    {
        var newLevel = checked(Level + 1);
        var goldReward = _random.Next(8, 13);

        var newGold = checked(Inventory.Gold + newLevel * (decimal)goldReward);

        // Maximum possible health increase.
        var maxPossibleBoost = Archetype.HealthBase;

        // Validate health and capacity before leveling the archetype.
        _ = checked(MaxHealth + maxPossibleBoost);

        var maxCapacityIncrease = Math.Round(maxPossibleBoost * 0.8M, 2);

        _ = checked(Inventory.Capacity + maxCapacityIncrease);

        // Calculate archetype progression and randomized health growth.
        var boost = Archetype.LevelUpWithHealthIncrease(newLevel);

        // Apply the level-up.
        Level = newLevel;

        MaxHealth = checked(MaxHealth + boost);
        CurrentHealth = MaxHealth;

        Inventory.Gold = newGold;
        Inventory.Capacity = checked(Inventory.Capacity + Math.Round(boost * 0.8M, 2));

        ActiveEffectManager.ClearAll();
    }

    #endregion

    #region Resource Management

    public void UseResource(int cost) => Archetype.UseResource(cost);

    public void RefundResource(int cost) => Archetype.RefundResource(cost);

    public virtual void RecoverResource(int recoveryPower) => Archetype.RecoverResource(recoveryPower);

    public void RecoverAllResourcePower() => Archetype.InitializeResource();

    #endregion

    #region Inventory Management

    public void Loot(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (monster.CurrentHealth >= 1)
        {
            throw new TreasureException(
                $"You think it might be better to defeat {monster.Name} before trying to take its treasure.");
        }

        var loot = monster.Loot() ?? throw new TreasureException($"{monster.Name} has no treasure to loot.");

        try
        {
            Inventory.AddItem(loot);
        }
        catch (Exception ex) when (ex is ItemException or InventoryException or OverflowException)
        {
            monster.SetLoot(loot);
            throw new TreasureException(ex.Message, ex);
        }

        AddActionItem(InventoryActionMessages.PlayerLootsItem(loot.Name, monster.Name));
    }

    public void Sell(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item is IEquippable e && e.IsEquipped())
            throw new InvalidOperationException("Cannot sell an equipped item.");

        Inventory.Sell(item);
    }

    public void Buy(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        Inventory.Buy(item);
    }

    #endregion

    #region Gold Management

    public decimal AvailableGold() => Inventory.Gold;

    public void ConsumeGold(decimal value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

        var price = GoldCalculator.Round(value);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        if (price > Inventory.Gold)
            throw new InventoryException("You don't have enough gold!");

        var newAmount = checked(Inventory.Gold - price);

        Inventory.Gold = newAmount;
    }

    public void RefundGold(decimal value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

        var refund = GoldCalculator.Round(value);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(refund);

        var newAmount = checked(Inventory.Gold + refund);

        Inventory.Gold = newAmount;
    }

    #endregion

    #region Rune and Ingredient Management

    public InventoryRune? GetRune(int runeId, int tier)
    {
        return Inventory.Runes.SingleOrDefault(r => r.RuneId == runeId && r.Tier == tier);
    }

    public InventoryIngredient? GetEssence(int essenceId)
    {
        return Inventory.Ingredients.SingleOrDefault(ii => ii.IngredientId == essenceId);
    }

    public void RemoveRune(int runeId, int tier, int quantity) => Inventory.RemoveRune(runeId, tier, quantity);

    public void RemoveIngredient(InventoryIngredient ingredient, int quantity) => Inventory.RemoveIngredient(ingredient, quantity);

    public void AddIngredient(Ingredient ingredient, int quantity) => Inventory.AddIngredient(ingredient, quantity);

    public void AddRune(Rune rune, int tier) => Inventory.AddRune(rune, tier);

    #endregion

    #region Crafting Queries

    public List<Recipe> GetCraftableRecipes(List<Recipe> allRecipes)
    {
        return
        [
            .. allRecipes
                .Where(r => r.Ingredients.Any())
                .Where(r => r.Ingredients.All(ri =>
                    Inventory.Ingredients.Any(ii =>
                        ii.IngredientId == ri.IngredientId &&
                        ii.Quantity >= ri.Quantity)))
        ];
    }

    public List<InventoryRune> GetDestroyableRunes()
    {
        return [.. Inventory.Runes.Where(ir => ir.GetNumberOfUnequippedCopies() >= 1)];
    }

    public List<InventoryRune> GetFuseableRunes()
    {
        return
        [
            .. Inventory.Runes.Where(ir =>
                ir.GetNumberOfUnequippedCopies() >= 3 &&
                (ir.Rune.Rarity != RarityLevel.Mythic || ir.Tier != 3))
        ];
    }

    public List<InventoryIngredient> GetTransmutableEssence()
    {
        return
        [
            .. Inventory.Ingredients.Where(ii =>
                ii.Ingredient.ComponentType == ComponentType.Essence &&
                ii is { Quantity: >= 5, Ingredient.EssenceRarity: not null } &&
                ii.Ingredient.EssenceRarity != RarityLevel.Mythic)
        ];
    }

    #endregion

    #region Action Logging

    public void ClearActionItems() => _actionLogger.Clear();

    public virtual void AddActionItem(string action) => _actionLogger.Log(action);

    public void AddActionItem(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        _actionLogger.Log(CombatActionMessages.PlayerUsesSkill(skill.Name));
    }

    #endregion
}