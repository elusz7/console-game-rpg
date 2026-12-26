using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public sealed record PlayerDeathAttribution(
    PlayerDeathCause Cause,
    string? MonsterName,
    int? MonsterId,
    int? MonsterLevel,
    MonsterBehaviorType? Behavior,
    ThreatLevel? Threat,
    string? SkillName,
    string? PrecedingSupportSkillName,
    ElementType? Element,
    int PlayerHealthBefore,
    int FinalStandardDamage,
    int FinalElementalDamage,
    int Round)
{
    public bool HasMonsterAttribution => Behavior.HasValue && Threat.HasValue;
    public long FinalDamage => (long)FinalStandardDamage + FinalElementalDamage;

    public long ActualHealthRemoved => Math.Min(Math.Max(0, PlayerHealthBefore), FinalDamage);

    public long Overkill => Math.Max(0L, FinalDamage - ActualHealthRemoved);
}