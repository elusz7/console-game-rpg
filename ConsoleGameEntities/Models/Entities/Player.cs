using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;

namespace ConsoleGameEntities.Models.Entities;

public class Player(IRandomProvider randomProvider) : IPlayer, IDamageResolverConfigurable
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    public Player() : this(new RandomProvider())
    {
    }

    [NotMapped] public ActiveEffectManager ActiveEffectManager { get; } = new();
    [NotMapped] public Dictionary<long, string> ActionItems { get; } = new();
    [NotMapped] private DamageResolver _damageResolver = new(randomProvider);
    public int Level { get; set; }
    public int Id { get; set; }
    public string Name { get; set; }
    [NotMapped] public int CurrentHealth { get; set; }
    [NotMapped] public double DodgeChance { get; set; } = 0.01;
    public int MaxHealth { get; set; }
    public int ArchetypeId { get; set; }
    public virtual Archetype Archetype { get; set; }
    public virtual Inventory Inventory { get; set; }
    public int? RoomId { get; set; }
    public virtual Room? CurrentRoom { get; set; }
    [NotMapped] public List<IEquippable> Equipment { get; set; } = [];
    
    public void ConfigureDamageResolver(ILogger<DamageResolver> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _damageResolver = new DamageResolver(_random, logger);
    }
    
    public AttackResolutionResult Attack(ITargetable target)
    {
        ArgumentNullException.ThrowIfNull(target);
        
        var damage = CalculatePlayerDamage();
        var weapon = damage.weapon;

        ElementType? element = damage.elemental > 0
            ? weapon.EquippedRune?.InventoryRune.Rune.Element //go the full path because not sure EquippedRune exists
            : null;

        var attack = new AttackDamage(
            damage.standard,
            weapon.DamageType,
            damage.elemental,
            element);

        AddActionItem($"You attack with {weapon.Name}!");

        if (damage.elemental > 0 && element != null)
        {
            AddActionItem($"Your weapon is charged with primordial energy!\nIt deals an extra {damage.elemental} points of {element} damage!");
        }

        var result = target.TakeDamage(attack);

        if (result is { IsDodged: false, FinalElementalDamage: > 0 })
        {
            if (weapon.ApplyEquippedRuneStatusEffect())
            {
                RegisterStatusEffect(weapon, target);
            }
            
            RegisterDotEffect(weapon, target);
        }

        CheckWeaponDurability();

        return result;
    }

    private (Weapon weapon, int standard, int elemental) CalculatePlayerDamage()
    {
        var weapon = EquippedWeapon()
                     ?? throw new EquipmentException("You need to equip a weapon before attacking.");

        var standardDamage = Archetype.ArchetypeType == ArchetypeType.Martial
            ? GetStat(StatType.Attack)
            : GetStat(StatType.Magic);

        var corruptedModifier = ActiveEffectManager.GetOutgoingDamageDecrease();

        var actualStandardDamage = Math.Max(0, standardDamage - corruptedModifier);
        var actualElementalDamage = Math.Max(0, weapon.GetEquippedRuneElementalPower() - corruptedModifier);

        if (actualStandardDamage == 0 && actualElementalDamage == 0)
            throw new AttackException("Your attack is completely suppressed!");

        return (weapon, actualStandardDamage, actualElementalDamage);
    }

    private void RegisterDotEffect(Weapon weapon, ITargetable target)
    {
        var rune = weapon.GetEquippedRune(); //can take the shortcu now because we know it exists
        var dotEffects = weapon.GetEquippedRuneDoT();

        var elementalDoTEffect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(rune.Element), dotEffects.dotDamage,
            rune.Duration, sourceCaster: this, sourceRune: rune);

        var dotResult = target.ActiveEffectManager.Register(elementalDoTEffect);
        if (dotResult.Registration == RegistrationStatus.Registered)
        {
            AddActionItem($"The {dotEffects.dotDamageType} energy from your weapon lingers on the monster!");
        }
        else if (dotResult.Registration == RegistrationStatus.Strengthened)
        {
            AddActionItem($"The {dotEffects.dotDamageType} energy surges, intensifying its effect on the monster!");
        } //Other Registration Statuses don't really matter here since they don't have any effect 
    }
    
    private void RegisterStatusEffect(Weapon weapon, ITargetable target)
    {
        var rune = weapon.GetEquippedRune();
        var statusEffect = weapon.GetEquippedRuneElementalStatusEffect();

        var statusActiveEffect = new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(statusEffect),
            weapon.GetEquippedRuneStatusEffectPower(),
            rune.Duration, sourceCaster: this, sourceRune: rune); //what did we decide on for the power of the effect?

        var statusResult = target.ActiveEffectManager.Register(statusActiveEffect);
        
        if (statusResult.Registration == RegistrationStatus.Registered)
        {
            AddActionItem($"The monster is afflicted with {statusEffect}!");
        }
        else if (statusResult.Registration == RegistrationStatus.Strengthened)
        {
            AddActionItem($"The monster's {statusEffect} effect grows stronger!");
        }
    }

    public virtual AttackResolutionResult TakeDamage(AttackDamage attack)
    {
        var resilience = EquippedResilience(attack.Element);
        
        var modifiers = new PlayerDamageModifiers(
            GetStat(StatType.Defense),
            GetStat(StatType.Resistance),
            resilience);

        var blindedBonus = CalculateBlindedBonus(attack.StandardDamage, attack.ElementalDamage);

        var updatedAttack = attack with { StandardDamage = checked(attack.StandardDamage + blindedBonus.StandardBonus), 
            ElementalDamage = checked(attack.ElementalDamage + blindedBonus.ElementalBonus) };
        
        var result = _damageResolver.ResolvePlayerDamage(
            updatedAttack,
            modifiers,
            GetEffectiveDodgeChance());

        if (result.IsDodged)
        {
            AddActionItem("You dodged the attack and took no damage!");
            return result;
        }
        
        var totalDamage =
            (long)result.FinalStandardDamage + result.FinalElementalDamage;

        CurrentHealth = (int)Math.Max(
            int.MinValue,
            (long)CurrentHealth - totalDamage);
        
        AddActionItem($"You've taken {result.FinalStandardDamage} damage! [{CurrentHealth} / {MaxHealth}]");

        if (result.FinalElementalDamage != 0)
        {
            AddActionItem($"You've taken {result.FinalElementalDamage} {result.Element} damage! [{CurrentHealth} / {MaxHealth}]");
        }

        if (result.IncomingElementalDamage != 0 && result.FinalElementalDamage == 0)
        {
            AddActionItem($"You shrug off the {result.Element} damage! [{CurrentHealth} / {MaxHealth}]");
        }
        
        CheckArmorDurability(result.StandardDamageType);
        
        if (CurrentHealth <= 0)
            return result with {TargetDied = true};

        return result;
    }

    private (int StandardBonus, int ElementalBonus) CalculateBlindedBonus(int standardDamage, int elementalDamage)
    {
        var blindedBonus = ActiveEffectManager.GetIncomingDamageIncrease();

        var standardBlindedBonus = 0;
        var elementalBlindedBonus = 0;

        var hasStandardDamage = standardDamage > 0;
        var hasElementalDamage = elementalDamage > 0;

        if (hasStandardDamage && hasElementalDamage)
        {
            standardBlindedBonus = blindedBonus / 2 + blindedBonus % 2;
            elementalBlindedBonus = blindedBonus / 2;
        }
        else if (hasStandardDamage)
        {
            standardBlindedBonus = blindedBonus;
        }
        else if (hasElementalDamage)
        {
            elementalBlindedBonus = blindedBonus;
        }

        return (standardBlindedBonus, elementalBlindedBonus);
    }

    public DoTEffectResult ApplyElementalDamage(int damage, ElementType element)
    {
        var resilience = EquippedResilience(element);
        
        var actualDamage = Math.Max(0, damage - resilience);
        
        CurrentHealth = (int)Math.Max(
            int.MinValue,
            (long)CurrentHealth - actualDamage);
        bool dead = CurrentHealth <= 0;

        if (actualDamage > 0)
            AddActionItem($"A {GetElementDotType(element)} effect drains your vitality! [{CurrentHealth} / {MaxHealth}]");
        
        return new DoTEffectResult(damage, actualDamage, element, dead);
    }

    public virtual void Heal(int regainedHealth)
    {
        if (regainedHealth < 0)
            throw new ArgumentOutOfRangeException(
                nameof(regainedHealth),
                "Healing amount cannot be negative.");

        var frozenReduction = ActiveEffectManager.GetHealingReduction();
        
        var actualHealing = Math.Max(
            0L,
            (long)regainedHealth - frozenReduction);

        var availableHealth = Math.Max(
            0L,
            (long)MaxHealth - CurrentHealth);

        var healedAmount = (int)Math.Min(
            actualHealing,
            availableHealth);

        CurrentHealth += healedAmount;
        
        AddActionItem($"You healed for {healedAmount} health! [{CurrentHealth} / {MaxHealth}]");
    }

    public void LevelUp()
    {
        var newLevel = checked(Level + 1);
        var goldReward = _random.Next(8, 13);

        var newGold = checked(
            Inventory.Gold +
            newLevel * (decimal)goldReward);

        // Maximum possible health increase.
        var maxPossibleBoost = Archetype.HealthBase;

        // Validate health and capacity before leveling the archetype.
        _ = checked(MaxHealth + maxPossibleBoost);

        var maxCapacityIncrease =
            Math.Round(maxPossibleBoost * 0.8M, 2);

        _ = checked(Inventory.Capacity + maxCapacityIncrease);

        // Calculate archetype progression and randomized health growth.
        var boost = Archetype.LevelUpWithHealthIncrease(newLevel);

        // Apply the level-up.
        Level = newLevel;

        MaxHealth = checked(MaxHealth + boost);
        CurrentHealth = MaxHealth;

        Inventory.Gold = newGold;
        Inventory.Capacity = checked(
            Inventory.Capacity + Math.Round(boost * 0.8M, 2));

        ActiveEffectManager.ClearAll();
    }

    public int GetStat(StatType stat)
    {
        return stat switch
        {
            StatType.Defense => Math.Max(0,
                EquippedDefense() + Archetype.DefenseBonus + ActiveEffectManager.GetStatModifier(StatType.Defense)),
            StatType.Speed => Math.Max(0, Archetype.Speed + ActiveEffectManager.GetStatModifier(StatType.Speed)),
            StatType.Attack => Math.Max(0,
                EquippedAttack() + Archetype.AttackBonus + ActiveEffectManager.GetStatModifier(StatType.Attack)),
            StatType.Magic => Math.Max(0, EquippedAttack() + Archetype.MagicBonus + ActiveEffectManager.GetStatModifier(StatType.Magic)),
            StatType.Resistance => Math.Max(0, EquippedResistance() + Archetype.ResistanceBonus + ActiveEffectManager.GetStatModifier(StatType.Resistance)),
            StatType.Health => CurrentHealth,
            _ => throw new StatTypeException("Player Get Stat")
        };
    }
    
    public double GetEffectiveDodgeChance()
    {
        return Math.Clamp(
            DodgeChance + GetStat(StatType.Speed) * 0.01,
            0.0,
            0.33);
    }

    public void Equip(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        
        if (item.Inventory?.Player != this)
            throw new ItemNotFoundException("This item is not in your inventory.");

        if (item.RequiredLevel > Level)
            throw new EquipmentException("Your level is too low to equip this item");

        if (item.Durability < 1)
            throw new EquipmentException("This item is broken and cannot be equipped");

        if (item is Weapon newWeapon)
        {
            if ((newWeapon.DamageType == DamageType.Martial && Archetype.ArchetypeType == ArchetypeType.Magical)
                || (newWeapon.DamageType == DamageType.Magical && Archetype.ArchetypeType == ArchetypeType.Martial))
                throw new EquipmentException($"You cannot equip weapons that deal {newWeapon.DamageType} damage");

            //can only have 1 weapon equipped
            var weapon = Equipment.OfType<Weapon>().FirstOrDefault();

            if (weapon != null)
            {
                weapon.Unequip();
                Equipment.Remove(weapon);
                AddActionItem($"You unequipped {weapon.Name}.");
            }

            newWeapon.Equip();
            Equipment.Add(newWeapon);
            AddActionItem($"You equipped {newWeapon.Name}.");
        }
        else if (item is Armor newArmor)
        {
            var armorPiece = Equipment.OfType<Armor>().FirstOrDefault(a => a.ArmorType == newArmor.ArmorType);

            if (armorPiece != null)
            {
                armorPiece.Unequip();
                Equipment.Remove(armorPiece);
                AddActionItem($"You unequipped {armorPiece.Name}.");
            }

            newArmor.Equip();
            Equipment.Add(newArmor);
            AddActionItem($"You equipped {newArmor.Name}.");
        }
        else
        {
            throw new EquipmentException($"Cannot equip {item.Name}");
        }

        if (item is ICursable c && c.IsCursed())
            EnactCursedEffect(c);
    }

    public void RebuildEquipment()
    {
        Equipment.Clear();

        var equippedItems = Inventory.Items.OfType<IEquippable>()
            .Where(i => i.IsEquipped());

        Equipment.AddRange(equippedItems);
    }

    private void EnactCursedEffect(ICursable cursedItem)
    {
        var cursedDeduction = Math.Max(1, (int)Math.Floor(MaxHealth * 0.1));

        CurrentHealth -= cursedDeduction;
        MaxHealth -= cursedDeduction;

        AddActionItem($"You have been cursed! Your max health has been lowered by {cursedDeduction}!");

        cursedItem.TargetCursed();
        
        if (CurrentHealth <= 0)
            throw new PlayerDeathException();
    }

    private int EquippedDefense()
    {
        var equippedArmor = EquippedArmor();

        if (equippedArmor.Count == 0)
            return 0;

        var totalDefense = equippedArmor.Sum(a => a.DefensePower);
        var averageDefense = totalDefense / equippedArmor.Count;

        return averageDefense;
    }

    private int EquippedResistance()
    {
        var equippedArmor = EquippedArmor();

        if (equippedArmor.Count == 0)
            return 0;

        var totalResistance = equippedArmor.Sum(a => a.Resistance);
        var averageResistance = totalResistance / equippedArmor.Count;

        return averageResistance;
    }

    private int EquippedResilience(ElementType? element)
    {
        if (element == null)
            return 0;
        
        return EquippedArmor()
            .Where(a => a.EquippedRune != null &&
                        a.EquippedRune.InventoryRune.Rune.Element == element)
            .Sum(a => a.GetEquippedRuneElementalPower());
    }

    private List<Armor> EquippedArmor()
    {
        return [..Equipment.OfType<Armor>()];
    }

    private int EquippedAttack()
    {
        return EquippedWeapon()?.AttackPower ?? 0;
    }

    private Weapon? EquippedWeapon()
    {
        return Equipment.OfType<Weapon>().FirstOrDefault();
    }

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
        
        AddActionItem($"You found {loot.Name} on {monster.Name}!");
    }

    public void Unequip(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        
        if (item is IEquippable equippableItem && Equipment.Contains(equippableItem))
        {
            Equipment.Remove(equippableItem);
            equippableItem.Unequip();
            AddActionItem($"You unequipped {item.Name}.");
        }
    }

    private void CheckArmorDurability(DamageType? damageType)
    {
        var armor = Equipment.OfType<Armor>();

        var damagedArmor = damageType switch
        {
            DamageType.Martial => armor
                .Where(a => a.DefensePower > 0)
                .OrderBy(_ => _random.Next())
                .FirstOrDefault(),

            DamageType.Magical => armor
                .Where(a => a.Resistance > 0)
                .OrderBy(_ => _random.Next())
                .FirstOrDefault(),

            DamageType.Hybrid => GetHybridDamageArmor(armor),

            _ => null
        };

        if (damagedArmor != null)
        {
            try
            {
                damagedArmor.Use();
            }
            catch (ItemDurabilityException)
            {
                Equipment.Remove(damagedArmor);
                damagedArmor.Unequip();
                AddActionItem($"Your {damagedArmor.Name} broke and can't be used anymore.");
            }
        }
    }
    
    private Armor? GetHybridDamageArmor(IEnumerable<Armor> armor)
    {
        var defense = GetStat(StatType.Defense);
        var resistance = GetStat(StatType.Resistance);

        var relevantArmor = defense > resistance
            ? armor.Where(a => a.DefensePower > 0)
            : resistance > defense
                ? armor.Where(a => a.Resistance > 0)
                : armor.Where(a => a.DefensePower > 0 || a.Resistance > 0);

        return relevantArmor
            .OrderBy(_ => _random.Next())
            .FirstOrDefault();
    }

    private void CheckWeaponDurability()
    {
        var weapon = Equipment.OfType<Weapon>().FirstOrDefault();
        if (weapon != null)
        {
            try
            {
                weapon.Use();
            }
            catch (ItemDurabilityException)
            {
                Equipment.Remove(weapon);
                weapon.Unequip();
                AddActionItem($"Your {weapon.Name} broke and can't be used anymore.");
            }
        }
    }

    public void ClearActionItems()
    {
        ActionItems.Clear();
    }

    public virtual void AddActionItem(string action)
    {
        var key = DateTime.Now.Ticks;
        while (ActionItems.ContainsKey(key)) key++;

        ActionItems.Add(key, action);
    }

    public void AddActionItem(Skill skill)
    {
        var key = DateTime.Now.Ticks;
        while (ActionItems.ContainsKey(key)) key++;

        ActionItems.Add(key, $"You use {skill.Name}!");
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

    public void Initialize()
    {
        Level = 1;
        DodgeChance = 0.01;
        MaxHealth = (int)Math.Round(Archetype.HealthBase * 1.5);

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
    
    public void UseResource(int cost)
    {
        Archetype.UseResource(cost);
    }

    public void RefundResource(int cost)
    {
        Archetype.RefundResource(cost);
    }

    public virtual void RecoverResource(int recoveryPower)
    {
        Archetype.RecoverResource(recoveryPower);
    }

    public void RecoverAllResourcePower() => Archetype.InitializeResource();
    
    public void EquipRune(IEquippable item, InventoryRune rune)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rune);

        if (item is not Item equipment ||
            !Inventory.Items.Contains(equipment))
        {
            throw new EquipmentException(
                "You don't have that equipment in your inventory!");
        }

        if (!Inventory.Runes.Contains(rune))
            throw new InventoryException(
                "You don't have the rune in your inventory!");

        var newEquippedRune = Inventory.CreateEquippedRune(rune);

        switch (item)
        {
            case Weapon w:
                newEquippedRune.Weapon = w;
                break;

            case Armor a:
                newEquippedRune.Armor = a;
                break;

            default:
                throw new EquipmentException(
                    "Only weapons and armor can have runes!");
        }

        // Validate rune availability and ownership
        // before modifying equipment.
        rune.ValidateEquippedRune(newEquippedRune);

        // Validate the existing rune relationship before replacement.
        var oldEquippedRune = item.EquippedRune;

        if (oldEquippedRune != null &&
            !oldEquippedRune.InventoryRune.EquippedRunes.Contains(oldEquippedRune))
        {
            throw new RuneNotFoundException(
                "The equipped rune was not found in its inventory!");
        }

        // Equip or replace the rune.
        if (oldEquippedRune != null)
            item.ReplaceRune(newEquippedRune);
        else
            item.EquipRune(newEquippedRune);

        // Update inventory relationships.
        rune.AddEquippedRune(newEquippedRune);

        if (oldEquippedRune != null)
            oldEquippedRune.InventoryRune.RemoveEquippedRune(oldEquippedRune);
    }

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
        return [..Inventory.Runes.Where(ir => ir.GetNumberOfUnequippedCopies() >= 1)];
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
                ii.Quantity >= 5 &&
                ii.Ingredient.EssenceRarity != null &&
                ii.Ingredient.EssenceRarity != RarityLevel.Mythic)
        ];
    }
    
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

    public decimal AvailableGold() => Inventory.Gold;

    public void ConsumeGold(decimal value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

        var price = GoldCalculator.Round(value);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        if (price > Inventory.Gold)
            throw new InventoryException(
                "You don't have enough gold!");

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
}