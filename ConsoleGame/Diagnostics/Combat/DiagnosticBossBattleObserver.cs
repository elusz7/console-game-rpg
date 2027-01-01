using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRecoveryHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Combat;

// State at the actual phase-transition boundary or before encounter cleanup.
public readonly record struct BossBattleSnapshot(
    int PlayerHP, int PlayerMaxHP, int Resource, int MaxResource,
    int WeaponDurability, int ArmorDurability, int HealthCharges, int RepairCharges, int ResourceCharges,
    int PlayerEffects, int BossEffects, int BossHP, int BossMaxHP, decimal BossAttack, int BossElementalPower,
    decimal BossDefense, decimal BossResistance)
{
    public decimal PlayerSpeed { get; init; }
    public decimal BossSpeed { get; init; }

    public decimal PlayerDodgeChance { get; init; }
    public decimal BossDodgeChance { get; init; }

    public MonsterBehaviorType BossBehavior { get; init; }
}

public sealed class BossPhaseObservation
{
    private const decimal ValidationTolerance = 0.000001M;

    public BossBattleSnapshot Entry { get; }
    public BossBattleSnapshot? Exit { get; set; }

    public bool Completed { get; set; }
    public EncounterOutcome? TerminalOutcome { get; set; }

    // Round and initiative observations
    public int RoundsStarted, PhaseCrossingRounds;
    public int InitiativeRounds, PlayerFirstRounds, InitiativeTies;
    public int PlayerSpeedSamples, BossSpeedSamples;
    public decimal PlayerSpeedTotal, BossSpeedTotal;

    // Resolved attack observations
    public int BossActions, Basic, Regular, Ultimate, Signature, Support, Other, Dodged;

    // Independently resolved support activations
    public int SupportActivations, HealingActions, BuffActions, DebuffActions;
    public int HealingTargets, BuffTargets, DebuffTargets;

    // Incoming direct damage
    public decimal IncomingRaw;
    public long IncomingResolved, IncomingHPRemoved, IncomingOverkill, MaxIncomingAction;

    // Boss healing
    public long BossHealing;
    public decimal BossHealingRequested, BossHealingPrevented, BossOverhealing, BossHealingRoundingAdjustment;

    // Support modifier power
    public decimal BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied;
    public decimal DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied;
    public long SupportModifierDurationTotal;

    // Round-based combat totals
    public long RoundHPRemoved, MaxRoundHPRemoved, DirectDamage, DirectElemental;
    public long OutgoingDoT, IncomingDoT;
    public long HealthUses, RepairUses, ResourceUses, CombatHealing, PlayerAttacks, PlayerSkills, PlayerUltimates;

    // Actual DoT tick attribution
    public readonly DoTCombatStats ActualOutgoingDoT = new();
    public readonly DoTCombatStats ActualIncomingDoT = new();

    // Skill and modifier distributions
    public readonly Dictionary<string, int> Skills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> SupportSkills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> SupportTypes = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> BuffTargetsByStat = new();
    public readonly Dictionary<string, int> DebuffTargetsByStat = new();

    // Calculated statistics
    public int SupportTargets => HealingTargets + BuffTargets + DebuffTargets;
    public int ModifierTargets => BuffTargets + DebuffTargets;

    public decimal MeanPlayerSpeed => PlayerSpeedSamples == 0 ? 0M : PlayerSpeedTotal / PlayerSpeedSamples;
    public decimal MeanBossSpeed => BossSpeedSamples == 0 ? 0M : BossSpeedTotal / BossSpeedSamples;

    public decimal PlayerFirstProbability => InitiativeRounds == 0 ? 0M : (decimal)PlayerFirstRounds / InitiativeRounds;

    public decimal HealingEfficiency => BossHealingRequested == 0M ? 0M : BossHealing / BossHealingRequested;

    public decimal BuffApplicationRatio => BuffPowerRequested == 0M ? 0M : BuffPowerApplied / BuffPowerRequested;
    public decimal DebuffApplicationRatio => DebuffPowerRequested == 0M ? 0M : DebuffPowerApplied / DebuffPowerRequested;

