using ConsoleGame.Diagnostics.Combat;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class BossPhaseBattleStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Phase outcomes
    public int Entered, Completed, Deaths, Stalls, Timeouts;

    // Phase snapshots
    public readonly BossSnapshotStats Entry = new(), Exit = new();

    // Round activity
    public readonly Metric Rounds = new(), PhaseCrossingRounds = new();

    // Initiative
    public long InitiativeRounds, PlayerFirstRounds, InitiativeTies;
    public long PlayerSpeedSamples, BossSpeedSamples;
    public decimal PlayerSpeedTotal, BossSpeedTotal;

    // Resolved attack categories
    public readonly Metric Actions = new(), Basic = new(), Regular = new(),
        Ultimate = new(), Signature = new(), Support = new();

    public long Dodged, Other;

    // Independently resolved support activations
    public readonly Metric SupportActivations = new();
    public readonly Metric HealingTargets = new(), BuffTargets = new(), DebuffTargets = new();

    public long HealingActions, BuffActions, DebuffActions;

    // Incoming direct damage
    public readonly Metric RawIncoming = new(), ResolvedIncoming = new(),
        ActualIncoming = new(), IncomingOverkill = new();

    // Boss healing accounting
    public readonly Metric BossHealing = new(),
        BossHealingRequested = new(),
        BossHealingPrevented = new(),
        BossOverhealing = new(),
        BossHealingRoundingAdjustment = new();

    // Support modifier accounting
    public readonly Metric BuffRequested = new(), BuffApplicable = new(), BuffApplied = new();
    public readonly Metric DebuffRequested = new(), DebuffApplicable = new(), DebuffApplied = new();
    public readonly Metric ModifierDuration = new();

    // Round-based damage
    public readonly Metric MaxActionHP = new(), MaxRoundHP = new(), RoundHP = new(),
        Direct = new(), DirectElemental = new(), OutDoT = new(), InDoT = new();

    // Actual phase-specific DoT accounting
    public readonly DoTCombatStats ActualOutgoingDoT = new();
    public readonly DoTCombatStats ActualIncomingDoT = new();

    // Player combat activity
    public readonly Metric HealthUses = new(), RepairUses = new(), ResourceUses = new(),
        Healing = new(), PlayerAttacks = new(), PlayerSkills = new(), PlayerUltimates = new();

    // Skill and modifier distributions
    public readonly Dictionary<string, int> Skills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> SupportSkills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> SupportTypes = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> BuffTargetsByStat = new();
    public readonly Dictionary<string, int> DebuffTargetsByStat = new();

    #region Calculated Statistics

    public int Failed => Deaths + Stalls + Timeouts;

    public decimal CompletionRate => Entered == 0 ? 0M : (decimal)Completed / Entered;
    public decimal DeathRate => Entered == 0 ? 0M : (decimal)Deaths / Entered;
    public decimal StallRate => Entered == 0 ? 0M : (decimal)Stalls / Entered;
    public decimal TimeoutRate => Entered == 0 ? 0M : (decimal)Timeouts / Entered;

    public decimal PlayerFirstProbability => InitiativeRounds == 0 ? 0M : (decimal)PlayerFirstRounds / InitiativeRounds;
    public decimal InitiativeTieRate => InitiativeRounds == 0 ? 0M : (decimal)InitiativeTies / InitiativeRounds;

    public decimal MeanPlayerSpeed => PlayerSpeedSamples == 0 ? 0M : PlayerSpeedTotal / PlayerSpeedSamples;
    public decimal MeanBossSpeed => BossSpeedSamples == 0 ? 0M : BossSpeedTotal / BossSpeedSamples;

    public decimal PhaseCrossingRoundRate => Rounds.Sum == 0M ? 0M : PhaseCrossingRounds.Sum / Rounds.Sum;

    public decimal AttackDodgeRate => Actions.Sum == 0M ? 0M : Dodged / Actions.Sum;
    public decimal AttackHitRate => Actions.Sum == 0M ? 0M : (Actions.Sum - Dodged) / Actions.Sum;

    public decimal AverageResolvedDamagePerAttack => Actions.Sum == 0M ? 0M : ResolvedIncoming.Sum / Actions.Sum;
    public decimal AverageHPRemovedPerAttack => Actions.Sum == 0M ? 0M : ActualIncoming.Sum / Actions.Sum;

    public decimal OverkillRate => ResolvedIncoming.Sum == 0M ? 0M : IncomingOverkill.Sum / ResolvedIncoming.Sum;

    public decimal SupportTargets => HealingTargets.Sum + BuffTargets.Sum + DebuffTargets.Sum;
    public decimal ModifierTargets => BuffTargets.Sum + DebuffTargets.Sum;

    public decimal AverageSupportTargets => SupportActivations.Sum == 0M ? 0M : SupportTargets / SupportActivations.Sum;

    public decimal AverageHealingPerActivation => HealingActions == 0 ? 0M : BossHealing.Sum / HealingActions;
    public decimal AverageHealingPerTarget => HealingTargets.Sum == 0M ? 0M : BossHealing.Sum / HealingTargets.Sum;

    public decimal HealingEfficiency => BossHealingRequested.Sum == 0M ? 0M : BossHealing.Sum / BossHealingRequested.Sum;

    public decimal BuffApplicationRatio => BuffRequested.Sum == 0M ? 0M : BuffApplied.Sum / BuffRequested.Sum;
    public decimal DebuffApplicationRatio => DebuffRequested.Sum == 0M ? 0M : DebuffApplied.Sum / DebuffRequested.Sum;

    public decimal AverageModifierDuration => ModifierTargets == 0M ? 0M : ModifierDuration.Sum / ModifierTargets;

    public decimal IncomingDoTShare
    {
        get
        {
            var total = ActualIncoming.Sum + ActualIncomingDoT.ActualHealthRemoved;

            return total == 0M ? 0M : ActualIncomingDoT.ActualHealthRemoved / total;
        }
    }

    #endregion

    #region Observation Aggregation

    public void Add(BossPhaseObservation p)
    {
        ArgumentNullException.ThrowIfNull(p);

        p.Validate();

        RecordOutcome(p);
        RecordSnapshots(p);
        RecordRoundActivity(p);
        RecordInitiative(p);
        RecordAttacks(p);
        RecordSupport(p);
        RecordDamage(p);
        RecordHealing(p);
        RecordModifiers(p);
        RecordPlayerActivity(p);
        RecordDistributions(p);
    }

    private void RecordOutcome(BossPhaseObservation p)
    {
        Entered++;

        if (p.Completed)
            Completed++;

        switch (p.TerminalOutcome)
        {
            case EncounterOutcome.Death:
                Deaths++;
                break;

            case EncounterOutcome.WeaponlessStall:
            case EncounterOutcome.Stall:
                Stalls++;
                break;

            case EncounterOutcome.Timeout:
                Timeouts++;
                break;

            case EncounterOutcome.Victory:
            case null:
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(p.TerminalOutcome));
        }
    }

    private void RecordSnapshots(BossPhaseObservation p)
    {
        Entry.Add(p.Entry);
        Exit.Add(p.Exit ?? throw new InvalidOperationException("Missing phase exit."));
    }

    private void RecordRoundActivity(BossPhaseObservation p)
    {
        Rounds.Add(p.RoundsStarted);
        PhaseCrossingRounds.Add(p.PhaseCrossingRounds);

        RoundHP.Add(p.RoundHPRemoved);

        if (p.RoundsStarted > 0)
            MaxRoundHP.Add(p.MaxRoundHPRemoved);
    }

    private void RecordInitiative(BossPhaseObservation p)
    {
        InitiativeRounds += p.InitiativeRounds;
        PlayerFirstRounds += p.PlayerFirstRounds;
        InitiativeTies += p.InitiativeTies;

        PlayerSpeedSamples += p.PlayerSpeedSamples;
        BossSpeedSamples += p.BossSpeedSamples;

        PlayerSpeedTotal += p.PlayerSpeedTotal;
        BossSpeedTotal += p.BossSpeedTotal;
    }

    private void RecordAttacks(BossPhaseObservation p)
    {
        Actions.Add(p.BossActions);

        Basic.Add(p.Basic);
        Regular.Add(p.Regular);
        Ultimate.Add(p.Ultimate);
        Signature.Add(p.Signature);
        Support.Add(p.Support);

        Other += p.Other;
        Dodged += p.Dodged;

        if (p.BossActions > 0)
            MaxActionHP.Add(p.MaxIncomingAction);
    }

    private void RecordSupport(BossPhaseObservation p)
    {
        SupportActivations.Add(p.SupportActivations);

        HealingActions += p.HealingActions;
        BuffActions += p.BuffActions;
        DebuffActions += p.DebuffActions;

        HealingTargets.Add(p.HealingTargets);
        BuffTargets.Add(p.BuffTargets);
        DebuffTargets.Add(p.DebuffTargets);
    }

    private void RecordDamage(BossPhaseObservation p)
    {
        RawIncoming.Add(p.IncomingRaw);
        ResolvedIncoming.Add(p.IncomingResolved);
        ActualIncoming.Add(p.IncomingHPRemoved);
        IncomingOverkill.Add(p.IncomingOverkill);

        Direct.Add(p.DirectDamage);
        DirectElemental.Add(p.DirectElemental);

        // Activity assigned to the phase at round start.
        OutDoT.Add(p.OutgoingDoT);
        InDoT.Add(p.IncomingDoT);

        // Activity assigned to the phase receiving the actual tick.
        ActualOutgoingDoT.Merge(p.ActualOutgoingDoT);
        ActualIncomingDoT.Merge(p.ActualIncomingDoT);
    }

    private void RecordHealing(BossPhaseObservation p)
    {
        BossHealing.Add(p.BossHealing);

        BossHealingRequested.Add(p.BossHealingRequested);
        BossHealingPrevented.Add(p.BossHealingPrevented);
        BossOverhealing.Add(p.BossOverhealing);
        BossHealingRoundingAdjustment.Add(p.BossHealingRoundingAdjustment);
    }

    private void RecordModifiers(BossPhaseObservation p)
    {
        BuffRequested.Add(p.BuffPowerRequested);
        BuffApplicable.Add(p.BuffPowerApplicable);
        BuffApplied.Add(p.BuffPowerApplied);

        DebuffRequested.Add(p.DebuffPowerRequested);
        DebuffApplicable.Add(p.DebuffPowerApplicable);
        DebuffApplied.Add(p.DebuffPowerApplied);

        ModifierDuration.Add(p.SupportModifierDurationTotal);
    }

    private void RecordPlayerActivity(BossPhaseObservation p)
    {
        HealthUses.Add(p.HealthUses);
        RepairUses.Add(p.RepairUses);
        ResourceUses.Add(p.ResourceUses);

        Healing.Add(p.CombatHealing);

        PlayerAttacks.Add(p.PlayerAttacks);
        PlayerSkills.Add(p.PlayerSkills);
        PlayerUltimates.Add(p.PlayerUltimates);
    }

    private void RecordDistributions(BossPhaseObservation p)
    {
        MergeCounts(Skills, p.Skills);
        MergeCounts(SupportSkills, p.SupportSkills);
        MergeCounts(SupportTypes, p.SupportTypes);

        MergeCounts(BuffTargetsByStat, p.BuffTargetsByStat);
        MergeCounts(DebuffTargetsByStat, p.DebuffTargetsByStat);
    }

    #endregion

    #region Merging

    public void Merge(BossPhaseBattleStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge boss phase statistics into themselves.", nameof(other));
        
        other.Validate();

        checked
        {
            Entered += other.Entered;
            Completed += other.Completed;
            Deaths += other.Deaths;
            Stalls += other.Stalls;
            Timeouts += other.Timeouts;

            InitiativeRounds += other.InitiativeRounds;
            PlayerFirstRounds += other.PlayerFirstRounds;
            InitiativeTies += other.InitiativeTies;

            PlayerSpeedSamples += other.PlayerSpeedSamples;
            BossSpeedSamples += other.BossSpeedSamples;

            PlayerSpeedTotal += other.PlayerSpeedTotal;
            BossSpeedTotal += other.BossSpeedTotal;

            Dodged += other.Dodged;
            Other += other.Other;

            HealingActions += other.HealingActions;
            BuffActions += other.BuffActions;
            DebuffActions += other.DebuffActions;
        }

        Entry.Merge(other.Entry);
        Exit.Merge(other.Exit);

        // Round activity
        Rounds.Merge(other.Rounds);
        PhaseCrossingRounds.Merge(other.PhaseCrossingRounds);

        // Attack activity
        Actions.Merge(other.Actions);
        Basic.Merge(other.Basic);
        Regular.Merge(other.Regular);
        Ultimate.Merge(other.Ultimate);
        Signature.Merge(other.Signature);
        Support.Merge(other.Support);

        // Support activity
        SupportActivations.Merge(other.SupportActivations);
        HealingTargets.Merge(other.HealingTargets);
        BuffTargets.Merge(other.BuffTargets);
        DebuffTargets.Merge(other.DebuffTargets);

        // Incoming damage
        RawIncoming.Merge(other.RawIncoming);
        ResolvedIncoming.Merge(other.ResolvedIncoming);
        ActualIncoming.Merge(other.ActualIncoming);
        IncomingOverkill.Merge(other.IncomingOverkill);

        // Healing
        BossHealing.Merge(other.BossHealing);
        BossHealingRequested.Merge(other.BossHealingRequested);
        BossHealingPrevented.Merge(other.BossHealingPrevented);
        BossOverhealing.Merge(other.BossOverhealing);
        BossHealingRoundingAdjustment.Merge(other.BossHealingRoundingAdjustment);

        // Support modifiers
        BuffRequested.Merge(other.BuffRequested);
        BuffApplicable.Merge(other.BuffApplicable);
        BuffApplied.Merge(other.BuffApplied);

        DebuffRequested.Merge(other.DebuffRequested);
        DebuffApplicable.Merge(other.DebuffApplicable);
        DebuffApplied.Merge(other.DebuffApplied);

        ModifierDuration.Merge(other.ModifierDuration);

        // Round-based damage
        MaxActionHP.Merge(other.MaxActionHP);
        MaxRoundHP.Merge(other.MaxRoundHP);
        RoundHP.Merge(other.RoundHP);

        Direct.Merge(other.Direct);
        DirectElemental.Merge(other.DirectElemental);

        OutDoT.Merge(other.OutDoT);
        InDoT.Merge(other.InDoT);

        // Actual phase-specific DoT damage
        ActualOutgoingDoT.Merge(other.ActualOutgoingDoT);
        ActualIncomingDoT.Merge(other.ActualIncomingDoT);

        // Player activity
        HealthUses.Merge(other.HealthUses);
        RepairUses.Merge(other.RepairUses);
        ResourceUses.Merge(other.ResourceUses);

        Healing.Merge(other.Healing);

        PlayerAttacks.Merge(other.PlayerAttacks);
        PlayerSkills.Merge(other.PlayerSkills);
        PlayerUltimates.Merge(other.PlayerUltimates);

        // Distributions
        MergeCounts(Skills, other.Skills);
        MergeCounts(SupportSkills, other.SupportSkills);
        MergeCounts(SupportTypes, other.SupportTypes);

        MergeCounts(BuffTargetsByStat, other.BuffTargetsByStat);
        MergeCounts(DebuffTargetsByStat, other.DebuffTargetsByStat);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateOutcomes();
        ValidateSnapshots();
        ValidateSampleCounts();
        ValidateInitiative();
        ValidateAttackActivity();
        ValidateSupportActivity();
        ValidateDamage();
        ValidateHealing();
        ValidateModifiers();
        ValidateRoundActivity();
        ValidatePlayerActivity();
        ValidateDistributions();

        ActualOutgoingDoT.ValidateCompleteHealthAccounting();
        ActualIncomingDoT.ValidateCompleteHealthAccounting();
    }

    private void ValidateOutcomes()
    {
        if (Entered < 0 || Completed < 0 || Deaths < 0 || Stalls < 0 || Timeouts < 0)
            throw new InvalidOperationException("Negative boss phase outcome counters.");

        if (Entered != (long)Completed + Deaths + Stalls + Timeouts)
            throw new InvalidOperationException("Boss phase outcomes do not reconcile.");
    }

    private void ValidateSnapshots()
    {
        Entry.Validate(Entered);
        Exit.Validate(Entered);
    }

    private void ValidateSampleCounts()
    {
        Metric[] required =
        [
            Rounds, PhaseCrossingRounds,
            Actions, Basic, Regular, Ultimate, Signature, Support,
            SupportActivations, HealingTargets, BuffTargets, DebuffTargets,
            RawIncoming, ResolvedIncoming, ActualIncoming, IncomingOverkill,
            BossHealing, BossHealingRequested, BossHealingPrevented, BossOverhealing,
            BuffRequested, BuffApplicable, BuffApplied,
            DebuffRequested, DebuffApplicable, DebuffApplied,
            ModifierDuration,
            RoundHP, Direct, DirectElemental, OutDoT, InDoT,
            HealthUses, RepairUses, ResourceUses,
            Healing, PlayerAttacks, PlayerSkills, PlayerUltimates
        ];

        if (required.Any(m => m.Count != Entered))
            throw new InvalidOperationException("Boss phase sample counts do not reconcile.");

        if (required.Any(m => m.Count > 0 && m.Minimum < 0M))
            throw new InvalidOperationException("Negative boss phase measurements.");

        // Rounding adjustments can legitimately be negative.
        if (BossHealingRoundingAdjustment.Count != Entered)
            throw new InvalidOperationException("Boss healing rounding samples do not reconcile.");

        if (MaxActionHP.Count > Entered || MaxRoundHP.Count > Entered)
            throw new InvalidOperationException("Boss phase conditional samples exceed entered phases.");

        if ((MaxActionHP.Count > 0 && MaxActionHP.Minimum < 0M) ||
            (MaxRoundHP.Count > 0 && MaxRoundHP.Minimum < 0M))
        {
            throw new InvalidOperationException("Negative boss phase maximum damage measurements.");
        }
    }

    private void ValidateInitiative()
    {
        if (InitiativeRounds < 0 || PlayerFirstRounds < 0 || InitiativeTies < 0 ||
            PlayerSpeedSamples < 0 || BossSpeedSamples < 0 ||
            PlayerSpeedTotal < 0M || BossSpeedTotal < 0M)
        {
            throw new InvalidOperationException("Negative boss phase initiative measurements.");
        }

        if (PlayerFirstRounds > InitiativeRounds ||
            InitiativeTies > InitiativeRounds ||
            InitiativeRounds > Rounds.Sum)
        {
            throw new InvalidOperationException("Boss phase initiative rounds do not reconcile.");
        }

        if (PlayerSpeedSamples != InitiativeRounds || BossSpeedSamples != InitiativeRounds)
            throw new InvalidOperationException("Boss phase speed samples do not reconcile.");

        if ((PlayerSpeedSamples == 0 && PlayerSpeedTotal != 0M) ||
            (BossSpeedSamples == 0 && BossSpeedTotal != 0M))
        {
            throw new InvalidOperationException("Boss phase speed totals recorded without observations.");
        }
    }

    private void ValidateAttackActivity()
    {
        if (Other < 0 || Dodged < 0)
            throw new InvalidOperationException("Negative boss attack observations.");

        var classifiedActions = Basic.Sum + Regular.Sum + Ultimate.Sum +
                                Signature.Sum + Support.Sum + Other;

        if (Actions.Sum != classifiedActions)
            throw new InvalidOperationException("Boss attack categories do not reconcile.");

        if (Dodged > Actions.Sum)
            throw new InvalidOperationException("Boss dodged attacks exceed resolved attacks.");

        if (Skills.Values.Sum(count => (long)count) != Actions.Sum - Basic.Sum)
            throw new InvalidOperationException("Boss attack skill distributions do not reconcile.");

        if (MaxActionHP.Count > Actions.Sum)
            throw new InvalidOperationException("Maximum action observations exceed resolved attacks.");

        if (Actions.Sum == 0M && MaxActionHP.Count != 0)
            throw new InvalidOperationException("Maximum action damage recorded without attacks.");
    }

    private void ValidateSupportActivity()
    {
        if (HealingActions < 0 || BuffActions < 0 || DebuffActions < 0)
            throw new InvalidOperationException("Negative boss support activation counters.");

        if (SupportActivations.Sum != (decimal)HealingActions + BuffActions + DebuffActions)
            throw new InvalidOperationException("Boss support activation categories do not reconcile.");

        if (SupportSkills.Values.Sum(count => (long)count) != SupportActivations.Sum ||
            SupportTypes.Values.Sum(count => (long)count) != SupportActivations.Sum)
        {
            throw new InvalidOperationException("Boss support activation distributions do not reconcile.");
        }

        if (HealingTargets.Sum < HealingActions ||
            BuffTargets.Sum < BuffActions ||
            DebuffTargets.Sum < DebuffActions)
        {
            throw new InvalidOperationException("Boss support target observations do not reconcile.");
        }

        // Successful support activations are independent of follow-up attacks.
        if (Support.Sum > SupportActivations.Sum)
            throw new InvalidOperationException("Support follow-up attacks exceed successful support activations.");
    }

    private void ValidateDamage()
    {
        if (ResolvedIncoming.Sum != ActualIncoming.Sum + IncomingOverkill.Sum)
            throw new InvalidOperationException("Boss incoming damage conservation failed.");

        if (DirectElemental.Sum > Direct.Sum)
            throw new InvalidOperationException("Boss phase elemental damage exceeds direct damage.");

        if (MaxActionHP.Sum > ActualIncoming.Sum)
            throw new InvalidOperationException("Maximum action HP loss exceeds total actual HP loss.");

        if (Actions.Sum == 0M &&
            (RawIncoming.Sum != 0M || ResolvedIncoming.Sum != 0M ||
             ActualIncoming.Sum != 0M || IncomingOverkill.Sum != 0M))
        {
            throw new InvalidOperationException("Boss attack damage recorded without resolved attacks.");
        }

        // Raw damage is not necessarily greater than resolved damage.
        // Minimum damage rules, amplification and rounding can increase it.
    }

    private void ValidateHealing()
    {
        var expectedHealing = BossHealingRequested.Sum + BossHealingRoundingAdjustment.Sum -
                              BossHealingPrevented.Sum - BossOverhealing.Sum;

        if (Math.Abs(expectedHealing - BossHealing.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Boss healing conservation failed.");

        if (HealingTargets.Sum == 0M &&
            (BossHealing.Sum != 0M || BossHealingRequested.Sum != 0M ||
             BossHealingPrevented.Sum != 0M || BossOverhealing.Sum != 0M ||
             BossHealingRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Boss healing recorded without healing targets.");
        }

        if (BossHealing.Sum < HealingTargets.Sum)
            throw new InvalidOperationException("Boss restored health is below successful healing target count.");
        
        if (BossHealingPrevented.Sum + BossOverhealing.Sum >
            BossHealingRequested.Sum + ValidationTolerance)
        {
            throw new InvalidOperationException(
                "Boss phase healing waste exceeds requested healing.");
        }
        
        if (Math.Abs(BossHealingRoundingAdjustment.Sum) >
            HealingTargets.Sum * 0.5M + ValidationTolerance)
        {
            throw new InvalidOperationException(
                "Boss phase healing rounding exceeds possible adjustment.");
        }
    }

    private void ValidateModifiers()
    {
        ValidateModifierPower(BuffRequested, BuffApplicable, BuffApplied, "buff");
        ValidateModifierPower(DebuffRequested, DebuffApplicable, DebuffApplied, "debuff");

        if (BuffTargetsByStat.Values.Sum(count => (long)count) != BuffTargets.Sum ||
            DebuffTargetsByStat.Values.Sum(count => (long)count) != DebuffTargets.Sum)
        {
            throw new InvalidOperationException("Boss modifier target distributions do not reconcile.");
        }

        if (ModifierDuration.Sum < ModifierTargets)
            throw new InvalidOperationException("Boss modifier duration is below modifier target count.");

        if (ModifierTargets == 0M && ModifierDuration.Sum != 0M)
            throw new InvalidOperationException("Boss modifier duration recorded without modifier targets.");

        if (BuffTargets.Sum == 0M &&
            (BuffRequested.Sum != 0M || BuffApplicable.Sum != 0M || BuffApplied.Sum != 0M))
        {
            throw new InvalidOperationException("Boss buff power recorded without buff targets.");
        }

        if (DebuffTargets.Sum == 0M &&
            (DebuffRequested.Sum != 0M || DebuffApplicable.Sum != 0M || DebuffApplied.Sum != 0M))
        {
            throw new InvalidOperationException("Boss debuff power recorded without debuff targets.");
        }
    }

    private static void ValidateModifierPower(Metric requested, Metric applicable, Metric applied, string category)
    {
        if (applicable.Sum > requested.Sum + ValidationTolerance ||
            applied.Sum > applicable.Sum + ValidationTolerance)
        {
            throw new InvalidOperationException($"Boss {category} power does not reconcile.");
        }
    }

    private void ValidateRoundActivity()
    {
        if (PhaseCrossingRounds.Sum > Rounds.Sum)
            throw new InvalidOperationException("Boss phase-crossing rounds exceed started rounds.");

        if (MaxRoundHP.Count > Rounds.Sum)
            throw new InvalidOperationException("Maximum round observations exceed started rounds.");

        if (MaxRoundHP.Sum > RoundHP.Sum)
            throw new InvalidOperationException("Maximum round HP loss exceeds total round HP loss.");

        if (Rounds.Sum == 0M &&
            (RoundHP.Sum != 0M || Direct.Sum != 0M || DirectElemental.Sum != 0M ||
             OutDoT.Sum != 0M || InDoT.Sum != 0M || MaxRoundHP.Count != 0))
        {
            throw new InvalidOperationException("Round-based combat activity recorded without started rounds.");
        }

        // Do not reconcile actual phase-specific DoT against round-based
        // DoT here. A single round may contain multiple boss phases.
        // Those totals reconcile at the complete battle level.
    }

    private void ValidatePlayerActivity()
    {
        if (PlayerUltimates.Sum > PlayerSkills.Sum)
            throw new InvalidOperationException("Player ultimate activations exceed total skill activations.");

        if (Rounds.Sum == 0M &&
            (HealthUses.Sum != 0M || RepairUses.Sum != 0M || ResourceUses.Sum != 0M ||
             Healing.Sum != 0M || PlayerAttacks.Sum != 0M ||
             PlayerSkills.Sum != 0M || PlayerUltimates.Sum != 0M))
        {
            throw new InvalidOperationException("Round-based player activity recorded without started rounds.");
        }
    }

    private void ValidateDistributions()
    {
        Dictionary<string, int>[] distributions =
        [
            Skills, SupportSkills, SupportTypes,
            BuffTargetsByStat, DebuffTargetsByStat
        ];

        if (distributions.Any(dictionary => dictionary.Values.Any(count => count <= 0)))
            throw new InvalidOperationException("Invalid boss phase distribution observations.");
    }

    #endregion
}