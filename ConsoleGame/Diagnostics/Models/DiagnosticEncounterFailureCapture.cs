using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticThreatAssessmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

// All records below are detached from mutable combat entities. The simulator is the source of
// exact round/action counters; a message flush is not a reliable substitute for an action observation.
public sealed record WeaponlessCombatObservation(
    int GraceRoundLimit, bool EnteredWithoutUsableWeapon, int? FirstWeaponlessRound,
    int GracePeriodsStarted, int CompletedWeaponlessGraceRounds, int ConsecutiveWeaponlessGraceRounds,
    int LongestWeaponlessGracePeriod, int WeaponlessPlayerTurns, int UnarmedDamageSkillActivations,
    int UnarmedSupportActivations, int WeaponRecoveries, bool GracePeriodExhausted);

public sealed record EncounterReadinessObservation(
    EquipmentReadinessSnapshot Equipment, ThreatAssessment? Threat, int HighestActualConsumableHealing,
    int HighestActualReadySkillHealing, decimal? HealthShortfallAfterBestHeal);

public sealed record EncounterFailureDiagnostics(
    EncounterReadinessObservation Entry, EncounterReadinessObservation Exit,
    int? LastThreatRound, ThreatAssessment? LastActionThreat, WeaponlessCombatObservation? Weaponless,
    int? LastPreActionThreatRound, ThreatAssessment? LastPreActionThreat);

internal sealed class DiagnosticEncounterFailureCapture
{
    private readonly Player _player;
    private readonly List<Monster> _monsters;
    private readonly CombatEnduranceStats _stats;
    private readonly CombatSkillHelper _skillHelper;
    private readonly int _iteration;
    private readonly CombatPolicy _policy;
    private readonly CombatDecisionPolicy _decisionPolicy;
    private readonly ThreatLevel _threat;
    private readonly int _initialRounds;
    private readonly int _initialLiving;
    private readonly int _floor;
    private readonly EncounterFailureStateSnapshot _entry;
    private readonly EncounterFailureActivitySnapshot _starting;
    private readonly Queue<EncounterActionSnapshot> _actions = new();

    private readonly IReadOnlyList<EquipmentInvestmentDecisionSnapshot> _investmentHistory;
    private readonly string? _investmentPlanningSource;
    private readonly int _historyLimit;
    private readonly AdaptiveProgressionOptions _readinessOptions;
    private readonly EncounterReadinessObservation _entryReadiness;
    private WeaponlessCombatObservation? _weaponless;
    private ThreatAssessment? _lastActionThreat;
    private int? _lastThreatRound;
    private ThreatAssessment? _lastPreActionThreat;
    private int? _lastPreActionThreatRound;

    // Exclude preparation messages already present when combat begins.
    private readonly HashSet<(object Actor, long Key)> _initialMessages = new();

    public DiagnosticEncounterFailureCapture(Player player, List<Monster> monsters, CombatSkillHelper skillHelper,
        CombatEnduranceStats stats, int iteration, CombatPolicy policy, CombatDecisionPolicy decisionPolicy,
        int historyLimit, AdaptiveProgressionOptions? readinessOptions = null, int? estimatedBasicAttacksRequired = null,
        EquipmentInvestmentContext? investmentContext = null, IReadOnlyList<EquipmentInvestmentDecisionSnapshot>? recentInvestments = null)
    {
        using var profileFailureCaptureConstruction = DiagnosticProfiler.Measure(ProfileArea.FailureCaptureConstruction, allocations: true);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(historyLimit);
        _player = player;
        _monsters = monsters;
        _skillHelper = skillHelper;
        _stats = stats;
        _iteration = iteration;
        _policy = policy;
        _decisionPolicy = decisionPolicy;
        _historyLimit = historyLimit;
        _investmentHistory = Array.AsReadOnly((recentInvestments ?? Array.Empty<EquipmentInvestmentDecisionSnapshot>()).TakeLast(12).ToArray());
        _investmentPlanningSource = investmentContext?.Source;
        _floor = player.Level;
        _initialRounds = stats.Rounds;
        _initialLiving = monsters.Count(m => m.CurrentHealth > 0);
        _threat = monsters.Where(m => m.CurrentHealth > 0).Select(m => m.ThreatLevel).DefaultIfEmpty(ThreatLevel.Low)
            .Max();
        // Until callers pass the real Adaptive options, use the existing per-run repair threshold
        // and default readiness planning settings. A basic-only estimate is not a Skills-policy forecast.
        _readinessOptions = readinessOptions ?? new AdaptiveProgressionOptions(RepairThreshold: stats.RepairThreshold);
        _entry = CaptureState();
        _entryReadiness = CaptureReadiness(estimatedBasicAttacksRequired);
        _starting = CaptureActivity();
        foreach (var key in player.ActionItems.Keys) _initialMessages.Add((player, key));
        foreach (var monster in monsters)
        foreach (var key in monster.ActionItems.Keys)
            _initialMessages.Add((monster, key));
    }

