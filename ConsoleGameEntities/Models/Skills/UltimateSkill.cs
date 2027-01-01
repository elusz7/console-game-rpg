using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Skills;

public class UltimateSkill : DamageSkill
{
    // Cooldown represents the charge-up time before the ultimate can be used again.
    [NotMapped] public bool IsReady => !IsOnCooldown;

    public override void InitializeSkill(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegative(Power);
        ArgumentOutOfRangeException.ThrowIfNegative(Cooldown);

        Reset();
    }

    public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
    {
        return ExecuteDamageSkill(caster, singleEnemy, multipleEnemies);
    }

    public override UltimateSkill Clone()
    {
        var clone = new UltimateSkill { DamageType = DamageType };

        CopyTo(clone);

        return clone;
    }
}