    public decimal AverageModifierDuration => ModifierTargets == 0 ? 0M : (decimal)SupportModifierDurationTotal / ModifierTargets;

    public BossPhaseObservation(BossBattleSnapshot entry) => Entry = entry;

    public void Validate()
    {
        ValidateOutcome();
        ValidateInitiative();
        ValidateAttacks();
        ValidateSupport();
        ValidateHealing();
        ValidateModifiers();
        ValidateRoundActivity();

        ActualOutgoingDoT.Validate();
        ActualIncomingDoT.Validate();
    }

    private void ValidateOutcome()
    {
        if (!Exit.HasValue)
            throw new InvalidOperationException("Missing boss phase exit.");

        if (Completed && Exit.Value.BossHP != 0)
            throw new InvalidOperationException("Completed boss phase has remaining health.");

        if (TerminalOutcome == EncounterOutcome.Victory && !Completed)
            throw new InvalidOperationException("Victory recorded without completing the boss phase.");

        if ((TerminalOutcome is EncounterOutcome.Death or EncounterOutcome.Stall or EncounterOutcome.WeaponlessStall or EncounterOutcome.Timeout) && Completed)
            throw new InvalidOperationException("Failed terminal phase marked completed.");
    }

    private void ValidateInitiative()
    {
        if (RoundsStarted < 0 || PhaseCrossingRounds < 0 || PhaseCrossingRounds > RoundsStarted)
            throw new InvalidOperationException("Invalid boss phase round observations.");

        if (InitiativeRounds < 0 || PlayerFirstRounds < 0 || InitiativeTies < 0 ||
            PlayerFirstRounds > InitiativeRounds || InitiativeTies > InitiativeRounds ||
            InitiativeRounds > RoundsStarted)
        {
            throw new InvalidOperationException("Invalid boss phase initiative observations.");
        }

        if (PlayerSpeedSamples != InitiativeRounds || BossSpeedSamples != InitiativeRounds ||
            PlayerSpeedTotal < 0M || BossSpeedTotal < 0M)
        {
            throw new InvalidOperationException("Boss phase speed samples do not reconcile.");
        }
    }

    private void ValidateAttacks()
    {
        if (BossActions < 0 || Basic < 0 || Regular < 0 || Ultimate < 0 ||
            Signature < 0 || Support < 0 || Other < 0 || Dodged < 0)
        {
            throw new InvalidOperationException("Negative boss attack counters.");
        }

        if (BossActions != (long)Basic + Regular + Ultimate + Signature + Support + Other ||
            Dodged > BossActions)
        {
            throw new InvalidOperationException("Boss attack categories do not reconcile.");
        }

        if (Skills.Values.Sum(count => (long)count) != BossActions - Basic)
            throw new InvalidOperationException("Boss attack skill observations do not reconcile.");

        if (IncomingRaw < 0M || IncomingResolved < 0 || IncomingHPRemoved < 0 ||
            IncomingOverkill < 0 || MaxIncomingAction < 0)
        {
            throw new InvalidOperationException("Negative boss attack measurements.");
        }

        if (IncomingResolved != IncomingHPRemoved + IncomingOverkill)
            throw new InvalidOperationException("Boss direct damage conservation failed.");

        if (MaxIncomingAction > IncomingHPRemoved)
            throw new InvalidOperationException("Maximum incoming action loss exceeds total HP removed.");
    }

    private void ValidateSupport()
    {
        if (SupportActivations < 0 || HealingActions < 0 || BuffActions < 0 ||
            DebuffActions < 0 || HealingTargets < 0 || BuffTargets < 0 || DebuffTargets < 0)
        {
            throw new InvalidOperationException("Negative boss support observations.");
        }

        if (SupportActivations != (long)HealingActions + BuffActions + DebuffActions)
            throw new InvalidOperationException("Boss support activation categories do not reconcile.");

        if (SupportSkills.Values.Sum(count => (long)count) != SupportActivations ||
            SupportTypes.Values.Sum(count => (long)count) != SupportActivations)
        {
            throw new InvalidOperationException("Boss support activation distributions do not reconcile.");
        }

        if (HealingTargets < HealingActions || BuffTargets < BuffActions || DebuffTargets < DebuffActions)
            throw new InvalidOperationException("Boss support target observations do not reconcile.");
    }

