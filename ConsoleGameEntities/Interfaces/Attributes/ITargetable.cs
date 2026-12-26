using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Interfaces.Attributes;

public interface ITargetable
{
    ActiveEffectManager ActiveEffectManager { get; }

    AttackResolutionResult TakeDamage(AttackDamage attack);
    DoTEffectResult ApplyElementalDamage(decimal damage, ElementType element);

    void Heal(decimal regainedHealth);

    decimal GetBaseStat(StatType stat);
    decimal GetStat(StatType stat);

    IReadOnlyDictionary<long, string> ActionItems { get; }
    void AddActionItem(Skill skill);
    void AddActionItem(string action);
    void ClearActionItems();
}