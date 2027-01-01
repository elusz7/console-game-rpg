using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.PlayableCharacters.Behaviors;

public class PlayerEquipmentManager(IRandomProvider randomProvider)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    #region Equipment Queries

    public static decimal EquippedDefense(Player player)
    {
        return ArmorContributionCalculator.CalculateArmorContribution(EquippedArmor(player).Select(a => a.DefensePower));
    }

    public static decimal EquippedResistance(Player player)
    {
        return ArmorContributionCalculator.CalculateArmorContribution(EquippedArmor(player).Select(a => a.Resistance));
    }

    public static int EquippedResilience(Player player, ElementType? element)
    {
        ArgumentNullException.ThrowIfNull(player);

        if (element == null)
            return 0;

        return EquippedArmor(player)
            .Where(a => a.EquippedRune != null &&
                        a.EquippedRune.InventoryRune.Rune.Element == element)
            .Sum(a => a.GetEquippedRuneElementalPower());
    }

    public static int EquippedAttack(Player player)
    {
        return EquippedWeapon(player)?.AttackPower ?? 0;
    }

    public static List<Armor> EquippedArmor(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return [.. player.Equipment.OfType<Armor>()];
    }

    public static Weapon? EquippedWeapon(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return player.Equipment.OfType<Weapon>().FirstOrDefault();
    }

    public static bool IsWeaponDamageTypeCompatible(ArchetypeType archetypeType, DamageType damageType)
    {
        return archetypeType switch
        {
            ArchetypeType.Martial => damageType is DamageType.Martial or DamageType.Hybrid,

            ArchetypeType.Magical => damageType is DamageType.Magical or DamageType.Hybrid,

            ArchetypeType.Hybrid => damageType is DamageType.Martial or DamageType.Magical or DamageType.Hybrid,

            _ => false
        };
    }

    #endregion

    #region Equipment Management

    public static void Equip(Player player, Item item)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);

        if (item.Inventory?.Player != player)
            throw new ItemNotFoundException("This item is not in your inventory.");

        if (item.RequiredLevel > player.Level)
            throw new EquipmentException("Your level is too low to equip this item");

        if (item.Durability < 1)
            throw new EquipmentException("This item is broken and cannot be equipped");

        switch (item)
        {
            case Weapon weapon:
                EquipWeapon(player, weapon);
                break;

            case Armor armor:
                EquipArmor(player, armor);
                break;

            default:
                throw new EquipmentException($"Cannot equip {item.Name}");
        }

        if (item is ICursable c && c.IsCursed())
            EnactCursedEffect(player, c);
    }

    private static void EquipWeapon(Player player, Weapon newWeapon)
    {
        if (!IsWeaponDamageTypeCompatible(player.Archetype.ArchetypeType, newWeapon.DamageType))
            throw new EquipmentException($"You cannot equip weapons that deal {newWeapon.DamageType} damage");

        var weapon = EquippedWeapon(player);

        if (weapon != null)
            Unequip(player, weapon);

        newWeapon.Equip();
        player.Equipment.Add(newWeapon);

        player.AddActionItem(EquipmentActionMessages.PlayerEquips(newWeapon.Name));
    }

    private static void EquipArmor(Player player, Armor newArmor)
    {
        var armorPiece = player.Equipment.OfType<Armor>().FirstOrDefault(a => a.ArmorType == newArmor.ArmorType);

        if (armorPiece != null)
            Unequip(player, armorPiece);

        newArmor.Equip();
        player.Equipment.Add(newArmor);

        player.AddActionItem(EquipmentActionMessages.PlayerEquips(newArmor.Name));
    }

    public static void Unequip(Player player, Item item)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);

        if (item is IEquippable equippableItem && player.Equipment.Contains(equippableItem))
        {
            player.Equipment.Remove(equippableItem);
            equippableItem.Unequip();

            player.AddActionItem(EquipmentActionMessages.PlayerUnequips(item.Name));
        }
    }

    public static void RebuildEquipment(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        player.Equipment.Clear();

        var equippedItems = player.Inventory.Items.OfType<IEquippable>()
            .Where(i => i.IsEquipped());

        player.Equipment.AddRange(equippedItems);
    }

    private static void EnactCursedEffect(Player player, ICursable cursedItem)
    {
        var cursedDeduction = Math.Max(1, (int)Math.Floor(player.MaxHealth * 0.1M));

        player.CurrentHealth -= cursedDeduction;
        player.MaxHealth -= cursedDeduction;

        player.AddActionItem(EquipmentActionMessages.PlayerCursed(cursedDeduction));

        cursedItem.TargetCursed();

        if (player.CurrentHealth <= 0)
            throw new PlayerDeathException();
    }

    #endregion

    #region Equipment Durability

    public void CheckArmorDurability(Player player, DamageType? damageType)
    {
        ArgumentNullException.ThrowIfNull(player);

        var armor = player.Equipment.OfType<Armor>();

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

            DamageType.Hybrid => GetHybridDamageArmor(player, armor),

            _ => null
        };

        if (damagedArmor != null)
            ApplyEquipmentWear(player, damagedArmor);
    }

    private Armor? GetHybridDamageArmor(Player player, IEnumerable<Armor> armor)
    {
        var defense = player.GetStat(StatType.Defense);
        var resistance = player.GetStat(StatType.Resistance);

        var relevantArmor = defense > resistance
            ? armor.Where(a => a.DefensePower > 0)
            : resistance > defense
                ? armor.Where(a => a.Resistance > 0)
                : armor.Where(a => a.DefensePower > 0 || a.Resistance > 0);

        return relevantArmor
            .OrderBy(_ => _random.Next())
            .FirstOrDefault();
    }

    public static void CheckWeaponDurability(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var weapon = EquippedWeapon(player);

        if (weapon != null)
            ApplyEquipmentWear(player, weapon);
    }

    #endregion

    #region Rune Management

    public static void EquipRune(Player player, IEquippable item, InventoryRune rune)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rune);

        if (item is not Item equipment || !player.Inventory.Items.Contains(equipment))
        {
            throw new EquipmentException("You don't have that equipment in your inventory!");
        }

        if (!player.Inventory.Runes.Contains(rune))
            throw new InventoryException("You don't have the rune in your inventory!");

        var newEquippedRune = player.Inventory.CreateEquippedRune(rune);

        switch (item)
        {
            case Weapon w:
                newEquippedRune.Weapon = w;
                break;

            case Armor a:
                newEquippedRune.Armor = a;
                break;

            default:
                throw new EquipmentException("Only weapons and armor can have runes!");
        }

        // Validate rune availability and ownership
        // before modifying equipment.
        rune.ValidateEquippedRune(newEquippedRune);

        // Validate the existing rune relationship before replacement.
        var oldEquippedRune = item.EquippedRune;

        if (oldEquippedRune != null &&
            !oldEquippedRune.InventoryRune.EquippedRunes.Contains(oldEquippedRune))
        {
            throw new RuneNotFoundException("The equipped rune was not found in its inventory!");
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

    #endregion

    private static void ApplyEquipmentWear(Player player, Item item)
    {
        try
        {
            item.Use();
        }
        catch (ItemDurabilityException)
        {
            if (item is IEquippable equipment)
            {
                player.Equipment.Remove(equipment);
                equipment.Unequip();
            }

            player.AddActionItem(EquipmentActionMessages.EquipmentBreaks(item.Name));
        }
    }
}