    private void ValidateHealing()
    {
        if (BossHealing < 0 || BossHealingRequested < 0M ||
            BossHealingPrevented < 0M || BossOverhealing < 0M)
        {
            throw new InvalidOperationException("Negative boss healing observations.");
        }

        var expected = BossHealingRequested + BossHealingRoundingAdjustment -
                       BossHealingPrevented - BossOverhealing;

        if (Math.Abs(expected - BossHealing) > ValidationTolerance)
            throw new InvalidOperationException("Boss healing conservation failed.");
    }

    private void ValidateModifiers()
    {
        ValidateModifierPower(BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied);
        ValidateModifierPower(DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied);

        if (BuffTargetsByStat.Values.Sum(count => (long)count) != BuffTargets ||
            DebuffTargetsByStat.Values.Sum(count => (long)count) != DebuffTargets)
        {
            throw new InvalidOperationException("Boss modifier target distributions do not reconcile.");
        }

        if (SupportModifierDurationTotal < ModifierTargets ||
            (ModifierTargets == 0 && SupportModifierDurationTotal != 0))
        {
            throw new InvalidOperationException("Invalid boss support modifier durations.");
        }
    }

    private static void ValidateModifierPower(decimal requested, decimal applicable, decimal applied)
    {
        if (requested < 0M || applicable < 0M || applied < 0M ||
            applicable > requested + ValidationTolerance ||
            applied > applicable + ValidationTolerance)
        {
            throw new InvalidOperationException("Boss support modifier conservation failed.");
        }
    }

    private void ValidateRoundActivity()
    {
        if (RoundHPRemoved < 0 || MaxRoundHPRemoved < 0 || DirectDamage < 0 ||
            DirectElemental < 0 || OutgoingDoT < 0 || IncomingDoT < 0 ||
            HealthUses < 0 || RepairUses < 0 || ResourceUses < 0 ||
            CombatHealing < 0 || PlayerAttacks < 0 || PlayerSkills < 0 || PlayerUltimates < 0)
        {
            throw new InvalidOperationException("Negative boss phase combat totals.");
        }

        if (MaxRoundHPRemoved > RoundHPRemoved ||
            DirectElemental > DirectDamage ||
            PlayerUltimates > PlayerSkills)
        {
            throw new InvalidOperationException("Invalid boss phase combat totals.");
        }
    }
}

public sealed class DiagnosticBossBattleObserver
{
    private readonly Player _player;
    private readonly BossMonster _boss;
    private readonly Weapon _weapon;
    private readonly Armor[] _armor;
    private readonly CombatEnduranceStats _stats;

    private readonly BossPhaseObservation?[] _phases = new BossPhaseObservation?[MAXIMUM_PHASES];

    private int _roundPhase;
    private RoundTotals _beforeRound;
    private BossBattleSnapshot? _final;

    private bool _roundOpen;
    private bool _completed;

    private readonly record struct RoundTotals(
        long HP, long Damage, long Elemental, long OutDoT, long InDoT,
        long Health, long Repair, long Resource, long Healing, long Attacks, long Skills, long Ultimates);

    public IReadOnlyList<BossPhaseObservation?> Phases => _phases;

    public string? LethalBossAction { get; private set; }
    public PlayerDeathAttribution? DeathAttribution { get; private set; }

    public MonsterBehaviorType BossBehavior { get; }

    public BossBattleSnapshot Final => _final ?? throw new InvalidOperationException("Missing pre-cleanup battle snapshot.");

    public DiagnosticBossBattleObserver(Player player, BossMonster boss, IEnumerable<Item> gear, CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(gear);
        ArgumentNullException.ThrowIfNull(stats);

        _player = player;
        _boss = boss;
        _stats = stats;

        var items = gear.ToList();

        _weapon = items.OfType<Weapon>().Single();
        _armor = items.OfType<Armor>().ToArray();

        if (boss.CurrentPhase != 1 || boss.CurrentHealth <= 0 || player.CurrentHealth <= 0)
            throw new InvalidOperationException("Expected a fresh boss and a living player.");

        BossBehavior = boss.BehaviorType;

        _phases[0] = new BossPhaseObservation(Capture());
    }

