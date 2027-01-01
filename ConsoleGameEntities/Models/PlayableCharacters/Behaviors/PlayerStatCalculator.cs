using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
namespace ConsoleGameEntities.Models.PlayableCharacters.Behaviors;

public static class PlayerStatCalculator
{
    public static decimal GetBaseStat(Player player, StatType stat)
    {
        ArgumentNullException.ThrowIfNull(player);

        return stat switch
        {
            StatType.Defense => PlayerEquipmentManager.EquippedDefense(player) + player.Archetype.DefenseBonus,
            StatType.Speed => player.Archetype.Speed,
            StatType.Attack => PlayerEquipmentManager.EquippedAttack(player) + player.Archetype.AttackBonus,
            StatType.Magic => PlayerEquipmentManager.EquippedAttack(player) + player.Archetype.MagicBonus,
            StatType.Resistance => PlayerEquipmentManager.EquippedResistance(player) + player.Archetype.ResistanceBonus,
            StatType.Health => player.CurrentHealth,
            _ => throw new StatTypeException("Player Get Base Stat")
        };
    }

    public static decimal GetStat(Player player, StatType stat)
    {
        if (stat == StatType.Health)
            return player.CurrentHealth;

        var baseStat = Math.Max(0M, GetBaseStat(player, stat));
        var modifier = player.ActiveEffectManager.GetStatModifier(stat, baseStat);

        return Math.Max(0M, baseStat + modifier);
    }

    public static decimal GetEffectiveDodgeChance(Player player)
    {
        return Math.Clamp(
            player.DodgeChance + GetStat(player, StatType.Speed) * 0.01M,
            0.0M,
            0.33M);
    }

    public static PlayerDamageModifiers GetDamageModifiers(Player player, ElementType? element)
    {
        return new PlayerDamageModifiers(
            GetStat(player, StatType.Defense),
            GetStat(player, StatType.Resistance),
            PlayerEquipmentManager.EquippedResilience(player, element));
    }

    public static decimal GetBasicAttackPower(Player player, DamageType weaponDamageType)
    {
        ArgumentNullException.ThrowIfNull(player);

        if (!Enum.IsDefined(weaponDamageType))
            throw new ArgumentOutOfRangeException(nameof(weaponDamageType));

        return player.Archetype.ArchetypeType switch
        {
            ArchetypeType.Martial => player.GetStat(StatType.Attack),

            ArchetypeType.Magical => player.GetStat(StatType.Magic),

            ArchetypeType.Hybrid => weaponDamageType switch
            {
                DamageType.Martial => player.GetStat(StatType.Attack),
                DamageType.Magical => player.GetStat(StatType.Magic),
                DamageType.Hybrid => (player.GetStat(StatType.Attack) + player.GetStat(StatType.Magic)) / 2M,

                _ => throw new ArgumentOutOfRangeException(nameof(weaponDamageType))
            },

            _ => throw new InvalidOperationException($"Unsupported archetype type: {player.Archetype.ArchetypeType}.")
        };
    }
}