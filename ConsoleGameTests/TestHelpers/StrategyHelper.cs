using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.TestHelpers;

public static class StrategyHelper
{
    public class DummyMonster : Monster
    {
        public DummyMonster(ElementType? attackElement = null, int elementalPower = 0)
        {
            AttackPower = 50M;
            CurrentHealth = 100;
            MaxHealth = 100;
            AttackElement = attackElement;
            ElementalPower = elementalPower;
            DamageType = DamageType.Martial;
            Level = 1;
        }

        public override bool MoreMartialDamageTaken() => TookMoreMartial;

        public bool TookMoreMartial { get; set; } = true;
    }

    public class DummyBossMonster : BossMonster
    {
        public DummyBossMonster(IMonsterSkillSelector skillSelector) : base(skillSelector)
        {
            AttackPower = 50M;
            CurrentHealth = 100;
            MaxHealth = 100;
            DamageType = DamageType.Martial;
            ThreatLevel = ThreatLevel.Boss;
            Level = 1;
        }
    }

    public class DummyPlayer : Player
    {
        public decimal DamageTaken { get; private set; }
        public decimal ElementalDamageTaken { get; private set; }

        public long FinalStandardDamageTaken { get; private set; }
        public long FinalElementalDamageTaken { get; private set; }

        public ElementType? ElementDealt { get; private set; }
        public int AttackCount { get; private set; }

        public decimal TotalRawDamageTaken => DamageTaken + ElementalDamageTaken;
        public long TotalFinalDamageTaken => FinalStandardDamageTaken + FinalElementalDamageTaken;

        public DummyPlayer()
        {
            CurrentHealth = 100;
            MaxHealth = 100;
            Level = 1;

            Archetype = new Archetype
            {
                Name = "Test Archetype",
                Description = "Default archetype for strategy testing.",
                ArchetypeType = ArchetypeType.Hybrid,
                HealthBase = 100,
                AttackBonus = 0M,
                MagicBonus = 0M,
                DefenseBonus = 0M,
                ResistanceBonus = 0M,
                Speed = 0M,
                ResourceName = "Test Resource"
            };
        }

        public override AttackResolutionResult TakeDamage(AttackDamage attack)
        {
            AttackCount++;

            DamageTaken += attack.StandardDamage;
            ElementalDamageTaken += attack.ElementalDamage;
            ElementDealt = attack.Element;

            var finalStandardDamage = DamageCalculator.RoundFinalDamage(attack.StandardDamage);
            var finalElementalDamage = DamageCalculator.RoundFinalDamage(attack.ElementalDamage);

            FinalStandardDamageTaken += finalStandardDamage;
            FinalElementalDamageTaken += finalElementalDamage;

            CurrentHealth -= finalStandardDamage + finalElementalDamage;

            return new AttackResolutionResult(attack.StandardDamage, finalStandardDamage, attack.DamageType, attack.ElementalDamage, finalElementalDamage, attack.Element, false, false)
            {
                TargetDied = CurrentHealth <= 0
            };
        }
    }

    public class DummyAttackSkill : MartialSkill
    {
        public bool Activated { get; private set; }
        public int ActivationCount { get; private set; }
        public ITargetable? LastCaster { get; private set; }
        public ITargetable? LastTarget { get; private set; }

        public DummyAttackSkill()
        {
            Power = 140;
            DamageType = DamageType.Martial;
            TargetType = TargetType.SingleEnemy;
            SkillCategory = SkillCategory.Basic;
            RequiredLevel = 1;
        }

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
        {
            Activated = true;
            ActivationCount++;

            LastCaster = caster;
            LastTarget = singleEnemy;

            var damage = CalculateDamagePower(caster);
            var attack = new AttackDamage(damage, DamageType, 0M, null);

            var result = singleEnemy?.TakeDamage(attack);

            return new SkillResolutionResult(this, result != null ? [result] : []);
        }
    }

    public class DummySupportSkill : SupportSkill
    {
        public bool Activated { get; private set; }
        public int ActivationCount { get; private set; }
        public ITargetable? LastCaster { get; private set; }
        public ITargetable? LastSingleTarget { get; private set; }

