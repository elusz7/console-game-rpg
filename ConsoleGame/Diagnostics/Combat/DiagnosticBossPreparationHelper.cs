using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

// Merchant planning may use public progression milestones and previously observed combat only.
// No actual boss roll, damage type, element, HP, skill set or phase stats are supplied to shopping.
public sealed record EncounterPreparationContext(int ExpectedFloor, bool PreparingForBoss,
    HealthSupplyPlanningContext? Health, int? EstimatedBasicAttacksRequired, string WearSource);

// Historical snapshot of actual boss-entry state; never fed back to the current merchant visit.
public sealed record BossReadinessObservation(CombatPolicy Policy, EncounterPreparationContext? MerchantPlanning,
    EquipmentReadinessSnapshot Equipment, RepairSupplySnapshot Repair, HealthPreparationSnapshot Health,
    DiagnosticThreatAssessmentHelper.ThreatAssessment Threat, int PlayerHealth, int MaximumHealth,
    int CurrentConsumableRestoration, int CurrentReadySkillRestoration,
    int ReferenceConsumableRestoration, int ReferenceReadySkillRestoration)
{
    public int BestCurrentRestoration => Math.Max(CurrentConsumableRestoration, CurrentReadySkillRestoration);
    public int BestReferenceRestoration => Math.Max(ReferenceConsumableRestoration, ReferenceReadySkillRestoration);
    public decimal RequiredCurrentRestoration => Math.Max(0M, Math.Floor(Threat.IncomingDamage) + 1M - PlayerHealth);
    public decimal CurrentRestorationShortfall => Math.Max(0M, RequiredCurrentRestoration - BestCurrentRestoration);
    public decimal ReferenceRestorationShortfall => Math.Max(0M, Health.RequiredRestoration - BestReferenceRestoration);
    public bool CanSurviveAtFullHealth => Threat.IncomingDamage < MaximumHealth;
    public bool CanSurviveCurrentThreatWithBestHeal => PlayerHealth > 0 && Math.Min((decimal)MaximumHealth, (decimal)PlayerHealth + BestCurrentRestoration) > Threat.IncomingDamage;
    public bool CoversReferenceThreatWithBestHeal => CanSurviveAtFullHealth && ReferenceRestorationShortfall == 0M;
}

public static class DiagnosticBossPreparationHelper
{
    // Provisional diagnostic-only planning anchors. These are not calibrated damage quantiles.
    public const decimal ReferenceHealthRatio = 0.25M;
    public const decimal BossPlanningBurstRatio = 0.50M;

    public static bool IsScheduledBossFloor(AdventureMode mode, int level) =>
        mode == AdventureMode.Campaign && (level is 10 or 15 or 20);

    public static int GetReferenceHealth(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Math.Max(1, (int)Math.Ceiling(player.MaxHealth * ReferenceHealthRatio));
    }

