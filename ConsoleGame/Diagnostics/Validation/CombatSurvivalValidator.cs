using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;

namespace ConsoleGame.Diagnostics.Validation;

public static class CombatSurvivalValidator
{
    public static void ValidateRun(int kills, int attempts, int cap, SurvivalOutcome outcome, CombatEnduranceStats combat,
        long openingHP, long endingHP, long freeHealing, long wear, long freeDurability, long openingDurability, long endingDurability,
        int healthConsumed, int repairConsumed, int resourceConsumed, SurvivalRecoveryPolicy recovery)
    {
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        if (!Enum.IsDefined(recovery))
            throw new ArgumentOutOfRangeException(nameof(recovery));

        combat.ValidateCombatAccounting();
        
        if (kills < 0 || kills > cap || attempts != kills + (outcome == SurvivalOutcome.KillLimit ? 0 : 1) ||
            (kills == cap) != (outcome == SurvivalOutcome.KillLimit))
            throw new InvalidOperationException("Survival attempts and outcomes do not reconcile.");

        if ((endingHP == 0) != (outcome == SurvivalOutcome.Death) || endingHP < 0)
            throw new InvalidOperationException("Invalid final player health.");

        if (openingHP + freeHealing + combat.HealthRestored - combat.HealthLost != endingHP)
            throw new InvalidOperationException("Survival HP conservation failed.");

        if (healthConsumed != combat.HealthUses || repairConsumed != combat.RepairUses || resourceConsumed != combat.ResourceUses)
            throw new InvalidOperationException("Supply charges do not reconcile.");

        if (wear < 0 || openingDurability + freeDurability + combat.DurabilityRestored - wear != endingDurability)
            throw new InvalidOperationException("Durability conservation failed.");

        if (recovery != SurvivalRecoveryPolicy.FullRecovery && freeHealing != 0)
            throw new InvalidOperationException("Unexpected free healing.");

        if (recovery is not (SurvivalRecoveryPolicy.PureCombat or SurvivalRecoveryPolicy.FullRecovery) && freeDurability != 0)
            throw new InvalidOperationException("Unexpected free maintenance.");

        if (recovery is not (SurvivalRecoveryPolicy.LimitedSupplies or SurvivalRecoveryPolicy.StockedSupplies) &&
            healthConsumed + repairConsumed + resourceConsumed != 0)
            throw new InvalidOperationException("Unexpected supplies.");
        
        if (combat.OutgoingDoT.LethalTicks > kills + (outcome == SurvivalOutcome.Death ? 1 : 0))
            throw new InvalidOperationException("DoT kills exceed defeated enemies.");

        // Combat victory counters.
        if (combat.DamageFreeVictories < 0 || combat.DamageFreeVictories > kills)
            throw new InvalidOperationException("Damage-free victories exceed successful survival encounters.");

        if (combat.OneRoundVictories < 0 || combat.OneRoundVictories > kills)
            throw new InvalidOperationException("One-round victories exceed successful survival encounters.");

        if (combat.OneHitKills < 0 || combat.OneHitKills > combat.DiagnosticMonstersKilled)
            throw new InvalidOperationException("One-hit kills exceed defeated monsters.");
        
        var expectedDeaths = outcome == SurvivalOutcome.Death ? 1L : 0L;

        if (combat.AttributedPlayerDeaths + combat.UnattributedPlayerDeaths != expectedDeaths)
            throw new InvalidOperationException("Survival combat death attribution does not reconcile.");

        if (combat.IncomingDoT.LethalTicks > expectedDeaths)
            throw new InvalidOperationException("Lethal incoming DoT ticks exceed survival deaths.");

        var mutualDefeats = combat.DiagnosticMonstersKilled - kills;

        if (mutualDefeats < 0 || mutualDefeats > expectedDeaths ||
            combat.DiagnosticMonstersKilled > attempts)
        {
            throw new InvalidOperationException("Defeated monster counts do not reconcile with survival outcomes.");
        }
        
        // Initiative observations.
        if (combat.PlayerFirstRounds < 0 || combat.PlayerFirstRounds > combat.InitiativeRounds)
            throw new InvalidOperationException("Invalid player-first round observations.");

        if (combat.PlayerFirstEncounters < 0 || combat.PlayerFirstEncounters > combat.ObservedCombatEncounters)
            throw new InvalidOperationException("Invalid player-first encounter observations.");

        // Enemy action observations.
        if (combat.EnemyAttackAttempts != combat.EnemyAttacksLanded + combat.DodgedEnemyAttacks)
            throw new InvalidOperationException("Enemy attack observations do not reconcile.");

        if (combat.EnemyTurnsPreventedByDefeat != combat.ScheduledEnemyTurnsSkipped + combat.EnemyActionsPreventedByDefeat)
            throw new InvalidOperationException("Prevented enemy turn observations do not reconcile.");

        if (combat.MonstersDefeatedBeforeFirstAction < 0 || combat.MonstersDefeatedBeforeFirstAction > combat.DiagnosticMonstersKilled)
            throw new InvalidOperationException("Invalid monsters defeated before first action count.");
    }