        public IReadOnlyList<ITargetable> LastMultipleTargets { get; private set; } = [];

        public DummySupportSkill()
        {
            Power = 25;
            Duration = 2;
            Cooldown = 5;
            RequiredLevel = 1;
            TargetType = TargetType.Self;
            SkillCategory = SkillCategory.Support;
            SupportEffect = SupportEffectType.Boost;
            StatAffected = StatType.Attack;
        }

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
        {
            Activated = true;
            ActivationCount++;

            LastCaster = caster;
            LastSingleTarget = singleEnemy;
            LastMultipleTargets = multipleEnemies?.ToList() ?? [];

            return new SkillResolutionResult(this, []);
        }
    }

    public class DummyUltimateSkill : UltimateSkill
    {
        public bool Activated { get; private set; }
        public int ActivationCount { get; private set; }
        public ITargetable? LastCaster { get; private set; }
        public ITargetable? LastTarget { get; private set; }

        public DummyUltimateSkill()
        {
            Power = 250;
            DamageType = DamageType.Martial;
            TargetType = TargetType.SingleEnemy;
            SkillCategory = SkillCategory.Ultimate;
            RequiredLevel = 1;
        }

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
        {
            Activated = true;
            ActivationCount++;

            LastCaster = caster;
            LastTarget = singleEnemy;

            var damage = CalculateDamagePower(caster);
            var attack = new AttackDamage(damage, DamageType, 0M, null);

            var result = singleEnemy?.TakeDamage(attack);

            return new SkillResolutionResult(this, result != null ? [result] : []);
        }
    }

    public class DummyBossSkill : BossSkill
    {
        public bool Activated { get; private set; }
        public int ActivationCount { get; private set; }
        public ITargetable? LastCaster { get; private set; }
        public ITargetable? LastTarget { get; private set; }

        public DummyBossSkill()
        {
            Power = 300;
            Phase = 1;
            DamageType = DamageType.Martial;
            TargetType = TargetType.SingleEnemy;
            SkillCategory = SkillCategory.Ultimate;
            RequiredLevel = 1;
        }

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
        {
            Activated = true;
            ActivationCount++;

            LastCaster = caster;
            LastTarget = singleEnemy;

            var damage = CalculateDamagePower(caster);
            var attack = new AttackDamage(damage, DamageType, 0M, null);

            var result = singleEnemy?.TakeDamage(attack);

            return new SkillResolutionResult(this, result != null ? [result] : []);
        }
    }

    public class DummyFallbackStrategy : IMonsterStrategy
    {
        public bool AttackExecuted { get; private set; }
        public int ExecutionCount { get; private set; }
        public MonsterCombatContext? LastContext { get; private set; }

        public AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
        {
            AttackExecuted = true;
            ExecutionCount++;
            LastContext = context;

            return new AttackResolutionResult(0M, 0, DamageType.Martial, 0M, 0, null, false, false);
        }
    }

