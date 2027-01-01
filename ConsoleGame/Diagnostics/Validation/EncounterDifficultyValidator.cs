using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class EncounterDifficultyValidator
{
    private const decimal ValidationTolerance = 0.000001M;

    public static void ValidateBattle(EncounterOutcome outcome, Player player, List<Monster> monsters,
        CombatEnduranceStats stats,
        DiagnosticEncounterObserver observer, int openingHP, IReadOnlyList<(Item Item, int Durability)> gear,
        IReadOnlyList<(Consumable Item, int Charges, decimal Price)> supplies)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(gear);
        ArgumentNullException.ThrowIfNull(supplies);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(openingHP);

        stats.ValidateCombatAccounting();
        observer.Validate();

        ValidateObserver(stats, observer);
        ValidateOutcome(outcome, player, monsters, stats);
        ValidateHealth(player, stats, openingHP);
        ValidateDamage(outcome, monsters, stats);
        ValidateSupplies(stats, supplies);
        ValidateEquipment(stats, gear);

        if (player.ActiveEffectManager.ActiveEffects.Count != 0 ||
            monsters.Any(m => m.ActiveEffectManager.ActiveEffects.Count != 0))
        {
            throw new InvalidOperationException("Encounter cleanup left active effects.");
        }
    }

    private static void ValidateObserver(CombatEnduranceStats stats, DiagnosticEncounterObserver observer)
    {
        var strategies = stats.StrategyStats.Values;

        if (observer.MonsterActions != stats.EnemyAttackAttempts ||
            observer.DodgedActions != stats.DodgedEnemyAttacks)
        {
            throw new InvalidOperationException("Encounter observer attack counts do not reconcile.");
        }

        if (observer.SupportActions != strategies.Sum(s => s.SupportSkillsUsed) ||
            observer.HealingActions != strategies.Sum(s => s.HealingSkillsUsed) ||
            observer.BuffActions != strategies.Sum(s => s.BuffSkillsUsed) ||
            observer.DebuffActions != strategies.Sum(s => s.DebuffSkillsUsed))
        {
            throw new InvalidOperationException("Encounter observer support counts do not reconcile.");
        }

        if (observer.HealingTargets != strategies.Sum(s => s.HealingTargets) ||
            observer.BuffTargets != strategies.Sum(s => s.BuffTargets) ||
            observer.DebuffTargets != strategies.Sum(s => s.DebuffTargets))
        {
            throw new InvalidOperationException("Encounter observer support targets do not reconcile.");
        }

        if (observer.EnemyHealing != strategies.Sum(s => s.HealingRestored) ||
            observer.EnemySelfHealing != strategies.Sum(s => s.SelfHealingRestored) ||
            observer.EnemyAllyHealing != strategies.Sum(s => s.AllyHealingRestored))
        {
            throw new InvalidOperationException("Encounter observer healing totals do not reconcile.");
        }

        if (observer.EnemyResolvedDamage != strategies.Sum(s => s.StandardDamageDealt + s.ElementalDamageDealt))
            throw new InvalidOperationException("Encounter observer resolved damage does not reconcile.");

        if (observer.EnemyActionHPLoss != strategies.Sum(s => s.ActualPlayerHPDamage - s.ActualDoTHPDamage))
            throw new InvalidOperationException("Encounter observer direct HP damage does not reconcile.");

        if (observer.EnemyActionHPLoss + stats.IncomingDoT.ActualHealthRemoved != stats.ActualPlayerHPDamage)
            throw new InvalidOperationException("Encounter observer total actual HP damage does not reconcile.");

        (decimal Expected, decimal Observed)[] powerObservations =
        [
            (strategies.Sum(s => s.HealingRequested), observer.EnemyHealingRequested),
            (strategies.Sum(s => s.HealingPrevented), observer.EnemyHealingPrevented),
            (strategies.Sum(s => s.HealingOverhealing), observer.EnemyOverhealing),
            (strategies.Sum(s => s.HealingRoundingAdjustment), observer.EnemyHealingRoundingAdjustment),

            (strategies.Sum(s => s.BuffPowerRequested), observer.BuffPowerRequested),
            (strategies.Sum(s => s.BuffPowerApplicable), observer.BuffPowerApplicable),
            (strategies.Sum(s => s.BuffPowerApplied), observer.BuffPowerApplied),

            (strategies.Sum(s => s.DebuffPowerRequested), observer.DebuffPowerRequested),
            (strategies.Sum(s => s.DebuffPowerApplicable), observer.DebuffPowerApplicable),
            (strategies.Sum(s => s.DebuffPowerApplied), observer.DebuffPowerApplied)
        ];

        if (powerObservations.Any(x => Math.Abs(x.Expected - x.Observed) > ValidationTolerance))
            throw new InvalidOperationException("Encounter observer support power observations do not reconcile.");

        if (observer.SupportModifierDurationTotal != strategies.Sum(s => s.SupportModifierDurationTotal))
            throw new InvalidOperationException("Encounter observer modifier durations do not reconcile.");
    }

    private static void ValidateOutcome(EncounterOutcome outcome, Player player, IReadOnlyList<Monster> monsters,
        CombatEnduranceStats stats)
    {
        if ((outcome == EncounterOutcome.Death) != (player.CurrentHealth <= 0) ||
            (outcome == EncounterOutcome.Victory && monsters.Any(m => m.CurrentHealth > 0)) ||
            (outcome is EncounterOutcome.Stall or EncounterOutcome.WeaponlessStall or EncounterOutcome.Timeout && monsters.All(m => m.CurrentHealth <= 0)))
        {
            throw new InvalidOperationException("Encounter outcome disagrees with final combat state.");
        }

        if (stats.Rounds < 1 || stats.Rounds > DiagnosticCombatSimulator.MAXIMUM_ROUNDS ||
            (outcome == EncounterOutcome.Timeout && stats.Rounds != DiagnosticCombatSimulator.MAXIMUM_ROUNDS))
        {
            throw new InvalidOperationException("Invalid encounter round count.");
        }

        var expectedDeaths = outcome == EncounterOutcome.Death ? 1L : 0L;

        if (stats.AttributedPlayerDeaths + stats.UnattributedPlayerDeaths != expectedDeaths)
            throw new InvalidOperationException("Encounter combat death attribution does not reconcile.");
    }

    private static void ValidateHealth(Player player, CombatEnduranceStats stats, int openingHP)
    {
        var endingHP = Math.Max(0, player.CurrentHealth);

        var expectedHealthLost = (long)openingHP + stats.HealthRestored - endingHP;

        if (stats.HealthLost != expectedHealthLost)
        {
            throw new InvalidOperationException(
                $"Encounter health loss accounting failed. OpeningHP={openingHP}, RawEndingHP={player.CurrentHealth}, " +
                $"EffectiveEndingHP={endingHP}, Restored={stats.HealthRestored}, RecordedLoss={stats.HealthLost}, ExpectedLoss={expectedHealthLost}.");
        }
    }


    private static void ValidateDamage(EncounterOutcome outcome, IReadOnlyList<Monster> monsters,
        CombatEnduranceStats stats)
    {
        var defeatedMonsters = monsters.Count(m => m.CurrentHealth <= 0);

        if (stats.DamageDealt < stats.ElementalDamageDealt ||
            stats.ElementalDamageDealt < 0 ||
            stats.OutgoingDoT.LethalTicks > defeatedMonsters ||
            stats.IncomingDoT.LethalTicks > (outcome == EncounterOutcome.Death ? 1 : 0))
        {
            throw new InvalidOperationException("Encounter damage accounting failed.");
        }

        if (stats.DiagnosticMonstersKilled != defeatedMonsters)
            throw new InvalidOperationException("Encounter defeated monster observations do not reconcile.");

        if (stats.OneHitKills < 0 || stats.OneHitKills > stats.DirectHitKills ||
            stats.DirectHitKills < 0 || stats.DotKills < 0 ||
            (long)stats.DirectHitKills + stats.DotKills > defeatedMonsters)
        {
            throw new InvalidOperationException("Encounter kill observations do not reconcile.");
        }
    }


    private static void ValidateSupplies(CombatEnduranceStats stats,
        IReadOnlyList<(Consumable Item, int Charges, decimal Price)> supplies)
    {
        if (supplies.Any(x => x.Charges <= 0 ||
                              x.Item.Durability < 0 ||
                              x.Item.Durability > x.Charges ||
                              x.Item.Power < 0 ||
                              x.Price < 0M))
        {
            throw new InvalidOperationException("Invalid encounter supply state.");
        }

        long Used(ConsumableType type) => supplies
            .Where(x => x.Item.ConsumableType == type)
            .Sum(x => (long)x.Charges - x.Item.Durability);

        long PowerUsed(ConsumableType type) => supplies
            .Where(x => x.Item.ConsumableType == type)
            .Sum(x => ((long)x.Charges - x.Item.Durability) * x.Item.Power);

        if (Used(ConsumableType.Health) != stats.HealthUses ||
            Used(ConsumableType.Durability) != stats.RepairUses ||
            Used(ConsumableType.Resource) != stats.ResourceUses)
        {
            throw new InvalidOperationException("Consumed supply charges do not reconcile.");
        }

        if (PowerUsed(ConsumableType.Health) != stats.HealthPowerRequested)
            throw new InvalidOperationException("Consumed health supply power does not reconcile.");

        if (PowerUsed(ConsumableType.Durability) != stats.DurabilityRestored + stats.RepairPowerWasted)
            throw new InvalidOperationException("Consumed repair supply power does not reconcile.");

        if (PowerUsed(ConsumableType.Resource) != stats.ResourceRestored + stats.ResourcePowerWasted)
            throw new InvalidOperationException("Consumed resource supply power does not reconcile.");
    }


    private static void ValidateEquipment(CombatEnduranceStats stats, IReadOnlyList<(Item Item, int Durability)> gear)
    {
        if (gear.Any(x => x.Durability < 0 ||
                          x.Durability > Item.MAX_DURABILITY ||
                          x.Item.Durability < 0 ||
                          x.Item.Durability > Item.MAX_DURABILITY))
        {
            throw new InvalidOperationException("Invalid equipment durability state.");
        }

        if (gear.Count(x => x.Item is Weapon && x.Durability > 0 && x.Item.Durability == 0) != stats.WeaponBreaks ||
            gear.Count(x => x.Item is Armor && x.Durability > 0 && x.Item.Durability == 0) != stats.ArmorBreaks ||
            gear.Sum(x => (long)x.Durability - x.Item.Durability) + stats.DurabilityRestored < 0)
        {
            throw new InvalidOperationException("Equipment wear accounting failed.");
        }
    }


    public static void ValidateRows(Dictionary<EncounterGroup, EncounterDifficultyStats> rows,
        Dictionary<EncounterGroup, int> available,
        Dictionary<EncounterGroup, int> selected, int battleCount)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentOutOfRangeException.ThrowIfNegative(battleCount);

        if (available.Values.Any(count => count < 0) ||
            selected.Values.Any(count => count < 0))
        {
            throw new InvalidOperationException("Negative encounter population counts.");
        }

        if (!rows.Keys.ToHashSet().SetEquals(selected.Keys) ||
            selected.Values.Sum(count => (long)count) != battleCount ||
            rows.Values.Sum(s => (long)s.Samples) != battleCount)
        {
            throw new InvalidOperationException("Encounter sample population does not reconcile.");
        }

        foreach (var (key, s) in rows)
        {
            if (!available.TryGetValue(key, out var availableCount) ||
                s.Samples != selected[key] ||
                s.Samples > availableCount)
            {
                throw new InvalidOperationException($"Encounter sample coverage does not reconcile: {key}.");
            }

            try
            {
                s.Validate();
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Encounter row does not reconcile: {key}.", ex);
            }
        }
    }
}