    public static EncounterPreparationContext CreatePlanningContext(Player player, AdventureMode mode, int expectedFloor,
        long? observedRoundHealthLoss, int? observedBasicAttacks, string observationSource)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedFloor);
        if (observedRoundHealthLoss is < 0) throw new ArgumentOutOfRangeException(nameof(observedRoundHealthLoss));
        if (observedBasicAttacks is < 0) throw new ArgumentOutOfRangeException(nameof(observedBasicAttacks));
        if (string.IsNullOrWhiteSpace(observationSource)) throw new ArgumentException("Preparation observation source is required.", nameof(observationSource));
        var boss = IsScheduledBossFloor(mode, expectedFloor);
        var burst = Math.Max((decimal)(observedRoundHealthLoss ?? 0), boss ? player.MaxHealth * BossPlanningBurstRatio : 0M);
        var health = boss || observedRoundHealthLoss.HasValue
            ? new HealthSupplyPlanningContext(burst, GetReferenceHealth(player),
                boss ? $"Public boss milestone; provisional {BossPlanningBurstRatio:P0} max-HP floor; {observationSource}" : observationSource)
            : null;
        return new EncounterPreparationContext(expectedFloor, boss, health, observedBasicAttacks,
            observedBasicAttacks.HasValue ? observationSource : "Fallback durability planning threshold (no observations)");
    }

    public readonly record struct HealingCounterSnapshot(
        int HealthUses,
        long HealthRestoredByConsumables,
        decimal HealthPowerWasted,
        decimal HealthPowerPreventedByEffects,
        decimal HealthPowerLostToOverhealing,
        decimal HealthPowerRequested,
        decimal HealthRoundingAdjustment);

    public static BossPreparationSnapshot Capture(Player player, BossMonster boss, CombatSkillHelper skillHelper,
        CombatPolicy policy = CombatPolicy.Skills, AdaptiveProgressionOptions? options = null,
        EncounterPreparationContext? merchantPlanning = null, IReadOnlyList<Monster>? encounterMonsters = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(skillHelper);

        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        options ??= new AdaptiveProgressionOptions();
        options.Validate();
        var bossThreat = DiagnosticThreatAssessmentHelper.Assess(player, [boss]);
        var living = encounterMonsters?.Where(m => m.CurrentHealth > 0).ToArray() ?? new Monster[] { boss };
        var encounterThreat = living.Length == 1 && ReferenceEquals(living[0], boss)
            ? bossThreat : DiagnosticThreatAssessmentHelper.Assess(player, living);

        return new BossPreparationSnapshot(
            CapturePlayer(player),
            CaptureWeapon(player),
            CaptureArmor(player),
            GetHealthSupplySnapshot(player),
            CaptureSkills(player, skillHelper),
            CaptureBoss(boss),
            CaptureThreat(player, bossThreat))
        {
            ContextualReadiness = CaptureReadiness(player, skillHelper, policy, options, merchantPlanning, encounterThreat)
        };
    }

    public static HealingCounterSnapshot CaptureHealingCounters(CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        return new HealingCounterSnapshot(
            stats.HealthUses,
            stats.HealthRestoredByConsumables,
            stats.HealthPowerWasted,
            stats.HealthPowerPreventedByEffects,
            stats.HealthPowerLostToOverhealing,
            stats.HealthPowerRequested,
            stats.HealthRoundingAdjustment);
    }

    public static BossPreparationResult Complete(BossPreparationSnapshot entry, Player player, BossMonster boss,
        EncounterOutcome outcome, HealingCounterSnapshot startingCounters, CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(stats);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        if (outcome == EncounterOutcome.WeaponlessStall &&
            (player.CurrentHealth <= 0 || GetEquippedWeapon(player) != null))
            throw new InvalidOperationException("Weaponless boss termination requires a surviving player and no usable weapon.");

        var endingCounters = CaptureHealingCounters(stats);

        var result = new BossPreparationResult(
            entry,
            outcome,
            GetHealthSupplySnapshot(player),
            Math.Max(0, player.CurrentHealth),
            Math.Max(0, boss.CurrentHealth),
            checked(endingCounters.HealthUses - startingCounters.HealthUses),
            checked(endingCounters.HealthRestoredByConsumables - startingCounters.HealthRestoredByConsumables),
            endingCounters.HealthPowerWasted - startingCounters.HealthPowerWasted,
            endingCounters.HealthPowerPreventedByEffects - startingCounters.HealthPowerPreventedByEffects,
            endingCounters.HealthPowerLostToOverhealing - startingCounters.HealthPowerLostToOverhealing,
            endingCounters.HealthPowerRequested - startingCounters.HealthPowerRequested,
            endingCounters.HealthRoundingAdjustment - startingCounters.HealthRoundingAdjustment);

        result.Validate();

        return result;
    }

    private static PlayerPreparationSnapshot CapturePlayer(Player player)
    {
        return new PlayerPreparationSnapshot(
            player.Archetype.Name,
            player.Level,
            player.CurrentHealth,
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

    private static BossCombatSnapshot CaptureBoss(BossMonster boss)
    {
        return new BossCombatSnapshot(
            boss.Name,
            boss.Level,
            boss.CurrentPhase,
            boss.CurrentHealth,
            boss.MaxHealth,
            boss.AttackPower,
            boss.DefensePower,
            boss.Resistance,
            boss.GetStat(StatType.Speed),
            boss.DamageType,
            boss.AttackElement,
            boss.ElementalPower ?? 0,
            boss.Vulnerability,
            boss.Resilience);
    }

    private static BossReadinessObservation CaptureReadiness(Player player, CombatSkillHelper skillHelper,
        CombatPolicy policy, AdaptiveProgressionOptions options, EncounterPreparationContext? merchantPlanning,
        DiagnosticThreatAssessmentHelper.ThreatAssessment threat)
    {
        // The actual encounter full-round strongest-hit preview is observational, not an
        // initiative-aware guarantee. Current effects are included only in this entry observation.
        var reference = new HealthSupplyPlanningContext(threat.IncomingDamage, GetReferenceHealth(player),
            "Actual boss encounter entry full-round preview (observational)", ApplyCurrentHealingReduction: true);
        var health = DiagnosticHealthSupplyHelper.GetHealthPreparationSnapshot(player, reference);
        var budget = policy == CombatPolicy.Skills ? merchantPlanning?.EstimatedBasicAttacksRequired : threat.BasicOnlyAttackBudget ?? merchantPlanning?.EstimatedBasicAttacksRequired;
        var equipment = GetEquipmentReadiness(player, policy, options, budget);
        var repair = DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(player, options.RepairThreshold);
        var reduction = player.ActiveEffectManager.GetHealingReduction();

        var currentPotion = policy == CombatPolicy.BasicOnly ? 0 : GetHealthSupplies(player)
            .Select(c => HealingCalculator.CalculateHealing(c.Power, reduction, player.CurrentHealth, player.MaxHealth).Restored).DefaultIfEmpty(0).Max();
        var referencePotion = policy == CombatPolicy.BasicOnly ? 0 : health.HighestRestorationAtReferenceHealth;
        var readyHealing = policy == CombatPolicy.Skills ? skillHelper.GetAvailableSkills(player).UsableSkills.OfType<SupportSkill>()
            .Where(k => k is { StatAffected: StatType.Health, TargetType: TargetType.Self, SupportEffect: SupportEffectType.Boost })
            .Select(k => k.CalculateSupportPower(player, player)).ToArray() : Array.Empty<decimal>();
        var currentSkill = readyHealing.Select(power => HealingCalculator.CalculateHealing(power, reduction, player.CurrentHealth, player.MaxHealth).Restored).DefaultIfEmpty(0).Max();
        var referenceSkill = readyHealing.Select(power => HealingCalculator.CalculateHealing(power, reduction, reference.ReferenceHealth, player.MaxHealth).Restored).DefaultIfEmpty(0).Max();
        return new BossReadinessObservation(policy, merchantPlanning, equipment, repair, health, threat,
            player.CurrentHealth, player.MaxHealth, currentPotion, currentSkill, referencePotion, referenceSkill);
    }

    private static ThreatPreparationSnapshot CaptureThreat(Player player, DiagnosticThreatAssessmentHelper.ThreatAssessment assessment) =>
        new(assessment.IncomingDamage, assessment.DesiredHealth, assessment.IsDangerous(player));
}
