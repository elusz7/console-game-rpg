using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class MatchStats
{
    public readonly Metric Out = new(),
        OutStandard = new(),
        OutElement = new(),
        OutRawElement = new(),
        OutExpected = new(),
        InElement = new(),
        InRawElement = new(),
        InMitigatedElement = new(),
        Prevented = new(),
        InElementRoundingAdjustment = new();

    public readonly Metric KillHits = new(),
        KillTries = new(),
        NoRuneKillHits = new(),
        HitsSaved = new(),
        RuneShare = new();

    public readonly Metric PlayerSkill = new(),
        PlayerUltimate = new(),
        SkillRatio = new(),
        UltRatio = new(),
        SkillHits = new();

    public readonly Metric PlayerHeal = new(),
        HealPercent = new(),
        HealToHit = new(),
        MonsterHeal = new(),
        MonsterHealPercent = new();

    public readonly Metric MonsterSkillRatio = new(), MonsterUltRatio = new(), MonsterSignatureRatio = new();
    public readonly Metric InMartial = new(), InMagical = new(), InHybrid = new();

    public readonly Metric TargetHP = new(),
        TargetAttack = new(),
        TargetDefense = new(),
        TargetResistance = new(),
        TargetSpeed = new(),
        TargetDodge = new();

    public readonly Survival Basic = new(),
        StrategyBasic = new(),
        Regular = new(),
        Ultimate = new(),
        Signature = new();

    // Initiative
    public int First, Tied;

    // Damage effectiveness
    public int Minimum, MinimumStandard, ZeroDamage;
    public int OneHitKills, NoRuneOneHitKills;

    // Skill effectiveness
    public int BetterSkill, BetterUltimate, BetterMonsterSkill;
    public int SkillOneHitKills, UltimateOneHitKills;

    // Rune interactions
    public int Neutral, Vulnerable, Resilient;

    public int Count => Out.Count;
    public decimal PlayerFirstProbability => Count == 0 ? 0M : ((decimal)First + Tied) / Count;

    public void Add(Player p, Monster m, bool supplemental = false)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(m);

        var weapon = GetEquippedWeapon(p)
                     ?? throw new InvalidOperationException(
                         "Combat stat progression requires a usable equipped weapon.");

        var outgoing = PreviewBasicAttack(p, m);
        var incoming = PreviewBasicAttack(m, p);
        var monsterDodge = MonsterDodge(m);

        Out.Add(outgoing.Total);
        OutStandard.Add(outgoing.Standard);
        OutElement.Add(outgoing.Elemental);
        OutRawElement.Add(outgoing.RawElemental);
        OutExpected.Add(EstimateExpectedDamage(outgoing, monsterDodge));

        InElement.Add(incoming.Elemental);
        InRawElement.Add(incoming.RawElemental);
        InMitigatedElement.Add(incoming.MitigatedElementalDamage);
        Prevented.Add(incoming.ElementalDamagePrevented);
        InElementRoundingAdjustment.Add(incoming.ElementalRoundingAdjustment);

        TargetHP.Add(m.MaxHealth);
        TargetAttack.Add(m.GetStat(StatType.Attack));
        TargetDefense.Add(m.GetStat(StatType.Defense));
        TargetResistance.Add(m.GetStat(StatType.Resistance));
        TargetSpeed.Add(m.GetStat(StatType.Speed));
        TargetDodge.Add(100M * monsterDodge);

        Basic.Add(p, incoming.Total);

        if (!supplemental)
            StrategyBasic.Add(p, PreviewBasicAttack(m, p, OpeningMultiplier(m)).Total);

        switch (m.DamageType)
        {
            case DamageType.Martial:
                InMartial.Add(incoming.Total);
                break;

            case DamageType.Magical:
                InMagical.Add(incoming.Total);
                break;

            case DamageType.Hybrid:
                InHybrid.Add(incoming.Total);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(m.DamageType));
        }

        if (outgoing.Total == 0M) ZeroDamage++;
        if (outgoing.Total <= 1M) Minimum++;
        if (outgoing.Standard <= 1M) MinimumStandard++;

        if (outgoing.Total >= m.MaxHealth) OneHitKills++;
        if (outgoing.Standard >= m.MaxHealth) NoRuneOneHitKills++;

        if (outgoing.Total > 0M)
        {
            var hits = Math.Ceiling(m.MaxHealth / outgoing.Total);

            KillHits.Add(hits);
            KillTries.Add(hits / (1M - monsterDodge));
            RuneShare.Add(100.0M * outgoing.Elemental / outgoing.Total);

            if (outgoing.Standard > 0M)
            {
                var noRune = Math.Ceiling((decimal)m.MaxHealth / outgoing.Standard);

                NoRuneKillHits.Add(noRune);
                HitsSaved.Add(noRune - hits);
            }
        }

        if (weapon.EquippedRune is { } rune)
        {
            var element = rune.InventoryRune.Rune.Element;

            if (m.Resilience == element) Resilient++;
            else if (m.Vulnerability == element) Vulnerable++;
            else Neutral++;
        }

        var speed = p.GetStat(StatType.Speed);
        var monsterSpeed = m.GetStat(StatType.Speed);

        if (speed > monsterSpeed) First++;
        else if (speed == monsterSpeed) Tied++;

        var playerSkills = PlayerSkills(p);
        var regular = playerSkills.Where(IsRegular).Select(s => PreviewSkillDamage(p, s, m).Total).ToList();
        var ult = playerSkills.OfType<UltimateSkill>().Select(s => PreviewSkillDamage(p, s, m).Total).ToList();

        if (regular.Count > 0)
        {
            var best = regular.Max();

            PlayerSkill.Add(best);

            if (best > outgoing.Total) BetterSkill++;
            if (best >= m.MaxHealth) SkillOneHitKills++;
            if (outgoing.Total > 0M) SkillRatio.Add(best / outgoing.Total);
            if (best > 0M) SkillHits.Add(Math.Ceiling(m.MaxHealth / best));
        }

        if (ult.Count > 0)
        {
            var best = ult.Max();

            PlayerUltimate.Add(best);

            if (best > outgoing.Total) BetterUltimate++;
            if (best >= m.MaxHealth) UltimateOneHitKills++;
            if (outgoing.Total > 0M) UltRatio.Add(best / outgoing.Total);
        }

        var monsterSkills = MonsterSkills(m);

        AddIncomingSkills(p, m, monsterSkills.Where(IsRegular), Regular, MonsterSkillRatio, incoming.Total, true);
        AddIncomingSkills(p, m, monsterSkills.OfType<UltimateSkill>(), Ultimate, MonsterUltRatio, incoming.Total,
            false);
        AddIncomingSkills(p, m, monsterSkills.OfType<BossSkill>(), Signature, MonsterSignatureRatio, incoming.Total,
            false);

        var heals = p.Archetype.Skills.OfType<SupportSkill>()
            .Where(s => Eligible(p, s) && IsAffordable(p, s, maximumResource: true) && SelfHeal(s))
            .ToList();

        if (heals.Count > 0)
        {
            var heal = heals.Max(s => Healing(p.MaxHealth, s));

            PlayerHeal.Add(heal);
            HealPercent.Add(100.0M * heal / p.MaxHealth);

            if (incoming.Total > 0)
                HealToHit.Add(heal / incoming.Total);
        }

        var monsterHeals = m.Skills.OfType<SupportSkill>()
            .Where(s => Eligible(m, s) && SelfHeal(s))
            .ToList();

        if (monsterHeals.Count > 0)
        {
            var heal = monsterHeals.Max(s => Healing(m.MaxHealth, s));

            MonsterHeal.Add(heal);
            MonsterHealPercent.Add(100.0M * heal / m.MaxHealth);
        }
    }

    private void AddIncomingSkills(Player p, Monster m, IEnumerable<DamageSkill> skills, Survival survival,
        Metric ratio, decimal basic, bool regular)
    {
        var damage = skills.Select(s => PreviewSkillDamage(m, s, p).Total).ToList();

        if (damage.Count == 0) return;

        var best = damage.Max();

        survival.Add(p, best);

        if (basic > 0)
            ratio.Add(best / basic);

        if (regular && best > basic)
            BetterMonsterSkill++;
    }

    private static decimal OpeningMultiplier(Monster m) => m.BehaviorType switch
    {
        MonsterBehaviorType.Cautious or MonsterBehaviorType.Defensive or MonsterBehaviorType.Guardian => 0.8M,
        MonsterBehaviorType.Offensive => 1.2M, MonsterBehaviorType.Cunning => 1.1M,
        MonsterBehaviorType.Assassin => 1.15M,
        MonsterBehaviorType.Disruptor => 0.9M, _ => 1.0M
    };

    public void Merge(MatchStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        // Outgoing and incoming damage
        Out.Merge(other.Out);
        OutStandard.Merge(other.OutStandard);
        OutElement.Merge(other.OutElement);
        OutRawElement.Merge(other.OutRawElement);
        OutExpected.Merge(other.OutExpected);

        InElement.Merge(other.InElement);
        InRawElement.Merge(other.InRawElement);
        InMitigatedElement.Merge(other.InMitigatedElement);
        Prevented.Merge(other.Prevented);
        InElementRoundingAdjustment.Merge(other.InElementRoundingAdjustment);

        // Kill potential and rune effectiveness
        KillHits.Merge(other.KillHits);
        KillTries.Merge(other.KillTries);
        NoRuneKillHits.Merge(other.NoRuneKillHits);
        HitsSaved.Merge(other.HitsSaved);
        RuneShare.Merge(other.RuneShare);

        // Player damage skills
        PlayerSkill.Merge(other.PlayerSkill);
        PlayerUltimate.Merge(other.PlayerUltimate);
        SkillRatio.Merge(other.SkillRatio);
        UltRatio.Merge(other.UltRatio);
        SkillHits.Merge(other.SkillHits);

        // Healing
        PlayerHeal.Merge(other.PlayerHeal);
        HealPercent.Merge(other.HealPercent);
        HealToHit.Merge(other.HealToHit);
        MonsterHeal.Merge(other.MonsterHeal);
        MonsterHealPercent.Merge(other.MonsterHealPercent);

        // Monster damage skills
        MonsterSkillRatio.Merge(other.MonsterSkillRatio);
        MonsterUltRatio.Merge(other.MonsterUltRatio);
        MonsterSignatureRatio.Merge(other.MonsterSignatureRatio);

        // Incoming damage by type
        InMartial.Merge(other.InMartial);
        InMagical.Merge(other.InMagical);
        InHybrid.Merge(other.InHybrid);

        // Target statistics
        TargetHP.Merge(other.TargetHP);
        TargetAttack.Merge(other.TargetAttack);
        TargetDefense.Merge(other.TargetDefense);
        TargetResistance.Merge(other.TargetResistance);
        TargetSpeed.Merge(other.TargetSpeed);
        TargetDodge.Merge(other.TargetDodge);

        // Survivability
        Basic.Merge(other.Basic);
        StrategyBasic.Merge(other.StrategyBasic);
        Regular.Merge(other.Regular);
        Ultimate.Merge(other.Ultimate);
        Signature.Merge(other.Signature);

        // Initiative
        First = checked(First + other.First);
        Tied = checked(Tied + other.Tied);

        // Damage effectiveness
        Minimum = checked(Minimum + other.Minimum);
        MinimumStandard = checked(MinimumStandard + other.MinimumStandard);
        ZeroDamage = checked(ZeroDamage + other.ZeroDamage);
        OneHitKills = checked(OneHitKills + other.OneHitKills);
        NoRuneOneHitKills = checked(NoRuneOneHitKills + other.NoRuneOneHitKills);

        // Skill effectiveness
        BetterSkill = checked(BetterSkill + other.BetterSkill);
        BetterUltimate = checked(BetterUltimate + other.BetterUltimate);
        BetterMonsterSkill = checked(BetterMonsterSkill + other.BetterMonsterSkill);
        SkillOneHitKills = checked(SkillOneHitKills + other.SkillOneHitKills);
        UltimateOneHitKills = checked(UltimateOneHitKills + other.UltimateOneHitKills);

        // Rune elemental interactions
        Neutral = checked(Neutral + other.Neutral);
        Vulnerable = checked(Vulnerable + other.Vulnerable);
        Resilient = checked(Resilient + other.Resilient);
    }

    private const decimal ValidationTolerance = 0.000001M;

    public void Validate()
    {
        var count = Count;

        ValidateObservationCounts(count);
        ValidateDamage(count);
        ValidateInitiative(count);
        ValidateKillPotential(count);
        ValidateSkillEffectiveness();
        ValidateHealing();
        ValidateRuneInteractions(count);
        ValidateSurvival(count);

        if (count == 0)
            return;

        ValidateRanges();
    }

    private void ValidateObservationCounts(int count)
    {
        Metric[] required =
        [
            OutStandard, OutElement, OutRawElement, OutExpected,
            InElement, InRawElement, InMitigatedElement,
            Prevented, InElementRoundingAdjustment,
            TargetHP, TargetAttack, TargetDefense,
            TargetResistance, TargetSpeed, TargetDodge
        ];

        if (required.Any(m => m.Count != count))
            throw new InvalidOperationException("Required matchup observations do not reconcile.");

        Metric[] conditional =
        [
            KillHits, KillTries, NoRuneKillHits, HitsSaved, RuneShare,
            PlayerSkill, PlayerUltimate, SkillRatio, UltRatio, SkillHits,
            PlayerHeal, HealPercent, HealToHit, MonsterHeal, MonsterHealPercent,
            MonsterSkillRatio, MonsterUltRatio, MonsterSignatureRatio,
            InMartial, InMagical, InHybrid
        ];

        if (conditional.Any(m => m.Count > count))
            throw new InvalidOperationException("Conditional observations exceed matchup samples.");
    }

    private void ValidateDamage(int count)
    {
        // Outgoing damage reconciliation.
        if (Math.Abs(Out.Sum - OutStandard.Sum - OutElement.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Outgoing damage components do not reconcile.");

        if (OutExpected.Sum > Out.Sum + ValidationTolerance)
            throw new InvalidOperationException("Expected outgoing damage exceeds landed damage.");

        if (OutExpected.Sum < Out.Sum * (1M - Survival.MaximumDodgeChance) - ValidationTolerance)
            throw new InvalidOperationException("Expected outgoing damage violates maximum dodge probability.");

        // Incoming elemental mitigation reconciliation.
        if (InMitigatedElement.Sum > InRawElement.Sum + ValidationTolerance)
            throw new InvalidOperationException("Mitigated elemental damage exceeds raw damage.");

        if (Math.Abs(InRawElement.Sum - Prevented.Sum - InMitigatedElement.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Prevented elemental damage does not reconcile.");

        // Incoming elemental rounding reconciliation.
        if (Math.Abs(InMitigatedElement.Sum + InElementRoundingAdjustment.Sum - InElement.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Elemental damage rounding does not reconcile.");
        
        if (InElementRoundingAdjustment.Count > 0 &&
            (InElementRoundingAdjustment.Minimum < -0.5M - ValidationTolerance ||
             InElementRoundingAdjustment.Maximum > 0.5M + ValidationTolerance))
        {
            throw new InvalidOperationException("Elemental damage rounding exceeds the permitted adjustment.");
        }

        // Incoming damage classification.
        if ((long)InMartial.Count + InMagical.Count + InHybrid.Count != count)
            throw new InvalidOperationException("Incoming damage type observations do not reconcile.");

        if (Math.Abs(Basic.Damage.Sum - InMartial.Sum - InMagical.Sum - InHybrid.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Incoming damage type totals do not reconcile.");

        // Minimum and zero damage observations.
        if (Minimum < 0 || MinimumStandard < 0 || ZeroDamage < 0)
            throw new InvalidOperationException("Negative damage effectiveness counters.");

        if (Minimum > count || MinimumStandard > count ||
            ZeroDamage > Minimum || Minimum > MinimumStandard)
        {
            throw new InvalidOperationException("Minimum damage observations do not reconcile.");
        }
    }

    private void ValidateInitiative(int count)
    {
        if (First < 0 || Tied < 0 || (long)First + Tied > count)
            throw new InvalidOperationException("Invalid initiative observations.");
    }

    private void ValidateKillPotential(int count)
{
    if (KillHits.Count + (long)ZeroDamage != count)
        throw new InvalidOperationException("Kill potential observations do not reconcile.");

    if (KillTries.Count != KillHits.Count || RuneShare.Count != KillHits.Count)
        throw new InvalidOperationException("Kill attempt or rune share observations do not reconcile.");

    if (NoRuneKillHits.Count != HitsSaved.Count || NoRuneKillHits.Count > KillHits.Count)
        throw new InvalidOperationException("Rune kill potential observations do not reconcile.");

    if (KillTries.Sum + ValidationTolerance < KillHits.Sum)
        throw new InvalidOperationException("Expected kill attempts cannot be fewer than landed hits.");

    if (OneHitKills < 0 || OneHitKills > KillHits.Count)
        throw new InvalidOperationException("Invalid outgoing one-hit kill observations.");

    if (NoRuneOneHitKills < 0 || NoRuneOneHitKills > NoRuneKillHits.Count)
        throw new InvalidOperationException("Invalid unruned one-hit kill observations.");

    if (NoRuneOneHitKills > OneHitKills)
        throw new InvalidOperationException("Weapon rune damage reduced one-hit kill potential.");

    if (KillHits.Count > 0 && KillHits.Maximum == 1M && OneHitKills != KillHits.Count)
        throw new InvalidOperationException("Outgoing one-hit kill counts do not reconcile with kill hit requirements.");

    if (KillHits.Count > 0 && KillHits.Minimum > 1M && OneHitKills != 0)
        throw new InvalidOperationException("Outgoing one-hit kills contradict minimum kill hit requirements.");

    if (NoRuneKillHits.Count > 0 && NoRuneKillHits.Maximum == 1M && NoRuneOneHitKills != NoRuneKillHits.Count)
        throw new InvalidOperationException("Unruned one-hit kill counts do not reconcile with kill hit requirements.");

    if (NoRuneKillHits.Count > 0 && NoRuneKillHits.Minimum > 1M && NoRuneOneHitKills != 0)
        throw new InvalidOperationException("Unruned one-hit kills contradict minimum kill hit requirements.");
}

    private void ValidateSkillEffectiveness()
    {
        if (BetterSkill < 0 || BetterSkill > PlayerSkill.Count)
            throw new InvalidOperationException("Invalid better-skill observations.");

        if (BetterUltimate < 0 || BetterUltimate > PlayerUltimate.Count)
            throw new InvalidOperationException("Invalid better-ultimate observations.");

        if (SkillOneHitKills < 0 || SkillOneHitKills > SkillHits.Count)
            throw new InvalidOperationException("Invalid regular skill one-hit kill observations.");

        if (UltimateOneHitKills < 0 || UltimateOneHitKills > PlayerUltimate.Count)
            throw new InvalidOperationException("Invalid ultimate one-hit kill observations.");

        if (SkillRatio.Count > PlayerSkill.Count || SkillHits.Count > PlayerSkill.Count)
            throw new InvalidOperationException("Player skill effectiveness observations do not reconcile.");

        if (UltRatio.Count > PlayerUltimate.Count)
            throw new InvalidOperationException("Player ultimate observations do not reconcile.");

        if (SkillHits.Count > 0 && SkillHits.Maximum == 1M && SkillOneHitKills != SkillHits.Count)
            throw new InvalidOperationException("Regular skill one-hit kills do not reconcile with kill hit requirements.");

        if (SkillHits.Count > 0 && SkillHits.Minimum > 1M && SkillOneHitKills != 0)
            throw new InvalidOperationException("Regular skill one-hit kills contradict minimum kill hit requirements.");

        if (BetterMonsterSkill < 0 || BetterMonsterSkill > Regular.Count)
            throw new InvalidOperationException("Invalid better-monster-skill observations.");

        if (MonsterSkillRatio.Count > Regular.Count ||
            MonsterUltRatio.Count > Ultimate.Count ||
            MonsterSignatureRatio.Count > Signature.Count)
        {
            throw new InvalidOperationException("Monster skill effectiveness observations do not reconcile.");
        }
    }

    private void ValidateHealing()
    {
        if (PlayerHeal.Count != HealPercent.Count || HealToHit.Count > PlayerHeal.Count)
            throw new InvalidOperationException("Player healing observations do not reconcile.");

        if (MonsterHeal.Count != MonsterHealPercent.Count)
            throw new InvalidOperationException("Monster healing observations do not reconcile.");
    }

    private void ValidateRuneInteractions(int count)
    {
        if (Neutral < 0 || Vulnerable < 0 || Resilient < 0 ||
            (long)Neutral + Vulnerable + Resilient > count)
        {
            throw new InvalidOperationException("Invalid rune interaction observations.");
        }
    }

    private void ValidateSurvival(int count)
    {
        if (Basic.Count != count)
            throw new InvalidOperationException("Basic survival observations do not reconcile.");

        Basic.Validate(count);
        StrategyBasic.Validate(count);
        Regular.Validate(count);
        Ultimate.Validate(count);
        Signature.Validate(count);
    }

    private void ValidateRanges()
    {
        if (TargetHP.Minimum <= 0M)
            throw new InvalidOperationException("Invalid target maximum health.");

        if (TargetDodge.Minimum < 0M || TargetDodge.Maximum > 33M)
            throw new InvalidOperationException("Invalid target dodge percentage.");

        Metric[] nonnegativeMetrics =
        [
            Out, OutStandard, OutElement, OutRawElement, OutExpected,
            InElement, InRawElement, InMitigatedElement, Prevented,
            TargetAttack, TargetDefense, TargetResistance, TargetSpeed,
            PlayerSkill, PlayerUltimate, SkillRatio, UltRatio,
            PlayerHeal, HealPercent, HealToHit,
            MonsterHeal, MonsterHealPercent,
            MonsterSkillRatio, MonsterUltRatio, MonsterSignatureRatio,
            InMartial, InMagical, InHybrid
        ];

        if (nonnegativeMetrics.Any(m => m.Count > 0 && m.Minimum < 0M))
            throw new InvalidOperationException("Negative matchup measurements recorded.");

        if (KillHits.Count > 0 && KillHits.Minimum < 1M)
            throw new InvalidOperationException("Invalid kill hit requirements.");

        if (KillTries.Count > 0 && KillTries.Minimum < 1M)
            throw new InvalidOperationException("Invalid kill attempt requirements.");

        if (HitsSaved.Count > 0 && HitsSaved.Minimum < 0M)
            throw new InvalidOperationException("Rune damage increased kill hit requirements.");

        if (RuneShare.Count > 0 && (RuneShare.Minimum < 0M || RuneShare.Maximum > 100M))
            throw new InvalidOperationException("Invalid rune damage contribution.");

        if (HealPercent.Count > 0 && (HealPercent.Minimum < 0M || HealPercent.Maximum > 100M))
            throw new InvalidOperationException("Invalid player healing percentage.");

        if (MonsterHealPercent.Count > 0 && (MonsterHealPercent.Minimum < 0M || MonsterHealPercent.Maximum > 100M))
            throw new InvalidOperationException("Invalid monster healing percentage.");
    }
}