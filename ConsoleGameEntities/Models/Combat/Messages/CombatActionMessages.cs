using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat.Messages;

public static class CombatActionMessages
{
    #region Attacks

    public static string PlayerAttack(string weaponName)
        => $"You attack with {weaponName}!";

    public static string MonsterAttack(string monsterName)
        => $"{monsterName} attacks!";

    public static string PlayerUsesSkill(string skillName)
        => $"You use {skillName}!";

    public static string MonsterUsesSkill(string monsterName, string skillName)
        => $"{monsterName} uses {skillName}!";

    #endregion

    #region Damage

    public static string PlayerTakesDamage(int damage, int currentHealth, int maxHealth)
        => $"You've taken {damage} damage! [{currentHealth} / {maxHealth}]";
    
    public static string PlayerDodges()
        => "You dodged the attack and took no damage!";

    public static string MonsterDodges(string monsterName)
        => $"{monsterName} dodged the attack and took no damage!";

    #endregion

    #region Elemental Damage

    public static string PlayerWeaponElementalAttack(decimal damage, ElementType element)
        => $"Your weapon is charged with primordial energy!\nIt deals an extra {damage:0.##} points of {element} damage!";

    public static string PlayerTakesElementalDamage(int damage, ElementType? element, int currentHealth, int maxHealth)
        => $"You've taken {damage} {GetElementLabel(element)} damage! [{currentHealth} / {maxHealth}]";

    public static string PlayerNegatesElementalDamage(ElementType? element, int currentHealth, int maxHealth)
        => $"You shrug off the {GetElementLabel(element)} damage! [{currentHealth} / {maxHealth}]";

    #endregion

    #region Elemental Damage Over Time

    public static string PlayerTakesElementalDoTDamage(ElementType element, int damage, int currentHealth, int maxHealth)
        => $"A {GetElementDotType(element)} effect drains your vitality for {damage} damage! [{currentHealth} / {maxHealth}]";

    public static string PlayerAppliesWeaponDoT(ElementDamageType damageType)
        => $"The {damageType} energy from your weapon lingers on the monster!";

    public static string PlayerStrengthensWeaponDoT(ElementDamageType damageType)
        => $"The {damageType} energy surges, intensifying its effect on the monster!";

    #endregion

    #region Elemental Status Effects

    public static string PlayerAppliesElementalStatus(ElementalStatusEffectType status)
        => $"The monster is afflicted with {status}!";

    public static string PlayerStrengthensElementalStatus(ElementalStatusEffectType status)
        => $"The monster's {status} effect grows stronger!";

    #endregion

    #region Healing

    public static string PlayerHeals(int restored, int currentHealth, int maxHealth)
        => $"You healed for {restored} health! [{currentHealth} / {maxHealth}]";
    
    #endregion
    
    #region Monster Attacks

public static string MonsterStandardAttack(string monsterName, decimal damage, DamageType damageType)
    => $"{monsterName} attacks for {damage:0.##} {damageType} damage!";

public static string MonsterElementalAttack(string monsterName, decimal damage, ElementType? element)
    => $"{monsterName} attacks for {damage:0.##} {GetElementLabel(element)} damage!";

#endregion

#region Monster Damage

public static string MonsterTakesDamage(string monsterName, int damage)
    => $"{monsterName} takes {damage} damage!";

public static string MonsterTakesElementalDamage(string monsterName, int damage, ElementType? element)
    => $"{monsterName} takes {damage} {GetElementLabel(element)} damage!";

public static string MonsterNegatesElementalDamage(string monsterName, ElementType? element)
    => $"{monsterName} shrugs off the {GetElementLabel(element)} damage!";

public static string MonsterDies(string monsterName)
    => $"{monsterName} is now dead.";

#endregion

#region Monster Healing

public static string MonsterHeals(string monsterName, int restored)
    => $"{monsterName} heals for {restored} health!";

#endregion

#region Monster Elemental Damage Over Time

public static string MonsterTakesElementalDoTDamage(string monsterName, ElementType element, int damage)
    => $"A {GetElementDotType(element)} hits {monsterName} for {damage} damage!";

public static string MonsterResistsElementalDoT(string monsterName, ElementType element)
    => $"{monsterName} resists the {GetElementDotType(element)} effect!";

public static string MonsterAppliesElementalDoT(ElementType element)
    => $"Primordial {GetElementDotType(element)} energy lingers after the attack.";

public static string MonsterStrengthensElementalDoT(ElementType element)
    => $"The primordial {GetElementDotType(element)} energy clinging to you surges with power!";

#endregion

#region Monster Elemental Status Effects

public static string MonsterAppliesElementalStatus(ElementType element)
    => $"Primordial {GetStatusEffectType(element)} energy saps your strength after the attack.";

public static string MonsterStrengthensElementalStatus(ElementType element)
    => $"The primordial {GetStatusEffectType(element)} energy sapping your strength surges with power!";

#endregion

#region Boss Mechanics

public static string BossPhaseChanged(string bossName, int phase)
    => $"Boss [{bossName}] has entered phase {phase}!";

#endregion

private static string GetElementLabel(ElementType? element)
{
    return element?.ToString() ?? "elemental";
}
}