    // Called immediately before the existing display/clear callback. State values are sampled at the flush,
    // not reconstructed as the exact state at the instant each message was emitted.
    public void CaptureActions()
    {
        using var profileFailureActionCapture = DiagnosticProfiler.Measure(ProfileArea.FailureActionCapture, allocations: true);
        var messages = _player.ActionItems
            .Select(a => (Actor: (object)_player, Name: _player.Name, Key: a.Key, Message: a.Value))
            .Concat(_monsters.SelectMany(m =>
                m.ActionItems.Select(a => (Actor: (object)m, Name: m.Name, Key: a.Key, Message: a.Value))))
            .Where(a => !_initialMessages.Contains((a.Actor, a.Key))).OrderBy(a => a.Key);

        foreach (var message in messages)
        {
            if (_actions.Count == _historyLimit) _actions.Dequeue();
            _actions.Enqueue(new EncounterActionSnapshot(_stats.Rounds - _initialRounds, message.Name, message.Message,
                null,
                Math.Max(0, _player.CurrentHealth), _player.Archetype.CurrentResource,
                _player.Equipment.OfType<Weapon>().FirstOrDefault()?.Durability, null));
        }

        _initialMessages.Clear();
    }

    // Called by the simulator/decision helper at the actual player action, after the player's DoT.
    public void RecordActionThreat(int round, ThreatAssessment assessment)
    {
        using var profileFailureThreatCopy = DiagnosticProfiler.Measure(ProfileArea.FailureThreatCopy, allocations: true);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(round);
        if (!assessment.HasInitiativeContext || assessment.BeforeCurrentPlayerAction) throw new ArgumentException("Action threat requires an actionable-turn assessment using the frozen round schedule.", nameof(assessment));
        if (_lastThreatRound.HasValue && round < _lastThreatRound.Value) throw new ArgumentException("Threat observations cannot move backwards in time.", nameof(round));
        _lastThreatRound = round;
        _lastActionThreat = assessment with { IncomingTurns = Array.AsReadOnly(assessment.IncomingTurns.ToArray()) };
    }

    // Called at round start, including rounds in which the player never gets to act.
    public void RecordPreActionThreat(int round, ThreatAssessment assessment)
    {
        using var profileFailureThreatCopy = DiagnosticProfiler.Measure(ProfileArea.FailureThreatCopy, allocations: true);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(round);
        if (!assessment.HasInitiativeContext || !assessment.BeforeCurrentPlayerAction) throw new ArgumentException("Pre-action threat requires a round-start assessment.", nameof(assessment));
        if (_lastPreActionThreatRound.HasValue && round < _lastPreActionThreatRound.Value) throw new ArgumentException("Threat observations cannot move backwards in time.", nameof(round));
        _lastPreActionThreatRound = round;
        _lastPreActionThreat = assessment with { IncomingTurns = Array.AsReadOnly(assessment.IncomingTurns.ToArray()) };
    }