    // -------------------------------------------------------
    // State snapshots
    // -------------------------------------------------------

    private BossBattleSnapshot Capture()
    {
        return new BossBattleSnapshot(
            Math.Max(0, _player.CurrentHealth), _player.MaxHealth,
            _player.Archetype.CurrentResource, _player.Archetype.MaxResource,
            _weapon.Durability, _armor.Sum(a => a.Durability),
            Charges(_player, ConsumableType.Health),
            Charges(_player, ConsumableType.Durability),
            Charges(_player, ConsumableType.Resource),
            _player.ActiveEffectManager.ActiveEffects.Count,
            _boss.ActiveEffectManager.ActiveEffects.Count,
            Math.Max(0, _boss.CurrentHealth), _boss.MaxHealth,
            _boss.AttackPower, _boss.ElementalPower ?? 0,
            _boss.DefensePower, _boss.Resistance)
        {
            PlayerSpeed = _player.GetStat(StatType.Speed),
            BossSpeed = _boss.GetStat(StatType.Speed),
            PlayerDodgeChance = _player.GetEffectiveDodgeChance(),
            BossDodgeChance = DiagnosticDamagePreviewHelper.MonsterDodge(_boss),
            BossBehavior = _boss.BehaviorType
        };
    }

    private BossPhaseObservation Phase(int phase)
    {
        if (phase is < 1 or > MAXIMUM_PHASES)
            throw new ArgumentOutOfRangeException(nameof(phase));

        return _phases[phase - 1] ?? throw new InvalidOperationException($"Missing phase {phase} entry.");
    }

    private void ValidateBoss(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (!ReferenceEquals(monster, _boss))
            throw new InvalidOperationException("Unexpected monster in isolated boss battle.");
    }

    private void ValidateRewards()
    {
        if (_boss.GoldLooted || _boss.IngredientsLooted || _boss.TreasureLooted)
            throw new InvalidOperationException("Boss reward flags changed during the combat-only experiment.");
    }

    // -------------------------------------------------------
    // Boss phase transitions
    // -------------------------------------------------------

    public void OnPhaseChanged(BossMonster boss)
    {
        ValidateBoss(boss);

        var phase = boss.CurrentPhase;

        if (phase is < 2 or > MAXIMUM_PHASES || _phases[phase - 1] != null ||
            boss.CurrentHealth <= 0 || boss.CurrentHealth != boss.MaxHealth)
        {
            throw new InvalidOperationException("Invalid boss phase transition.");
        }

        ValidateRewards();

        var previous = Phase(phase - 1);

        if (previous.Exit.HasValue)
            throw new InvalidOperationException("Repeated boss phase transition.");

        var snapshot = Capture();

        // Production has already initialized the next phase.
        // Preserve the previous phase's opening base-stat identity.
        previous.Exit = snapshot with
        {
            BossHP = 0,
            BossMaxHP = previous.Entry.BossMaxHP,
            BossAttack = previous.Entry.BossAttack,
            BossElementalPower = previous.Entry.BossElementalPower,
            BossDefense = previous.Entry.BossDefense,
            BossResistance = previous.Entry.BossResistance,
            BossSpeed = previous.Entry.BossSpeed,
            BossDodgeChance = previous.Entry.BossDodgeChance,
            BossBehavior = previous.Entry.BossBehavior
        };

        previous.Completed = true;

        _phases[phase - 1] = new BossPhaseObservation(snapshot);
    }

    // -------------------------------------------------------
    // Initiative observations
    // -------------------------------------------------------

