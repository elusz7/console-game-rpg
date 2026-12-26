using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;

namespace ConsoleGame.Diagnostics.Validation;

public static class BossProgressionValidator
{
    public static void Validate(BossBattleStats s, int expected)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentOutOfRangeException.ThrowIfNegative(expected);

        if (s.Attempts != expected)
            throw new InvalidOperationException(
                $"Boss battle sample count does not reconcile. Expected={expected}, Actual={s.Attempts}.");

        s.Validate();

        ValidateRoundLimit(s);
    }

    private static void ValidateRoundLimit(BossBattleStats s)
    {
        if (s.Rounds.Count > 0 &&
            (s.Rounds.Minimum < 1M || s.Rounds.Maximum > DiagnosticCombatSimulator.MAXIMUM_ROUNDS))
        {
            throw new InvalidOperationException("Invalid boss battle round measurements.");
        }

        if (s.RoundSamples.Any(rounds => rounds < 1 || rounds > DiagnosticCombatSimulator.MAXIMUM_ROUNDS))
            throw new InvalidOperationException("Invalid boss battle round observations.");

        if (s.Timeouts > s.RoundSamples.Count(rounds => rounds == DiagnosticCombatSimulator.MAXIMUM_ROUNDS))
            throw new InvalidOperationException("Boss battle timeout counts do not reconcile with the round limit.");
    }
}