    // Pass cumulative ENCOUNTER-local counters, not campaign-wide statistics. Round zero denotes unarmed entry.
    // Grace periods and recoveries count actual grace-period starts and successful exits from those periods.
    // Completed grace rounds exclude the break round; the entry-unarmed case starts counting with round one.
    public void RecordWeaponlessProgress(WeaponlessCombatObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(observation.GraceRoundLimit);
        if (observation.FirstWeaponlessRound is < 0 || observation.GracePeriodsStarted < 0 ||
            observation.CompletedWeaponlessGraceRounds < 0 || observation.ConsecutiveWeaponlessGraceRounds < 0 ||
            observation.LongestWeaponlessGracePeriod < observation.ConsecutiveWeaponlessGraceRounds ||
            observation.LongestWeaponlessGracePeriod > observation.CompletedWeaponlessGraceRounds ||
            observation.WeaponlessPlayerTurns < 0 || observation.UnarmedDamageSkillActivations < 0 ||
            observation.UnarmedSupportActivations < 0 || observation.WeaponRecoveries < 0 ||
            observation.WeaponRecoveries > observation.GracePeriodsStarted ||
            observation.ConsecutiveWeaponlessGraceRounds > observation.GraceRoundLimit ||
            (observation.GracePeriodExhausted && observation.ConsecutiveWeaponlessGraceRounds != observation.GraceRoundLimit) ||
            observation.EnteredWithoutUsableWeapon == _entryReadiness.Equipment.HasUsableWeapon ||
            (observation.EnteredWithoutUsableWeapon && observation.FirstWeaponlessRound != 0))
            throw new ArgumentException("Inconsistent encounter-local weaponless observations.", nameof(observation));
        _weaponless = observation;
    }

    public EncounterFailureSnapshot Complete(EncounterOutcome outcome, PlayerDeathAttribution? deathAttribution = null, int? estimatedBasicAttacksRequired = null)
    {
        using var profileFailureSnapshot = DiagnosticProfiler.Measure(ProfileArea.FailureSnapshot, allocations: true);
        if (!outcome.IsFailure()) throw new ArgumentException("Failure capture requires a failed encounter outcome.", nameof(outcome));
        if (outcome != EncounterOutcome.Death && deathAttribution != null)
            throw new ArgumentException("Only an actual player death can have death attribution.", nameof(deathAttribution));
        if (outcome == EncounterOutcome.WeaponlessStall && (_player.CurrentHealth <= 0 || GetEquippedWeapon(_player) != null ||
            !_monsters.Any(m => m.CurrentHealth > 0) || _weaponless?.GracePeriodExhausted != true))
            throw new InvalidOperationException("Weaponless stall requires a living weaponless player, living enemies and exhausted grace period.");
        var end = CaptureActivity();
        var activity = new EncounterFailureActivitySnapshot(
            end.DirectDamage - _starting.DirectDamage, end.DamageOverTime - _starting.DamageOverTime,
            end.HealthLost - _starting.HealthLost,
            end.HealthRestoredByConsumables - _starting.HealthRestoredByConsumables,
            end.HealthRestoredBySkills - _starting.HealthRestoredBySkills,
            end.DurabilityRestored - _starting.DurabilityRestored,
            end.HealthChargesUsed - _starting.HealthChargesUsed, end.RepairChargesUsed - _starting.RepairChargesUsed,
            end.ResourceChargesUsed - _starting.ResourceChargesUsed, end.WeaponBreakages - _starting.WeaponBreakages,
            end.ArmorBreakages - _starting.ArmorBreakages, end.WeaponlessActions - _starting.WeaponlessActions,
            _initialLiving - _monsters.Count(m => m.CurrentHealth > 0));
        return new EncounterFailureSnapshot(_iteration, _floor, _policy, _decisionPolicy, _threat, outcome,
            _stats.Rounds - _initialRounds, _entry, CaptureState(), activity, Array.AsReadOnly(_actions.ToArray()))
        {
            DeathAttribution = deathAttribution,
            RecentEquipmentInvestments = _investmentHistory,
            InvestmentPlanningSource = _investmentPlanningSource,
            // Integration contract: add nullable EncounterFailureDiagnostics DiagnosticDetails to EncounterFailureSnapshot.
            DiagnosticDetails = new EncounterFailureDiagnostics(_entryReadiness, CaptureReadiness(estimatedBasicAttacksRequired),
                _lastThreatRound, _lastActionThreat, _weaponless, _lastPreActionThreatRound, _lastPreActionThreat)
        };
    }