    public void OnRoundScheduled(IReadOnlyList<CombatTurn> turns)
    {
        ArgumentNullException.ThrowIfNull(turns);

        if (!_roundOpen)
            throw new InvalidOperationException("Initiative observed outside an open boss round.");

        var playerTurn = turns.SingleOrDefault(turn => turn.Type == CombatantType.Player);
        var bossTurn = turns.SingleOrDefault(turn => turn.Type == CombatantType.Monster && ReferenceEquals(turn.Monster, _boss));

        if (playerTurn == null || bossTurn == null || turns.Count != 2)
            throw new InvalidOperationException("Invalid isolated boss initiative schedule.");

        var phase = Phase(_roundPhase);

        phase.InitiativeRounds++;

        phase.PlayerSpeedTotal += playerTurn.EffectiveSpeed;
        phase.PlayerSpeedSamples++;

        phase.BossSpeedTotal += bossTurn.EffectiveSpeed;
        phase.BossSpeedSamples++;

        if (playerTurn.EffectiveSpeed == bossTurn.EffectiveSpeed)
            phase.InitiativeTies++;

        if (turns[0].Type == CombatantType.Player)
            phase.PlayerFirstRounds++;
    }

    // -------------------------------------------------------
    // Boss attack observations
    // -------------------------------------------------------

    public void OnMonsterAttack(Monster monster, AttackResolutionResult result, int monsterHealthBefore, int playerHealthBefore)
    {
        ValidateBoss(monster);
        ArgumentNullException.ThrowIfNull(result);

        var phase = Phase(_boss.CurrentPhase);

        phase.BossActions++;

        var skill = result.SkillResult?.Skill;

        switch (skill)
        {
            case BossSkill:
                phase.Signature++;
                break;

            case UltimateSkill:
                phase.Ultimate++;
                break;

            case DamageSkill:
                phase.Regular++;
                break;

            case SupportSkill:
                // Only the follow-up attack is classified here.
                // Support activation accounting is handled separately.
                phase.Support++;
                break;

            case null:
                phase.Basic++;
                break;

            default:
                phase.Other++;
                break;
        }

        if (skill != null)
            Increment(phase.Skills, skill.Name);

        if (result.IsDodged)
            phase.Dodged++;

        var raw = result.IncomingStandardDamage + result.IncomingElementalDamage;
        var resolved = (long)result.FinalStandardDamage + result.FinalElementalDamage;

        var removed = Math.Max(0L, (long)Math.Max(0, playerHealthBefore) - Math.Max(0, _player.CurrentHealth));

        phase.IncomingRaw += raw;
        phase.IncomingResolved += resolved;
        phase.IncomingHPRemoved += removed;
        phase.IncomingOverkill += Math.Max(0L, resolved - removed);

        phase.MaxIncomingAction = Math.Max(phase.MaxIncomingAction, removed);

        if (playerHealthBefore > 0 && _player.CurrentHealth <= 0)
            RecordLethalAttack(result);
    }

    private void RecordLethalAttack(AttackResolutionResult result)
    {
        if (LethalBossAction != null)
            return;

        LethalBossAction = result.SkillResult?.Skill switch
        {
            BossSkill signature => $"Signature: {signature.Name}",
            UltimateSkill ultimate => $"Ultimate: {ultimate.Name}",
            DamageSkill damage => $"Damage skill: {damage.Name}",
            SupportSkill support => $"Basic after support: {support.Name}",
            null => "Basic attack",
            var skill => $"Other skill: {skill.Name}"
        };
    }

    // -------------------------------------------------------
    // Independent support observations
    // -------------------------------------------------------

    public void OnMonsterSupport(Monster monster, SkillResolutionResult result)
    {
        ValidateBoss(monster);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Skill is not SupportSkill skill || !result.HasSupportResults)
            throw new ArgumentException("Expected a successful boss support activation.", nameof(result));

        var phase = Phase(_boss.CurrentPhase);

        phase.SupportActivations++;

        Increment(phase.SupportSkills, skill.Name);
        Increment(phase.SupportTypes, $"{skill.StatAffected}/{skill.SupportEffect}/{skill.TargetType}");

        if (skill.StatAffected == StatType.Health)
            phase.HealingActions++;
        else if (skill.SupportEffect == SupportEffectType.Boost)
            phase.BuffActions++;
        else
            phase.DebuffActions++;

