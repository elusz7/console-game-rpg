using ConsoleGame.Diagnostics.Models;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public sealed class DiagnosticEncounterObserver(Player player, List<Monster> monsters)
{
    private const decimal ValidationTolerance = 0.000001M;

    private int _roundHP;

    private bool _encounterStarted;
    private bool _encounterCompleted;
    private bool _roundActive;

    public PlayerDeathAttribution? DeathAttribution { get; private set; }

    public bool EncounterHasStarted => _encounterStarted;
    public bool EncounterHasCompleted => _encounterCompleted;

    public int MinimumObservedHP { get; private set; } = Math.Max(0, player.CurrentHealth);

    public int MaximumActionLoss, MaximumRoundLoss;
    public int MonsterActions, DodgedActions;
    public int SupportActions, HealingActions, BuffActions, DebuffActions;
    public int HealingTargets, BuffTargets, DebuffTargets;

    public decimal EnemyRawDamage;
    public long EnemyResolvedDamage, EnemyActionHPLoss, EnemyOverkill;

    public long EnemyHealing, EnemySelfHealing, EnemyAllyHealing;
    public decimal EnemyHealingRequested, EnemyHealingPrevented;
    public decimal EnemyOverhealing, EnemyHealingRoundingAdjustment;

    public decimal BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied;
    public decimal DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied;

    public readonly Dictionary<string, int> Actions = new(), Skills = new(), Behaviors = new(), SupportTypes = new();
    public readonly Dictionary<string, int> SupportSkills = new(), SupportBehaviors = new();

    public readonly Dictionary<string, int> BehaviorThreats = new(),
        OpeningBehaviors = new(),
        OpeningBehaviorThreats = new();

    public readonly Dictionary<string, int> BuffTargetsByStat = new(), DebuffTargetsByStat = new();

    public long SupportModifierDurationTotal;

    #region Calculated Statistics

    public int SupportTargets => checked(HealingTargets + BuffTargets + DebuffTargets);
    public int ModifierTargets => checked(BuffTargets + DebuffTargets);

// Enemy attack effectiveness
    public int LandedActions => MonsterActions - DodgedActions;

    public decimal EnemyHitRate => SafeRatio(LandedActions, MonsterActions);
    public decimal EnemyDodgeRate => SafeRatio(DodgedActions, MonsterActions);

    public decimal AverageRawDamagePerAttack => SafeRatio(EnemyRawDamage, MonsterActions);
    public decimal AverageResolvedDamagePerAttack => SafeRatio(EnemyResolvedDamage, MonsterActions);
    public decimal AverageActualDamagePerAttack => SafeRatio(EnemyActionHPLoss, MonsterActions);
    public decimal AverageActualDamagePerLandedAttack => SafeRatio(EnemyActionHPLoss, LandedActions);

    public decimal EnemyOverkillRate => SafeRatio(EnemyOverkill, EnemyResolvedDamage);

// Enemy support activity
    public decimal AverageTargetsPerActivation => SafeRatio(SupportTargets, SupportActions);
    public decimal AverageHealingTargetsPerActivation => SafeRatio(HealingTargets, HealingActions);
    public decimal AverageBuffTargetsPerActivation => SafeRatio(BuffTargets, BuffActions);
    public decimal AverageDebuffTargetsPerActivation => SafeRatio(DebuffTargets, DebuffActions);

// Enemy healing
    public decimal EnemyHealingAfterPrevention => EnemyHealingRequested - EnemyHealingPrevented;
    public decimal EnemyHealingWaste => EnemyHealingPrevented + EnemyOverhealing;
    public decimal EnemyApplicableHealing => EnemyHealingRequested - EnemyHealingWaste;

    public decimal AverageHealingPerActivation => SafeRatio(EnemyHealing, HealingActions);
    public decimal AverageHealingPerTarget => SafeRatio(EnemyHealing, HealingTargets);

    public decimal HealingEfficiency => SafeRatio(EnemyHealing, EnemyHealingRequested);
    public decimal HealingPreventionRate => SafeRatio(EnemyHealingPrevented, EnemyHealingRequested);
    public decimal OverhealingRate => SafeRatio(EnemyOverhealing, EnemyHealingRequested);
    public decimal HealingWasteRate => SafeRatio(EnemyHealingWaste, EnemyHealingRequested);

    public decimal SelfHealingShare => SafeRatio(EnemySelfHealing, EnemyHealing);
    public decimal AllyHealingShare => SafeRatio(EnemyAllyHealing, EnemyHealing);

// Buff effectiveness
    public decimal BuffPowerInapplicable => BuffPowerRequested - BuffPowerApplicable;
    public decimal BuffPowerUnrealized => BuffPowerApplicable - BuffPowerApplied;

    public decimal BuffApplicabilityRatio => SafeRatio(BuffPowerApplicable, BuffPowerRequested);
    public decimal BuffApplicationEfficiency => SafeRatio(BuffPowerApplied, BuffPowerApplicable);
    public decimal BuffApplicationRatio => SafeRatio(BuffPowerApplied, BuffPowerRequested);

// Debuff effectiveness
    public decimal DebuffPowerInapplicable => DebuffPowerRequested - DebuffPowerApplicable;
    public decimal DebuffPowerUnrealized => DebuffPowerApplicable - DebuffPowerApplied;

    public decimal DebuffApplicabilityRatio => SafeRatio(DebuffPowerApplicable, DebuffPowerRequested);
    public decimal DebuffApplicationEfficiency => SafeRatio(DebuffPowerApplied, DebuffPowerApplicable);
    public decimal DebuffApplicationRatio => SafeRatio(DebuffPowerApplied, DebuffPowerRequested);

// Modifier duration
    public decimal AverageModifierDuration => SafeRatio(SupportModifierDurationTotal, ModifierTargets);

// Death attribution
    public bool HasAttributedPlayerDeath => DeathAttribution?.HasMonsterAttribution == true;

    #endregion

    public void EncounterStarted()
    {
        if (_encounterStarted)
            throw new InvalidOperationException("Encounter observation has already started.");

        if (!monsters.Any(m => m.CurrentHealth > 0))
            throw new InvalidOperationException("Cannot observe an encounter without living monsters.");

        _encounterStarted = true;

        foreach (var monster in monsters.Where(m => m.CurrentHealth > 0))
        {
            Increment(OpeningBehaviors, monster.BehaviorType.ToString());
            Increment(OpeningBehaviorThreats, GetBehaviorThreatKey(monster));
        }

        ObserveHP();
    }

    public void RoundStarted()
    {
        EnsureEncounterActive();

        if (_roundActive)
            throw new InvalidOperationException("Previous observed round has not completed.");

        _roundActive = true;
        _roundHP = Math.Max(0, player.CurrentHealth);

        ObserveHP();
    }

    public void RoundCompleted()
    {
        EnsureEncounterActive();

        if (!_roundActive)
            throw new InvalidOperationException("No active round to complete.");

        ObserveHP();

        var loss = Math.Max(0, _roundHP - Math.Max(0, player.CurrentHealth));

        MaximumRoundLoss = Math.Max(MaximumRoundLoss, loss);

        _roundActive = false;
    }

    private void EnsureEncounterActive()
    {
        if (!_encounterStarted)
            throw new InvalidOperationException("Encounter observation has not started.");

        if (_encounterCompleted)
            throw new InvalidOperationException("Encounter observation has already completed.");
    }

    public void BeforeMonsterTurn(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        EnsureEncounterActive();

        ObserveHP();
    }

    public void ObservePlayerHealth()
    {
        EnsureEncounterActive();

        ObserveHP();
    }

    private void ObserveHP()
    {
        MinimumObservedHP = Math.Min(MinimumObservedHP, Math.Max(0, player.CurrentHealth));
    }

    public void AttackResolved(Monster monster, AttackResolutionResult result, int monsterHealthBefore,
        int playerHealthBefore)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(result);

        EnsureEncounterActive();

        var rawDamage = result.IncomingStandardDamage + result.IncomingElementalDamage;
        var resolvedDamage = (long)result.FinalStandardDamage + result.FinalElementalDamage;

        var healthBefore = Math.Max(0, playerHealthBefore);
        var healthAfter = Math.Max(0, player.CurrentHealth);

        var loss = Math.Max(0, healthBefore - healthAfter);

        if (rawDamage < 0M || resolvedDamage < 0)
            throw new InvalidOperationException("Enemy attack contains negative damage.");

        if (loss > resolvedDamage)
            throw new InvalidOperationException("Enemy attack HP loss exceeds resolved damage.");

        if (result.IsDodged && (resolvedDamage != 0 || loss != 0))
            throw new InvalidOperationException("Dodged enemy attack caused damage.");

        var overkill = resolvedDamage - loss;

        var skill = result.SkillResult?.Skill;

        var category = skill switch
        {
            BossSkill => "Signature",
            UltimateSkill => "Ultimate",
            DamageSkill => "DamageSkill",
            SupportSkill => "Support+Basic",
            null => "Basic",
            _ => "Other"
        };

        checked
        {
            MonsterActions++;

            if (result.IsDodged)
                DodgedActions++;

            EnemyRawDamage += rawDamage;
            EnemyResolvedDamage += resolvedDamage;
            EnemyActionHPLoss += loss;
            EnemyOverkill += overkill;
        }

        Increment(Behaviors, monster.BehaviorType.ToString());
        Increment(BehaviorThreats, GetBehaviorThreatKey(monster));

        Increment(Actions, category);

        if (skill != null)
            Increment(Skills, skill.Name);

        MaximumActionLoss = Math.Max(MaximumActionLoss, loss);

        ObserveHP();
    }

    public void SupportResolved(Monster monster, SkillResolutionResult result)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(result);

        EnsureEncounterActive();

        if (result.Skill is not SupportSkill skill || !result.HasSupportResults)
            throw new ArgumentException("Expected a successful support activation.", nameof(result));

        var isHealing = skill.StatAffected == StatType.Health;

        if (!isHealing && skill.SupportEffect is not (SupportEffectType.Boost or SupportEffectType.Reduce))
            throw new InvalidOperationException("Unsupported enemy support effect.");

        foreach (var support in result.SupportResults)
        {
            if (support.IsHealing != isHealing ||
                support.StatAffected != skill.StatAffected ||
                support.SupportEffect != skill.SupportEffect)
            {
                throw new InvalidOperationException("Support target resolution does not match its skill.");
            }

            if (support.IsHealing)
                ValidateHealingResult(monster, support);
            else
                ValidateModifierResult(support);
        }

        checked
        {
            SupportActions++;

            if (isHealing)
                HealingActions++;
            else if (skill.SupportEffect == SupportEffectType.Boost)
                BuffActions++;
            else
                DebuffActions++;
        }

        Increment(SupportSkills, skill.Name);
        Increment(SupportBehaviors, monster.BehaviorType.ToString());
        Increment(SupportTypes, $"{skill.StatAffected}/{skill.SupportEffect}/{skill.TargetType}");

        foreach (var support in result.SupportResults)
        {
            if (support.IsHealing)
                RecordHealing(monster, support);
            else
                RecordModifier(support);
        }

        ObserveHP();
    }

    private void RecordHealing(Monster caster, SupportEffectResolutionResult support)
    {
        var healing = support.Healing
                      ?? throw new InvalidOperationException("Missing support healing result.");

        var restored = healing.Restored;

        checked
        {
            HealingTargets++;

            EnemyHealingRequested += healing.Requested;
            EnemyHealingPrevented += healing.PreventedByEffects;
            EnemyOverhealing += healing.Overhealing;
            EnemyHealingRoundingAdjustment += healing.RoundingAdjustment;

            EnemyHealing += restored;

            if (ReferenceEquals(caster, support.Target))
                EnemySelfHealing += restored;
            else
                EnemyAllyHealing += restored;
        }
    }

    private static void ValidateHealingResult(Monster caster, SupportEffectResolutionResult support)
    {
        var healing = support.Healing
                      ?? throw new InvalidOperationException("Missing support healing result.");

        if (!ReferenceEquals(caster, support.Target) && support.Target is not Monster)
            throw new InvalidOperationException("Enemy healing resolved against an invalid target.");

        if (healing.Requested < 0M || healing.PreventedByEffects < 0M ||
            healing.Overhealing < 0M || healing.Restored < 0)
        {
            throw new InvalidOperationException("Enemy healing contains negative measurements.");
        }

        if (healing.PreventedByEffects + healing.Overhealing > healing.Requested + ValidationTolerance)
            throw new InvalidOperationException("Enemy healing waste exceeds requested power.");

        if (Math.Abs(healing.RoundingAdjustment) > 0.5M + ValidationTolerance)
            throw new InvalidOperationException("Invalid enemy healing rounding adjustment.");

        var applicable = healing.Requested - healing.PreventedByEffects - healing.Overhealing;

        if (Math.Abs(applicable + healing.RoundingAdjustment - healing.Restored) > ValidationTolerance)
            throw new InvalidOperationException("Enemy healing conservation failed.");

        if (support.AppliedPower != healing.Restored)
            throw new InvalidOperationException("Applied support power does not match actual restored HP.");

        if (Math.Abs(support.RequestedPower - healing.Requested) > ValidationTolerance)
            throw new InvalidOperationException("Requested support power does not match requested healing.");
    }


    private void RecordModifier(SupportEffectResolutionResult support)
    {
        checked
        {
            SupportModifierDurationTotal += support.Duration;

            switch (support.SupportEffect)
            {
                case SupportEffectType.Boost:
                    BuffTargets++;

                    BuffPowerRequested += support.RequestedPower;
                    BuffPowerApplicable += support.ApplicablePower;
                    BuffPowerApplied += support.AppliedPower;

                    Increment(BuffTargetsByStat, support.StatAffected.ToString());

                    break;

                case SupportEffectType.Reduce:
                    DebuffTargets++;

                    DebuffPowerRequested += support.RequestedPower;
                    DebuffPowerApplicable += support.ApplicablePower;
                    DebuffPowerApplied += support.AppliedPower;

                    Increment(DebuffTargetsByStat, support.StatAffected.ToString());

                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(support.SupportEffect));
            }
        }
    }

    private static void ValidateModifierResult(SupportEffectResolutionResult support)
    {
        if (support.IsHealing || support.StatAffected == StatType.Health)
            throw new InvalidOperationException("Healing cannot be recorded as a stat modifier.");

        if (!Enum.IsDefined(support.StatAffected))
            throw new InvalidOperationException("Invalid affected stat.");

        if (support.SupportEffect is not (SupportEffectType.Boost or SupportEffectType.Reduce))
            throw new InvalidOperationException("Invalid support modifier effect.");

        if (support.Duration <= 0)
            throw new InvalidOperationException("Support modifier duration must be positive.");

        ValidateModifierPower(
            support.RequestedPower,
            support.ApplicablePower,
            support.AppliedPower,
            support.SupportEffect.ToString());
    }

    private static void ValidateModifierPower(decimal requested, decimal applicable, decimal applied, string category)
    {
        if (requested < 0M || applicable < 0M || applied < 0M)
            throw new InvalidOperationException($"{category} contains negative modifier power.");

        if (applicable > requested + ValidationTolerance)
            throw new InvalidOperationException($"{category} applicable power exceeds requested power.");

        if (applied > applicable + ValidationTolerance)
            throw new InvalidOperationException($"{category} applied power exceeds applicable power.");
    }

    private static string GetBehaviorThreatKey(Monster monster)
        => $"{monster.BehaviorType}/{monster.ThreatLevel}";

    public void OnPlayerDeathAttribution(PlayerDeathAttribution? attribution)
    {
        DeathAttribution = attribution;

        ObserveHP();
    }

    public void EncounterCompleted()
    {
        if (!_encounterStarted)
            throw new InvalidOperationException("Encounter observation has not started.");

        if (_encounterCompleted)
            throw new InvalidOperationException("Encounter observation has already completed.");

        ObserveHP();

        if (_roundActive)
            RoundCompleted();

        _encounterCompleted = true;

        Validate();
    }

    #region Validation

    public void Validate()
    {
        ValidateActions();
        ValidateDamage();
        ValidateSupport();
        ValidateHealing();
        ValidateModifiers();
        ValidateHealthObservations();
        ValidateDistributions();
        ValidateDeathAttribution();
    }

    private void ValidateActions()
    {
        if (MonsterActions < 0 || DodgedActions < 0 || DodgedActions > MonsterActions)
            throw new InvalidOperationException("Invalid enemy action counters.");

        if (Actions.Values.Sum(count => (long)count) != MonsterActions ||
            Behaviors.Values.Sum(count => (long)count) != MonsterActions ||
            BehaviorThreats.Values.Sum(count => (long)count) != MonsterActions)
        {
            throw new InvalidOperationException("Enemy action accounting failed.");
        }

        if (Skills.Values.Sum(count => (long)count) != MonsterActions - Actions.GetValueOrDefault("Basic"))
            throw new InvalidOperationException("Enemy attack skill accounting failed.");

        var openingMonsters = OpeningBehaviors.Values.Sum(count => (long)count);

        if (openingMonsters != OpeningBehaviorThreats.Values.Sum(count => (long)count))
            throw new InvalidOperationException("Opening monster behavior distribution does not reconcile.");

        if (openingMonsters > monsters.Count)
            throw new InvalidOperationException("Opening monster observations exceed encountered population.");

        if (_encounterStarted && openingMonsters == 0)
            throw new InvalidOperationException("Encounter started without recorded opening monsters.");
    }

    private void ValidateDamage()
    {
        if (EnemyRawDamage < 0M || EnemyResolvedDamage < 0 ||
            EnemyActionHPLoss < 0 || EnemyOverkill < 0)
        {
            throw new InvalidOperationException("Negative enemy damage measurements.");
        }

        if (EnemyResolvedDamage != (decimal)EnemyActionHPLoss + EnemyOverkill)
            throw new InvalidOperationException("Enemy damage conservation failed.");

        if (MaximumActionLoss > EnemyActionHPLoss)
            throw new InvalidOperationException("Maximum enemy action loss exceeds total action HP loss.");

        if (MonsterActions == 0 &&
            (EnemyRawDamage != 0M || EnemyResolvedDamage != 0 ||
             EnemyActionHPLoss != 0 || EnemyOverkill != 0 ||
             MaximumActionLoss != 0))
        {
            throw new InvalidOperationException("Enemy attack damage recorded without attack observations.");
        }

        if (LandedActions == 0 && EnemyResolvedDamage != 0)
            throw new InvalidOperationException("Resolved enemy damage recorded without landed attacks.");
    }

    private void ValidateSupport()
    {
        if (SupportActions < 0 || HealingActions < 0 ||
            BuffActions < 0 || DebuffActions < 0 ||
            HealingTargets < 0 || BuffTargets < 0 || DebuffTargets < 0)
        {
            throw new InvalidOperationException("Negative enemy support counters.");
        }

        if (SupportActions != (long)HealingActions + BuffActions + DebuffActions)
            throw new InvalidOperationException("Enemy support action categories do not reconcile.");

        if (SupportTypes.Values.Sum(count => (long)count) != SupportActions ||
            SupportSkills.Values.Sum(count => (long)count) != SupportActions ||
            SupportBehaviors.Values.Sum(count => (long)count) != SupportActions)
        {
            throw new InvalidOperationException("Enemy support activation observations do not reconcile.");
        }

        ValidateTargetCounts(HealingActions, HealingTargets, "Healing");
        ValidateTargetCounts(BuffActions, BuffTargets, "Buff");
        ValidateTargetCounts(DebuffActions, DebuffTargets, "Debuff");
    }

    private static void ValidateTargetCounts(int activations, int targets, string category)
    {
        if (targets < activations)
            throw new InvalidOperationException($"{category} target count is below activation count.");

        if (activations == 0 && targets != 0)
            throw new InvalidOperationException($"{category} targets recorded without activations.");
    }

    private void ValidateHealing()
    {
        if (EnemyHealing < 0 || EnemySelfHealing < 0 || EnemyAllyHealing < 0 ||
            EnemyHealingRequested < 0M || EnemyHealingPrevented < 0M ||
            EnemyOverhealing < 0M)
        {
            throw new InvalidOperationException("Negative enemy healing measurements.");
        }

        if (EnemyHealing != (decimal)EnemySelfHealing + EnemyAllyHealing)
            throw new InvalidOperationException("Enemy healing target distribution does not reconcile.");

        if (EnemyHealingWaste > EnemyHealingRequested + ValidationTolerance)
            throw new InvalidOperationException("Enemy healing waste exceeds requested healing.");

        if (Math.Abs(EnemyApplicableHealing + EnemyHealingRoundingAdjustment - EnemyHealing) >
            ValidationTolerance)
        {
            throw new InvalidOperationException("Enemy healing conservation failed.");
        }

        if (Math.Abs(EnemyHealingRoundingAdjustment) > 0.5M * HealingTargets + ValidationTolerance)
            throw new InvalidOperationException("Aggregate enemy healing rounding exceeds possible adjustment.");

        if (HealingTargets == 0 &&
            (EnemyHealing != 0 || EnemyHealingRequested != 0M ||
             EnemyHealingPrevented != 0M || EnemyOverhealing != 0M ||
             EnemyHealingRoundingAdjustment != 0M))
        {
            throw new InvalidOperationException("Enemy healing recorded without healing targets.");
        }
    }

    private void ValidateModifiers()
    {
        ValidateModifierPower(BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied, "Enemy buff");
        ValidateModifierPower(DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied, "Enemy debuff");

        if (BuffTargetsByStat.Values.Sum(count => (long)count) != BuffTargets ||
            DebuffTargetsByStat.Values.Sum(count => (long)count) != DebuffTargets)
        {
            throw new InvalidOperationException("Enemy modifier target distribution does not reconcile.");
        }

        if (BuffTargets == 0 &&
            (BuffPowerRequested != 0M || BuffPowerApplicable != 0M || BuffPowerApplied != 0M))
        {
            throw new InvalidOperationException("Enemy buff power recorded without buff targets.");
        }

        if (DebuffTargets == 0 &&
            (DebuffPowerRequested != 0M || DebuffPowerApplicable != 0M || DebuffPowerApplied != 0M))
        {
            throw new InvalidOperationException("Enemy debuff power recorded without debuff targets.");
        }

        if (SupportModifierDurationTotal < ModifierTargets ||
            (ModifierTargets == 0 && SupportModifierDurationTotal != 0))
        {
            throw new InvalidOperationException("Invalid enemy support modifier durations.");
        }
    }

    private void ValidateHealthObservations()
    {
        if (MinimumObservedHP < 0 || MinimumObservedHP > player.MaxHealth ||
            MaximumActionLoss < 0 || MaximumRoundLoss < 0)
        {
            throw new InvalidOperationException("Invalid player health observations.");
        }

        if (_encounterCompleted && MinimumObservedHP > Math.Max(0, player.CurrentHealth))
            throw new InvalidOperationException("Minimum observed HP exceeds terminal player health.");

        if (_encounterCompleted && _roundActive)
            throw new InvalidOperationException("Completed encounter contains an unfinished observed round.");
    }

    private void ValidateDistributions()
    {
        Dictionary<string, int>[] distributions =
        [
            Actions,
            Skills,
            Behaviors,
            BehaviorThreats,

            OpeningBehaviors,
            OpeningBehaviorThreats,

            SupportTypes,
            SupportSkills,
            SupportBehaviors,

            BuffTargetsByStat,
            DebuffTargetsByStat
        ];

        if (distributions.Any(d => d.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value <= 0)))
            throw new InvalidOperationException("Invalid encounter observer distribution.");

        ValidateStatDistribution(BuffTargetsByStat);
        ValidateStatDistribution(DebuffTargetsByStat);
    }

    private static void ValidateStatDistribution(Dictionary<string, int> distribution)
    {
        foreach (var (key, count) in distribution)
        {
            if (!Enum.TryParse<StatType>(key, out var stat) ||
                !Enum.IsDefined(stat) || stat == StatType.Health ||
                count <= 0)
            {
                throw new InvalidOperationException($"Invalid support modifier stat distribution: {key}.");
            }
        }
    }

    private void ValidateDeathAttribution()
    {
        if (DeathAttribution == null)
            return;

        if (!Enum.IsDefined(DeathAttribution.Cause))
            throw new InvalidOperationException("Invalid player death attribution cause.");

        if (DeathAttribution.Behavior is { } behavior && !Enum.IsDefined(behavior))
            throw new InvalidOperationException("Invalid lethal monster behavior.");

        if (DeathAttribution.Element is { } element && !Enum.IsDefined(element))
            throw new InvalidOperationException("Invalid lethal elemental attribution.");

        if (DeathAttribution.HasMonsterAttribution && DeathAttribution.Behavior == null)
            throw new InvalidOperationException("Attributed player death is missing monster behavior.");

        if (_encounterCompleted && player.CurrentHealth > 0)
            throw new InvalidOperationException("Player death attribution recorded for a surviving player.");
    }

    #endregion
}