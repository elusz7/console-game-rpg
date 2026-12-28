using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
namespace ConsoleGame.Diagnostics.Models;

public sealed record DamageOption(Skill Skill, decimal DamagePerTarget)
{
    private int GetTargetsHit(int enemyCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);
        return Skill.TargetType switch
        {
            TargetType.SingleEnemy => 1,
            TargetType.AllEnemies => enemyCount,
            _ => throw new InvalidOperationException($"Damage skill '{Skill.Name}' has invalid target type '{Skill.TargetType}'.")
        };
    }

    public decimal GetExpectedDamage(int enemyCount) => DamagePerTarget * GetTargetsHit(enemyCount);
}