        foreach (var support in result.SupportResults)
        {
            if (support.IsHealing)
                RecordHealing(phase, support);
            else
                RecordModifier(phase, support);
        }
    }

    private void RecordHealing(BossPhaseObservation phase, SupportEffectResolutionResult support)
    {
        if (!ReferenceEquals(support.Target, _boss))
            throw new InvalidOperationException("Unexpected healing target in isolated boss battle.");

        var healing = support.Healing ?? throw new InvalidOperationException("Missing boss healing result.");

        var restored = checked((long)support.AppliedPower);

        phase.HealingTargets++;

        phase.BossHealingRequested += healing.Requested;
        phase.BossHealingPrevented += healing.PreventedByEffects;
        phase.BossOverhealing += healing.Overhealing;
        phase.BossHealingRoundingAdjustment += healing.RoundingAdjustment;

        phase.BossHealing += restored;
    }

    private static void RecordModifier(BossPhaseObservation phase, SupportEffectResolutionResult support)
    {
        phase.SupportModifierDurationTotal += support.Duration;

        switch (support.SupportEffect)
        {
            case SupportEffectType.Boost:
                phase.BuffTargets++;

                phase.BuffPowerRequested += support.RequestedPower;
                phase.BuffPowerApplicable += support.ApplicablePower;
                phase.BuffPowerApplied += support.AppliedPower;

                Increment(phase.BuffTargetsByStat, support.StatAffected.ToString());
                break;

            case SupportEffectType.Reduce:
                phase.DebuffTargets++;

                phase.DebuffPowerRequested += support.RequestedPower;
                phase.DebuffPowerApplicable += support.ApplicablePower;
                phase.DebuffPowerApplied += support.AppliedPower;

                Increment(phase.DebuffTargetsByStat, support.StatAffected.ToString());
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(support.SupportEffect));
        }
    }

    // -------------------------------------------------------
    // Actual phase-specific DoT observations
    // -------------------------------------------------------

    public void OnBossDoT(Monster monster, DoTEffectResult result)
    {
        ValidateBoss(monster);
        ArgumentNullException.ThrowIfNull(result);

        // A tick can finish one phase and initialize the next.
        // Attribute its damage to the phase that actually received it.
        var phase = Phase(result.BossPhaseBefore ?? _boss.CurrentPhase);

        phase.ActualOutgoingDoT.Add(result);
    }

    public void OnPlayerDoT(DoTEffectResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var phase = Phase(_boss.CurrentPhase);

        phase.ActualIncomingDoT.Add(result);

        if (result.TargetDied && LethalBossAction == null)
            LethalBossAction = $"DoT: {result.Element}";
    }

    public void OnPlayerDeathAttribution(PlayerDeathAttribution? attribution)
    {
        DeathAttribution = attribution;
    }

    // -------------------------------------------------------
    // Round-based combat observations
    // -------------------------------------------------------

    private RoundTotals CaptureTotals()
    {
        return new RoundTotals(
            _stats.HealthLost,
            _stats.DamageDealt,
            _stats.ElementalDamageDealt,
            _stats.OutgoingDoT.FinalDamage,
            _stats.IncomingDoT.FinalDamage,
            _stats.HealthUses,
            _stats.RepairUses,
            _stats.ResourceUses,
            _stats.HealthRestored,
            _stats.Attacks,
            _stats.Skills,
            _stats.Ultimates);
    }

    public void OnRoundStarted()
    {
        if (_roundOpen)
            throw new InvalidOperationException("Previous round was not observed.");

        _roundPhase = _boss.CurrentPhase;

        Phase(_roundPhase).RoundsStarted++;

        _beforeRound = CaptureTotals();

        _roundOpen = true;
    }

    public void OnRoundCompleted()
    {
        if (!_roundOpen)
            throw new InvalidOperationException("Round ended without an opening observation.");

        RecordRoundTotals();
    }

    private void RecordRoundTotals()
    {
        var phase = Phase(_roundPhase);
        var after = CaptureTotals();

        var hp = after.HP - _beforeRound.HP;

        phase.RoundHPRemoved += hp;
        phase.MaxRoundHPRemoved = Math.Max(phase.MaxRoundHPRemoved, hp);

        phase.DirectDamage += after.Damage - _beforeRound.Damage;
        phase.DirectElemental += after.Elemental - _beforeRound.Elemental;

        phase.OutgoingDoT += after.OutDoT - _beforeRound.OutDoT;
        phase.IncomingDoT += after.InDoT - _beforeRound.InDoT;

        phase.HealthUses += after.Health - _beforeRound.Health;
        phase.RepairUses += after.Repair - _beforeRound.Repair;
        phase.ResourceUses += after.Resource - _beforeRound.Resource;

        phase.CombatHealing += after.Healing - _beforeRound.Healing;

        phase.PlayerAttacks += after.Attacks - _beforeRound.Attacks;
        phase.PlayerSkills += after.Skills - _beforeRound.Skills;
        phase.PlayerUltimates += after.Ultimates - _beforeRound.Ultimates;

        if (_boss.CurrentPhase != _roundPhase)
            phase.PhaseCrossingRounds++;

        _roundOpen = false;
    }

    // -------------------------------------------------------
    // Battle completion
    // -------------------------------------------------------

    public void BeforeCleanup()
    {
        if (_final.HasValue)
            throw new InvalidOperationException("Repeated boss battle cleanup observation.");

        // An exception may interrupt the round before its normal
        // completion callback, after combat totals were recorded.
        if (_roundOpen)
            RecordRoundTotals();

        _final = Capture();
    }

    public void Complete(EncounterOutcome outcome)
    {
        if (_completed)
            throw new InvalidOperationException("Boss battle already completed.");

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        if (_roundOpen)
            throw new InvalidOperationException("Battle ended with an unrecorded round.");

        var final = Final;
        var phase = Phase(_boss.CurrentPhase);

        if (phase.Exit.HasValue)
            throw new InvalidOperationException("Final phase already closed.");

        phase.Exit = final;
        phase.TerminalOutcome = outcome;
        phase.Completed = outcome == EncounterOutcome.Victory;

        if (phase.Completed && (_boss.CurrentPhase != MAXIMUM_PHASES || final.BossHP != 0 || final.PlayerHP <= 0))
            throw new InvalidOperationException("Victory without defeating the final boss phase.");

        if (outcome == EncounterOutcome.Death && final.PlayerHP != 0)
            throw new InvalidOperationException("Death outcome with living player.");

        if (outcome != EncounterOutcome.Victory && final.BossHP <= 0)
            throw new InvalidOperationException("Non-victory outcome with defeated boss; simultaneous death needs explicit handling.");

        ValidateRewards();

        ValidateObservations();

        _completed = true;
    }

    private void ValidateObservations()
    {
        var entered = _phases.OfType<BossPhaseObservation>().ToArray();

        foreach (var phase in entered)
            phase.Validate();

        if (entered.Length != _boss.CurrentPhase)
            throw new InvalidOperationException("Boss phase coverage does not reconcile.");

        if (entered.Sum(p => (long)p.RoundsStarted) != _stats.Rounds ||
            entered.Sum(p => p.RoundHPRemoved) != _stats.HealthLost ||
            entered.Sum(p => p.DirectDamage) != _stats.DamageDealt ||
            entered.Sum(p => p.DirectElemental) != _stats.ElementalDamageDealt)
        {
            throw new InvalidOperationException("Boss phase round damage totals do not reconcile.");
        }

        if (entered.Sum(p => (long)p.InitiativeRounds) != _stats.InitiativeRounds ||
            entered.Sum(p => (long)p.PlayerFirstRounds) != _stats.PlayerFirstRounds ||
            entered.Sum(p => (long)p.InitiativeTies) != _stats.InitiativeTies)
        {
            throw new InvalidOperationException("Boss phase initiative observations do not reconcile.");
        }

        if (entered.Sum(p => p.PlayerSpeedTotal) != _stats.PlayerEffectiveSpeedTotal ||
            entered.Sum(p => p.BossSpeedTotal) != _stats.MonsterEffectiveSpeedTotal ||
            entered.Sum(p => (long)p.PlayerSpeedSamples) != _stats.PlayerEffectiveSpeedSamples ||
            entered.Sum(p => (long)p.BossSpeedSamples) != _stats.MonsterEffectiveSpeedSamples)
        {
            throw new InvalidOperationException("Boss phase speed totals do not reconcile.");
        }

        if (entered.Sum(p => (long)p.BossActions) != _stats.EnemyAttackAttempts ||
            entered.Sum(p => (long)p.Dodged) != _stats.DodgedEnemyAttacks)
        {
            throw new InvalidOperationException("Boss phase attack observations do not reconcile.");
        }

        if (entered.Sum(p => p.OutgoingDoT) != _stats.OutgoingDoT.FinalDamage ||
            entered.Sum(p => p.IncomingDoT) != _stats.IncomingDoT.FinalDamage)
        {
            throw new InvalidOperationException("Boss phase round-based DoT totals do not reconcile.");
        }

        if (entered.Sum(p => p.ActualOutgoingDoT.FinalDamage) != _stats.OutgoingDoT.FinalDamage ||
            entered.Sum(p => p.ActualIncomingDoT.FinalDamage) != _stats.IncomingDoT.FinalDamage)
        {
            throw new InvalidOperationException("Boss phase event-based DoT totals do not reconcile.");
        }

        if (entered.Sum(p => p.ActualOutgoingDoT.Ticks) != _stats.OutgoingDoT.Ticks ||
            entered.Sum(p => p.ActualIncomingDoT.Ticks) != _stats.IncomingDoT.Ticks)
        {
            throw new InvalidOperationException("Boss phase DoT tick counts do not reconcile.");
        }

        var actualHPRemoved = entered.Sum(p => p.IncomingHPRemoved + p.ActualIncomingDoT.ActualHealthRemoved);

        if (actualHPRemoved != _stats.ActualPlayerHPDamage)
            throw new InvalidOperationException("Boss battle actual HP damage does not reconcile.");

        if (entered.Sum(p => p.HealthUses) != _stats.HealthUses ||
            entered.Sum(p => p.RepairUses) != _stats.RepairUses ||
            entered.Sum(p => p.ResourceUses) != _stats.ResourceUses ||
            entered.Sum(p => p.CombatHealing) != _stats.HealthRestored)
        {
            throw new InvalidOperationException("Boss phase consumable or healing observations do not reconcile.");
        }

        if (entered.Sum(p => p.PlayerAttacks) != _stats.Attacks ||
            entered.Sum(p => p.PlayerSkills) != _stats.Skills ||
            entered.Sum(p => p.PlayerUltimates) != _stats.Ultimates)
        {
            throw new InvalidOperationException("Boss phase player action observations do not reconcile.");
        }

        var strategies = _stats.StrategyStats.Values;

        if (entered.Sum(p => (long)p.SupportActivations) != strategies.Sum(s => s.SupportSkillsUsed) ||
            entered.Sum(p => (long)p.HealingActions) != strategies.Sum(s => s.HealingSkillsUsed) ||
            entered.Sum(p => (long)p.BuffActions) != strategies.Sum(s => s.BuffSkillsUsed) ||
            entered.Sum(p => (long)p.DebuffActions) != strategies.Sum(s => s.DebuffSkillsUsed))
        {
            throw new InvalidOperationException("Boss phase support observations do not reconcile.");
        }

        if (entered.Sum(p => p.BossHealing) != strategies.Sum(s => s.HealingRestored))
            throw new InvalidOperationException("Boss phase healing observations do not reconcile.");

        if (Math.Abs(entered.Sum(p => p.BuffPowerApplied) - strategies.Sum(s => s.BuffPowerApplied)) > 0.000001M ||
            Math.Abs(entered.Sum(p => p.DebuffPowerApplied) - strategies.Sum(s => s.DebuffPowerApplied)) > 0.000001M)
        {
            throw new InvalidOperationException("Boss phase modifier observations do not reconcile.");
        }
    }
}