    private EncounterFailureActivitySnapshot CaptureActivity() => new(_stats.DamageDealt,
        _stats.OutgoingDoT.FinalDamage,
        _stats.HealthLost, _stats.HealthRestoredByConsumables, _stats.HealthRestoredBySkills, _stats.DurabilityRestored,
        _stats.HealthUses, _stats.RepairUses, _stats.ResourceUses, _stats.WeaponBreaks, _stats.ArmorBreaks,
        _stats.NoWeaponTurns, 0);

    private EncounterReadinessObservation CaptureReadiness(int? estimatedBasicAttacksRequired)
    {
        using var profileFailureReadiness = DiagnosticProfiler.Measure(ProfileArea.FailureReadiness, allocations: true);
        var living = _monsters.Where(m => m.CurrentHealth > 0).ToArray();
        var active = _player.CurrentHealth > 0 && living.Length > 0;
        // Basic/BasicOnly use basic attacks as their offensive action. Skills needs a policy-specific forecast from the caller.
        var budget = estimatedBasicAttacksRequired ?? (active && _policy != CombatPolicy.Skills ? EstimateBasicOnlyAttackBudget(_player, living) : null);
        var equipment = GetEquipmentReadiness(_player, _policy, _readinessOptions, budget);
        ThreatAssessment? threat = active ? Assess(_player, living) : null;
        var potionHealing = 0;
        var skillHealing = 0;
        if (_player.CurrentHealth > 0 && _player.CurrentHealth < _player.MaxHealth && _policy != CombatPolicy.BasicOnly)
        {
            var reduction = _player.ActiveEffectManager.GetHealingReduction();
            potionHealing = GetHealthSupplies(_player).Select(c => HealingCalculator.CalculateHealing(c.Power, reduction,
                _player.CurrentHealth, _player.MaxHealth).Restored).DefaultIfEmpty(0).Max();
            if (_policy == CombatPolicy.Skills)
            {
                skillHealing = _skillHelper.GetAvailableSkills(_player).UsableSkills.OfType<SupportSkill>()
                    .Where(k => k is { StatAffected: StatType.Health, TargetType: TargetType.Self, SupportEffect: SupportEffectType.Boost })
                    .Select(k => HealingCalculator.CalculateHealing(k.CalculateSupportPower(_player, _player), reduction,
                        _player.CurrentHealth, _player.MaxHealth).Restored).DefaultIfEmpty(0).Max();
            }
        }
        decimal? shortfall = threat.HasValue ? Math.Max(0M, threat.Value.RequiredRestoration(_player) - Math.Max(potionHealing, skillHealing)) : null;
        return new EncounterReadinessObservation(equipment, threat, potionHealing, skillHealing, shortfall);
    }

    private EncounterFailureStateSnapshot CaptureState()
    {
        using var profileFailureStateCapture = DiagnosticProfiler.Measure(ProfileArea.FailureStateCapture, allocations: true);
        var backup = _player.Inventory.Items.OfType<Weapon>().Where(w => !w.IsEquipped() && Compatible(_player, w))
            .Select(w => new WeaponPreparationSnapshot(w.Name, w.RequiredLevel, w.AttackPower, w.DamageType,
                w.Durability,
                GetWeaponScore(w), CaptureRune(w.EquippedRune))).ToArray();
        return new EncounterFailureStateSnapshot(CapturePlayer(_player), CaptureWeapon(_player), CaptureArmor(_player),
            Array.AsReadOnly(backup), GetHealthSupplySnapshot(_player),
            DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(_player, _stats.RepairThreshold),
            CaptureSkills(_player, _skillHelper),
            CaptureIndividualSkills(_player.Archetype.Skills, _player.Archetype.CurrentResource),
            CaptureEffects(_player.ActiveEffectManager.ActiveEffects),
            Array.AsReadOnly(_monsters.Select(CaptureMonster).ToArray()));
    }

    private static IReadOnlyList<EncounterSkillSnapshot> CaptureIndividualSkills(IEnumerable<Skill> skills,
        int? resource)
        => Array.AsReadOnly(skills.Select(s => new EncounterSkillSnapshot(s.Name, s.RequiredLevel, s.Cost, s.Cooldown,
            IsCooldownReady(s), !resource.HasValue || s.Cost <= resource.Value)).ToArray());

