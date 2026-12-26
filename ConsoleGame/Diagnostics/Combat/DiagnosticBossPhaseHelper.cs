using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticBossPhaseHelper
{
    public const int MAXIMUM_PHASES = 3;

    public static void EvaluatePhases(BossMonster boss, Action<BossMonster, int> evaluate)
    {
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(evaluate);

        var neutral = Enum.GetValues<ElementType>()
            .First(e => e != boss.Resilience && e != boss.Vulnerability);

        for (var phase = 1; phase <= MAXIMUM_PHASES; phase++)
        {
            if (boss.CurrentHealth <= 0)
                throw new InvalidOperationException($"Boss {boss.Name} died before phase {phase}.");

            evaluate(boss, phase);

            var result = boss.ApplyElementalDamage(boss.CurrentHealth, neutral);

            if (result.TargetDied != (phase == MAXIMUM_PHASES))
                throw new InvalidOperationException($"Unexpected boss death state at phase {phase}: {boss.Name}.");
        }
    }
}