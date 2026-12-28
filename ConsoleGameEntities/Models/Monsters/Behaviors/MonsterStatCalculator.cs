using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Behaviors;

public static class MonsterStatCalculator
{
    public static decimal GetBaseStat(Monster monster, StatType stat)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return stat switch
        {
            StatType.Defense => monster.DefensePower,
            StatType.Speed => monster.AggressionLevel,
            StatType.Attack or StatType.Magic => monster.AttackPower,
            StatType.Resistance => monster.Resistance,
            StatType.Health => monster.CurrentHealth,
            _ => throw new StatTypeException("Monster Get Base Stat")
        };
    }

    public static decimal GetStat(Monster monster, StatType stat)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (stat == StatType.Health)
            return monster.CurrentHealth;

        var baseStat = Math.Max(0M, GetBaseStat(monster, stat));
        var modifier = monster.ActiveEffectManager.GetStatModifier(stat, baseStat);

        return Math.Max(0M, baseStat + modifier);
    }

    public static decimal GetEffectiveOffensiveStat(Monster monster, DamageType damageType)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return damageType switch
        {
            DamageType.Martial => monster.GetStat(StatType.Attack),
            DamageType.Magical => monster.GetStat(StatType.Magic),
            DamageType.Hybrid => monster.GetStat(StatType.Attack) / 2M + monster.GetStat(StatType.Magic) / 2M,
            _ => throw new InvalidDataException("Damage Type not properly mapped to an enum.")
        };
    }

    public static decimal GetEffectiveDodgeChance(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return monster.DodgeChance + monster.GetStat(StatType.Speed) * 0.01M;
    }

    public static MonsterDamageModifiers GetDamageModifiers(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return new MonsterDamageModifiers(
            monster.GetStat(StatType.Defense),
            monster.GetStat(StatType.Resistance),
            monster.Resilience,
            monster.Vulnerability);
    }
}