    public static void ValidateAggregate(CombatSurvivalStats row, int iterations, int cap)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);
        
        if (row.Count != iterations ||
            row.Outcomes.Values.Sum(count => (long)count) != iterations ||
            row.KillHistogram.Values.Sum(count => (long)count) != iterations ||
            row.KillHistogram.Keys.Any(k => k < 0 || k > cap) ||
            row.KillHistogram.Values.Any(count => count <= 0) ||
            row.Outcomes.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value < 0))
        {
            throw new InvalidOperationException("Missing or invalid survival observations.");
        }

        if (row.OpeningResource.Count != iterations || row.MinimumObservedResource.Count != iterations ||
            row.EndingResource.Count != iterations || row.ZeroResourceStarts.Count != iterations ||
            row.ResourceSpent.Count != iterations || row.NaturalResourceRecovery.Count != iterations ||
            row.ResourceSpent.Minimum < 0 || row.NaturalResourceRecovery.Minimum < 0 ||
            row.MinimumObservedResource.Minimum < 0)
            throw new InvalidOperationException("Missing or invalid survival resource observations.");
        
        if (row.Kills.Minimum < 0M || row.Kills.Maximum > cap ||
            row.Kills.Maximum != decimal.Truncate(row.Kills.Maximum) ||
            row.Kills.Minimum != decimal.Truncate(row.Kills.Minimum) ||
            row.Kills.Sum != decimal.Truncate(row.Kills.Sum))
        {
            throw new InvalidOperationException("Invalid survival kill measurements.");
        }

        foreach (var k in Enumerable.Range(1, (int)row.Kills.Maximum))
        {
            if (!row.HPAfterKill.TryGetValue(k, out var hp) ||
                !row.RoundsAfterKill.TryGetValue(k, out var rounds) ||
                hp.Count != row.ReachedKills(k) || rounds.Count != hp.Count ||
                !row.ResourceAfterKill.TryGetValue(k, out var resource) ||
                resource.Count != hp.Count || resource.Minimum < 0 ||
                hp.Minimum <= 0 || hp.Maximum > 100)
                throw new InvalidOperationException("Victory milestone observations do not reconcile.");
        }

        if (row.DeathSources.Values.Sum() != row.Outcomes.GetValueOrDefault(SurvivalOutcome.Death))
            throw new InvalidOperationException("Death attribution counts do not reconcile.");

        if (row.ReachedKills(cap) != row.Outcomes.GetValueOrDefault(SurvivalOutcome.KillLimit) ||
            row.Kills.Sum != row.KillHistogram.Sum(x => (long)x.Key * x.Value))
            throw new InvalidOperationException("Kill cap or histogram mismatch.");

        // Every sequence either reaches its kill cap or ends with one unsuccessful encounter.
        var unsuccessfulSequences = iterations - row.Outcomes.GetValueOrDefault(SurvivalOutcome.KillLimit);

        if (row.Attempts.Sum != row.Kills.Sum + unsuccessfulSequences)
            throw new InvalidOperationException("Aggregate survival attempts do not reconcile.");

        // Combat counter sample completeness.
        if (row.DamageFreeVictories.Count != iterations ||
            row.OneRoundVictories.Count != iterations ||
            row.OneHitKills.Count != iterations ||
            row.DiagnosticMonstersKilled.Count != iterations)
            throw new InvalidOperationException("Missing survival combat counter observations.");

        // Aggregate combat victory counters.
        if (row.DamageFreeVictories.Minimum < 0 || row.DamageFreeVictories.Sum > row.Kills.Sum)
            throw new InvalidOperationException("Aggregate damage-free victories exceed successful survival encounters.");

        if (row.OneRoundVictories.Minimum < 0 || row.OneRoundVictories.Sum > row.Kills.Sum)
            throw new InvalidOperationException("Aggregate one-round victories exceed successful survival encounters.");

        if (row.OneHitKills.Minimum < 0 || row.OneHitKills.Sum > row.DiagnosticMonstersKilled.Sum)
            throw new InvalidOperationException("Aggregate one-hit kills exceed defeated monsters.");

        if (row.MutualDefeats < 0M || row.MutualDefeats > row.Deaths ||
            row.DiagnosticMonstersKilled.Sum > row.Attempts.Sum)
        {
            throw new InvalidOperationException("Aggregate defeated monster counts do not reconcile.");
        }
        
        // Aggregate initiative observations.
        if (row.PlayerFirstRounds.Minimum < 0 || row.PlayerFirstRounds.Sum > row.InitiativeRounds.Sum)
            throw new InvalidOperationException("Invalid aggregate player-first round observations.");

        if (row.PlayerFirstEncounters.Minimum < 0 ||
            row.PlayerFirstEncounters.Sum > row.ObservedCombatEncounters.Sum)
            throw new InvalidOperationException("Invalid aggregate player-first encounter observations.");

        // Aggregate enemy action observations.
        if (row.EnemyAttackAttempts.Sum != row.EnemyAttacksLanded.Sum + row.DodgedEnemyAttacks.Sum)
            throw new InvalidOperationException("Aggregate enemy attack observations do not reconcile.");

        if (row.EnemyTurnsPreventedByDefeat.Sum !=
            row.ScheduledEnemyTurnsSkipped.Sum + row.EnemyActionsPreventedByDefeat.Sum)
            throw new InvalidOperationException("Aggregate prevented enemy turn observations do not reconcile.");

        if (row.MonstersDefeatedBeforeFirstAction.Minimum < 0 ||
            row.MonstersDefeatedBeforeFirstAction.Sum > row.DiagnosticMonstersKilled.Sum)
            throw new InvalidOperationException("Invalid aggregate monsters defeated before first action count.");

        // Death observations.
        var deaths = row.Outcomes.GetValueOrDefault(SurvivalOutcome.Death);

        if (row.DeathsWithHealing < 0 || row.DeathsWithHealing > deaths)
            throw new InvalidOperationException("Deaths with healing exceed total survival deaths.");

        if (row.EarlyDeaths < 0 || row.EarlyDeaths > deaths)
            throw new InvalidOperationException("Early deaths exceed total survival deaths.");

        DiagnosticMetric[] combatMetrics =
        [
            row.DamageFreeVictories,
            row.OneRoundVictories,
            row.OneHitKills,
            row.DiagnosticMonstersKilled,

            row.InitiativeRounds,
            row.PlayerFirstRounds,
            row.ObservedCombatEncounters,
            row.PlayerFirstEncounters,

            row.EnemyAttackAttempts,
            row.EnemyAttacksLanded,
            row.DodgedEnemyAttacks,

            row.EnemyTurnsPreventedByDefeat,
            row.ScheduledEnemyTurnsSkipped,
            row.EnemyActionsPreventedByDefeat,
            row.MonstersDefeatedBeforeFirstAction
        ];

        if (combatMetrics.Any(metric => metric.Count != iterations || metric.Minimum < 0M))
            throw new InvalidOperationException("Missing or invalid survival combat counter observations.");
        
        if (row.BossDeathPhases.Keys.Any(p => p < 1 || p > MAXIMUM_PHASES) ||
            row.BossDeathPhases.Values.Any(count => count <= 0) ||
            row.BossDeathPhases.Values.Sum(count => (long)count) > deaths)
        {
            throw new InvalidOperationException("Invalid boss death phase observations.");
        }
    }
}