    public class FakeSkillSelector(
        Skill? damageSkill = null,
        SupportSkill? debuffSkill = null,
        SupportSkill? healingSkill = null,
        SupportSkill? buffSkill = null,
        BossSkill? bossSkill = null,
        UltimateSkill? ultimateSkill = null,
        SupportSkillSelection? allyBuffSkill = null,
        SupportSkillSelection? allyHealingSkill = null,
        Skill? finishingDamageSkill = null,
        bool canBasicAttackDefeatTarget = false)
        : MonsterSkillSelector
    {
        public decimal? LastBasicAttackMultiplier { get; private set; }
        public decimal? LastDesiredHealingPower { get; private set; }
        public decimal? LastAllyHealingThreshold { get; private set; }

        public virtual Skill? DamageSkill { get; set; } = damageSkill;
        public virtual SupportSkill? DebuffSkill { get; set; } = debuffSkill;
        public virtual SupportSkill? HealingSkill { get; set; } = healingSkill;
        public virtual SupportSkill? BuffSkill { get; set; } = buffSkill;
        public virtual BossSkill? SignatureSkill { get; set; } = bossSkill;
        public virtual UltimateSkill? Ultimate { get; set; } = ultimateSkill;

        public virtual SupportSkillSelection? AllyBuffSkill { get; set; } = allyBuffSkill;
        public virtual SupportSkillSelection? AllyHealingSkill { get; set; } = allyHealingSkill;

        public virtual Skill? FinishingDamageSkill { get; set; } = finishingDamageSkill;
        public virtual bool BasicAttackCanDefeatTarget { get; set; } = canBasicAttackDefeatTarget;

        public override Skill? GetHighestDamageSkill(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M)
        {
            LastBasicAttackMultiplier = basicAttackMultiplier;

            return DamageSkill;
        }

        public override BossSkill? GetStrongestBossSkill(IMonster monster, IPlayer target) => SignatureSkill;

        public override UltimateSkill? GetUltimateSkill(IMonster monster, IPlayer target) => Ultimate;

        public override SupportSkill? GetDebuffSkill(IMonster monster, IPlayer target, StatType? affectedStat = null)
        {
            if (DebuffSkill == null)
                return null;

            return affectedStat == null || DebuffSkill.StatAffected == affectedStat
                ? DebuffSkill
                : null;
        }

        public override SupportSkill? GetHealingSkill(IMonster monster, decimal desiredHealingPower)
        {
            LastDesiredHealingPower = desiredHealingPower;

            return HealingSkill;
        }

        public override SupportSkill? GetBuffSkill(IMonster monster, StatType? affectedStat = null)
        {
            if (BuffSkill == null)
                return null;

            return affectedStat == null || BuffSkill.StatAffected == affectedStat
                ? BuffSkill
                : null;
        }

        public override List<SupportSkill> GetSupportSkills(IMonster monster)
        {
            return new[] { BuffSkill, DebuffSkill, HealingSkill }
                .OfType<SupportSkill>()
                .Distinct()
                .ToList();
        }

        public override SupportSkillSelection? GetAllyBuffSkill(MonsterCombatContext context, StatType? affectedStat = null, TargetType? targetType = null, int minimumTargets = 1)
        {
            if (AllyBuffSkill == null)
                return null;

            if (affectedStat.HasValue && AllyBuffSkill.Skill.StatAffected != affectedStat.Value)
                return null;

            if (targetType.HasValue && AllyBuffSkill.Skill.TargetType != targetType.Value)
                return null;

            if (AllyBuffSkill.Targets.Count < minimumTargets)
                return null;

            return AllyBuffSkill;
        }

        public override SupportSkillSelection? GetAllyHealingSkill(MonsterCombatContext context, decimal healthThreshold = 1M)
        {
            LastAllyHealingThreshold = healthThreshold;

            if (AllyHealingSkill == null)
                return null;

            var hasEligibleTarget = AllyHealingSkill.Targets
                .OfType<IMonster>()
                .Any(ally => ally is { CurrentHealth: > 0, MaxHealth: > 0 } &&
                             ally.CurrentHealth < ally.MaxHealth &&
                             ally.CurrentHealth <= ally.MaxHealth * healthThreshold);

            return hasEligibleTarget ? AllyHealingSkill : null;
        }

        public override SupportSkillSelection? GetBestAllySupportSkill(MonsterCombatContext context, StatType? affectedStat = null, decimal healingThreshold = 1M)
        {
            if (affectedStat == StatType.Health)
                return GetAllyHealingSkill(context, healingThreshold);

            if (affectedStat.HasValue)
                return GetAllyBuffSkill(context, affectedStat);

            return GetAllyHealingSkill(context, healingThreshold)
                   ?? GetAllyBuffSkill(context);
        }

        public override bool CanBasicAttackDefeatTarget(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M)
        {
            LastBasicAttackMultiplier = basicAttackMultiplier;

            return BasicAttackCanDefeatTarget;
        }

        public override Skill? GetFinishingDamageSkill(IMonster monster, IPlayer target) => FinishingDamageSkill;
    }

    public static MonsterCombatContext CreateCombatContext(IMonster monster, IPlayer target, params IMonster[] allies)
    {
        return new MonsterCombatContext(monster, target, allies);
    }
}