    private static IReadOnlyList<EncounterEffectSnapshot> CaptureEffects(IEnumerable<ActiveEffect> effects)
        => Array.AsReadOnly(effects
            .Select(e => new EncounterEffectSnapshot($"{e.EffectType} (Power {e.Power})", e.RemainingDuration))
            .ToArray());

    private static EncounterMonsterSnapshot CaptureMonster(Monster monster) => new(monster.Name, monster.Level,
        monster.ThreatLevel,
        Math.Max(0, monster.CurrentHealth), monster.MaxHealth, monster.AttackPower, monster.DefensePower,
        monster.Resistance,
        monster.GetStat(StatType.Speed), monster.DamageType, monster.AttackElement, monster.ElementalPower ?? 0,
        monster.Vulnerability,
        monster.Resilience, CaptureIndividualSkills(monster.Skills, null),
        CaptureEffects(monster.ActiveEffectManager.ActiveEffects))
    {
        BehaviorType = monster.BehaviorType,
        BossPhase = monster is BossMonster boss ? boss.CurrentPhase : null
    };

    private static PlayerPreparationSnapshot CapturePlayer(Player player)
    {
        return new PlayerPreparationSnapshot(
            player.Archetype.Name,
            player.Level,
            Math.Max(0, player.CurrentHealth),
            player.MaxHealth,
            player.Archetype.CurrentResource,
            player.Archetype.MaxResource,
            player.AvailableGold(),
            player.GetStat(StatType.Attack),
            player.GetStat(StatType.Magic),
            player.GetStat(StatType.Defense),
            player.GetStat(StatType.Resistance),
            player.GetStat(StatType.Speed),
            player.GetEffectiveDodgeChance(),
            player.ActiveEffectManager.ActiveEffects.Count);
    }

    private static WeaponPreparationSnapshot? CaptureWeapon(Player player)
    {
        var weapon = player.Equipment.OfType<Weapon>().FirstOrDefault();

        if (weapon == null) return null;

        return new WeaponPreparationSnapshot(
            weapon.Name,
            weapon.RequiredLevel,
            weapon.AttackPower,
            weapon.DamageType,
            weapon.Durability,
            GetWeaponScore(weapon),
            CaptureRune(weapon.EquippedRune));
    }

    private static IReadOnlyList<ArmorPreparationSnapshot> CaptureArmor(Player player)
    {
        var armor = player.Equipment.OfType<Armor>()
            .OrderBy(a => a.ArmorType)
            .Select(a => new ArmorPreparationSnapshot(
                a.Name,
                a.ArmorType,
                a.RequiredLevel,
                a.DefensePower,
                a.Resistance,
                a.Durability,
                GetArmorScore(a),
                CaptureRune(a.EquippedRune)))
            .ToArray();

        return Array.AsReadOnly(armor);
    }

    private static RunePreparationSnapshot? CaptureRune(EquippedRune? equippedRune)
    {
        if (equippedRune == null) return null;

        var rune = equippedRune.InventoryRune.Rune;

        return new RunePreparationSnapshot(
            rune.Name,
            rune.Element,
            equippedRune.Tier,
            equippedRune.GetElementalPower());
    }

    private static SkillReadinessSnapshot CaptureSkills(Player player, CombatSkillHelper skillHelper)
    {
        var eligible = player.Archetype.Skills.Where(s => s.RequiredLevel <= player.Level).ToList();
        var availability = skillHelper.GetAvailableSkills(player);
        var currentResource = player.Archetype.CurrentResource;

        var onCooldown = eligible.Count(s => !IsCooldownReady(s));
        var unaffordable = eligible.Count(s => IsCooldownReady(s) && s.Cost > currentResource);

        return new SkillReadinessSnapshot(
            eligible.Count,
            availability.UsableSkills.Count,
            onCooldown,
            unaffordable,
            eligible.OfType<UltimateSkill>().Count(),
            availability.UsableSkills.OfType<UltimateSkill>().Count());
    }

    private static bool IsCooldownReady(Skill skill)
    {
        return skill is UltimateSkill ultimate ? ultimate.IsReady : !skill.IsOnCooldown;
    }
}