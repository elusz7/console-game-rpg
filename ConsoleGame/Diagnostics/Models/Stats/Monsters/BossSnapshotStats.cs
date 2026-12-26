using ConsoleGame.Diagnostics.Combat;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class BossSnapshotStats
{
    // Player health and resources
    public readonly Metric HP = new(), HPPct = new();
    public readonly Metric Resource = new(), ResourcePct = new();

    // Equipment
    public readonly Metric WeaponDurability = new(), ArmorDurability = new();

    // Supplies
    public readonly Metric HealthCharges = new(), RepairCharges = new(), ResourceCharges = new();

    // Active effects
    public readonly Metric PlayerEffects = new(), BossEffects = new();

    // Boss combat statistics
    public readonly Metric BossHP = new(), BossMaxHP = new();
    public readonly Metric BossAttack = new(), BossElemental = new();
    public readonly Metric BossDefense = new(), BossResistance = new();

    // Effective combat statistics
    public readonly Metric PlayerSpeed = new(), BossSpeed = new();
    public readonly Metric PlayerDodge = new(), BossDodge = new();

    // Strategy distribution
    public readonly Dictionary<MonsterBehaviorType, int> BossBehaviors = new();

    public int Count => HP.Count;

    public void Add(BossBattleSnapshot s)
    {
        ValidateSnapshot(s);

        HP.Add(s.PlayerHP);
        HPPct.Add(100M * s.PlayerHP / s.PlayerMaxHP);

        Resource.Add(s.Resource);

        if (s.MaxResource > 0)
            ResourcePct.Add(100M * s.Resource / s.MaxResource);

        WeaponDurability.Add(s.WeaponDurability);
        ArmorDurability.Add(s.ArmorDurability);

        HealthCharges.Add(s.HealthCharges);
        RepairCharges.Add(s.RepairCharges);
        ResourceCharges.Add(s.ResourceCharges);

        PlayerEffects.Add(s.PlayerEffects);
        BossEffects.Add(s.BossEffects);

        BossHP.Add(s.BossHP);
        BossMaxHP.Add(s.BossMaxHP);

        BossAttack.Add(s.BossAttack);
        BossElemental.Add(s.BossElementalPower);
        BossDefense.Add(s.BossDefense);
        BossResistance.Add(s.BossResistance);

        PlayerSpeed.Add(s.PlayerSpeed);
        BossSpeed.Add(s.BossSpeed);

        PlayerDodge.Add(100M * s.PlayerDodgeChance);
        BossDodge.Add(100M * s.BossDodgeChance);

        Increment(BossBehaviors, s.BossBehavior);
    }

    private static void ValidateSnapshot(BossBattleSnapshot s)
    {
        if (s.PlayerMaxHP <= 0 || s.PlayerHP < 0 || s.PlayerHP > s.PlayerMaxHP ||
            s.BossMaxHP <= 0 || s.BossHP < 0 || s.BossHP > s.BossMaxHP)
        {
            throw new InvalidOperationException("Invalid boss battle snapshot health.");
        }

        if (s.MaxResource < 0 || s.Resource < 0 || s.Resource > s.MaxResource)
            throw new InvalidOperationException("Invalid boss battle snapshot resources.");

        if (s.WeaponDurability < 0 || s.ArmorDurability < 0)
            throw new InvalidOperationException("Invalid boss battle snapshot durability.");

        if (s.HealthCharges < 0 || s.RepairCharges < 0 || s.ResourceCharges < 0)
            throw new InvalidOperationException("Invalid boss battle snapshot supplies.");

        if (s.PlayerEffects < 0 || s.BossEffects < 0)
            throw new InvalidOperationException("Invalid boss battle snapshot effect counts.");

        if (s.BossAttack < 0M || s.BossElementalPower < 0 ||
            s.BossDefense < 0M || s.BossResistance < 0M ||
            s.PlayerSpeed < 0M || s.BossSpeed < 0M)
        {
            throw new InvalidOperationException("Invalid boss battle snapshot combat statistics.");
        }

        if (s.PlayerDodgeChance is < 0M or > 0.33M ||
            s.BossDodgeChance is < 0M or > 0.33M)
        {
            throw new InvalidOperationException("Invalid boss battle snapshot dodge probability.");
        }

        if (!Enum.IsDefined(s.BossBehavior))
            throw new InvalidOperationException("Invalid boss battle snapshot behavior.");
    }

    public void Merge(BossSnapshotStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge boss snapshot statistics into themselves.", nameof(other));

        HP.Merge(other.HP);
        HPPct.Merge(other.HPPct);

        Resource.Merge(other.Resource);
        ResourcePct.Merge(other.ResourcePct);

        WeaponDurability.Merge(other.WeaponDurability);
        ArmorDurability.Merge(other.ArmorDurability);

        HealthCharges.Merge(other.HealthCharges);
        RepairCharges.Merge(other.RepairCharges);
        ResourceCharges.Merge(other.ResourceCharges);

        PlayerEffects.Merge(other.PlayerEffects);
        BossEffects.Merge(other.BossEffects);

        BossHP.Merge(other.BossHP);
        BossMaxHP.Merge(other.BossMaxHP);

        BossAttack.Merge(other.BossAttack);
        BossElemental.Merge(other.BossElemental);
        BossDefense.Merge(other.BossDefense);
        BossResistance.Merge(other.BossResistance);

        PlayerSpeed.Merge(other.PlayerSpeed);
        BossSpeed.Merge(other.BossSpeed);

        PlayerDodge.Merge(other.PlayerDodge);
        BossDodge.Merge(other.BossDodge);

        foreach (var (behavior, count) in other.BossBehaviors)
            BossBehaviors[behavior] = checked(BossBehaviors.GetValueOrDefault(behavior) + count);
    }

    public void Validate(int expected)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);

        Metric[] required =
        [
            HP, HPPct, Resource,
            WeaponDurability, ArmorDurability,
            HealthCharges, RepairCharges, ResourceCharges,
            PlayerEffects, BossEffects,
            BossHP, BossMaxHP,
            BossAttack, BossElemental, BossDefense, BossResistance,
            PlayerSpeed, BossSpeed,
            PlayerDodge, BossDodge
        ];

        if (required.Any(m => m.Count != expected || (m.Count > 0 && m.Minimum < 0M)))
            throw new InvalidOperationException("Boss snapshot metrics do not reconcile.");

        // Resource percentages are only recorded for resource-bearing archetypes.
        if (ResourcePct.Count > expected ||
            (ResourcePct.Count > 0 && (ResourcePct.Minimum < 0M || ResourcePct.Maximum > 100M)))
        {
            throw new InvalidOperationException("Invalid boss snapshot resource percentages.");
        }

        if (expected > 0)
        {
            if (HPPct.Maximum > 100M)
                throw new InvalidOperationException("Boss snapshot player health percentage exceeds 100.");

            if (PlayerDodge.Maximum > 33M || BossDodge.Maximum > 33M)
                throw new InvalidOperationException("Boss snapshot dodge probability exceeds the production cap.");

            if (BossMaxHP.Minimum <= 0M)
                throw new InvalidOperationException("Invalid boss snapshot maximum health.");
        }

        if (BossHP.Sum > BossMaxHP.Sum)
            throw new InvalidOperationException("Boss snapshot health exceeds maximum health.");

        if (BossBehaviors.Values.Sum(count => (long)count) != expected ||
            BossBehaviors.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
        {
            throw new InvalidOperationException("Boss snapshot behavior distribution does not reconcile.");
        }
    }
}