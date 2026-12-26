using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class TacticianStrategyTests
{
    private const decimal ExpectedMultiplier = 1.0M;
    private const decimal ExpectedBasicDamage = 100M;

    private Mock<IMonsterSkillSelector> _selectorMock = null!;
    private TacticianStrategy _strategy = null!;
    private DummyMonster _monster = null!;
    private DummyPlayer _player = null!;

    [TestInitialize]
    public void Setup()
    {
        _selectorMock = new Mock<IMonsterSkillSelector>();
        _strategy = new TacticianStrategy(_selectorMock.Object);

        _monster = CreateMonster();
        _player = new DummyPlayer { MaxHealth = 1000, CurrentHealth = 1000 };

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier))
            .Returns(ExpectedBasicDamage);
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummyMonster CreateMonster(int health = 100, int maxHealth = 100)
    {
        return new DummyMonster
        {
            AttackPower = 100,
            DefensePower = 100,
            Resistance = 100,
            AggressionLevel = 100,
            MaxHealth = maxHealth,
            CurrentHealth = health,
            DamageType = DamageType.Hybrid
        };
    }

    private static DummySupportSkill CreateHealingSkill(int power = 20, TargetType targetType = TargetType.Self, int cooldown = 5)
    {
        return new DummySupportSkill
        {
            Power = power,
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = targetType,
            SkillCategory = SkillCategory.Support,
            Duration = 0,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static DummySupportSkill CreateBuffSkill(StatType stat, int power = 20, int duration = 2, TargetType targetType = TargetType.Self, int cooldown = 5)
    {
        return new DummySupportSkill
        {
            Power = power,
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = targetType,
            SkillCategory = SkillCategory.Support,
            Duration = duration,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat, int power = 20, int duration = 2)
    {
        return new DummySupportSkill
        {
            Power = power,
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Support,
            Duration = duration,
            Cooldown = 5,
            ElapsedTime = 5
        };
    }

    private DummyAttackSkill ConfigureDamageSkill(long estimatedDamage, int power = 200, int cooldown = 5)
    {
        var skill = new DummyAttackSkill
        {
            Power = power,
            DamageType = DamageType.Martial,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };

        _selectorMock.Setup(s => s.GetHighestDamageSkill(_monster, _player, ExpectedMultiplier))
            .Returns(skill);

        _selectorMock.Setup(s => s.EstimateSkillDamage(skill, _monster, _player))
            .Returns(estimatedDamage);

        return skill;
    }

    private void ConfigureSelfHealing(DummySupportSkill skill)
    {
        _selectorMock.Setup(s => s.GetHealingSkill(_monster, It.IsAny<decimal>()))
            .Returns(skill);
    }

    private void ConfigureSelfBuff(DummySupportSkill skill)
    {
        _selectorMock.Setup(s => s.GetBuffSkill(_monster, skill.StatAffected))
            .Returns(skill);
    }

    private void ConfigureDebuff(DummySupportSkill skill)
    {
        _selectorMock.Setup(s => s.GetDebuffSkill(_monster, _player, skill.StatAffected))
            .Returns(skill);
    }

    private void ConfigureAllyBuff(MonsterCombatContext context, DummySupportSkill skill, long estimatedBenefit, params ITargetable[] recipients)
    {
        _selectorMock.Setup(s => s.GetAllyBuffSkill(context, skill.StatAffected, null, 1))
            .Returns(new SupportSkillSelection(skill, recipients, estimatedBenefit));
    }

    private void ConfigureAllyHealing(MonsterCombatContext context, DummySupportSkill skill, long estimatedBenefit, params ITargetable[] recipients)
    {
        _selectorMock.Setup(s => s.GetAllyHealingSkill(context, 1.0M))
            .Returns(new SupportSkillSelection(skill, recipients, estimatedBenefit));
    }

    private static void AssertSelectedSkill(AttackResolutionResult result, Skill expectedSkill)
    {
        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(expectedSkill, result.SkillResult.Skill);
    }

    private static void RegisterFrozen(IMonster monster, int power)
    {
        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            power,
            3);

        monster.ActiveEffectManager.Register(effect);
    }

    private static void RegisterModifier(ITargetable recipient, ITargetable caster, SupportSkill skill, int power)
    {
        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            skill.Duration,
            sourceCaster: caster,
            sourceSkill: skill);

        recipient.ActiveEffectManager.Register(effect);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsBasicAttack()
    {
        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(40)]
    [DataRow(70)]
    [DataRow(100)]
    public void ExecuteAttack_VaryingHealth_BasicAttackMultiplierRemainsConstant(int health)
    {
        _monster.CurrentHealth = health;

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual((long)health, _monster.CurrentHealth);
        Assert.AreEqual(1, _player.AttackCount);

        _selectorMock.Verify(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier), Times.Once);
        _selectorMock.Verify(s => s.GetHighestDamageSkill(_monster, _player, ExpectedMultiplier), Times.Once);
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    [DataRow(200)]
    public void ExecuteAttack_VaryingAttackPower_PerformsNormalBasicAttack(int attackPower)
    {
        _monster.AttackPower = attackPower;

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier))
            .Returns(attackPower);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual((decimal)attackPower, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage skill scoring
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0L, false)]
    [DataRow(-1L, false)]
    [DataRow(50L, false)]
    [DataRow(99L, false)]
    [DataRow(100L, false)]
    [DataRow(101L, true)]
    [DataRow(150L, true)]
    [DataRow(200L, true)]
    public void ExecuteAttack_DamageSkillScoreComparedToBasicDamage_SelectsExpectedAction(long estimatedDamage, bool expectedSkill)
    {
        var damageSkill = ConfigureDamageSkill(estimatedDamage);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedSkill, damageSkill.Activated);
        Assert.AreEqual(expectedSkill ? 1 : 0, damageSkill.ActivationCount);
        Assert.AreEqual(expectedSkill ? damageSkill.CalculateDamagePower(_monster) : ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        if (expectedSkill)
            AssertSelectedSkill(result, damageSkill);
        else
            Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillHasHighRawPowerButLowEstimatedDamage_PrefersBasicAttack()
    {
        var damageSkill = ConfigureDamageSkill(80, power: 300);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelectorReturnsNonDamageSkill_IgnoresCandidate()
    {
        var supportSkill = CreateBuffSkill(StatType.Attack);

        _selectorMock.Setup(s => s.GetHighestDamageSkill(_monster, _player, ExpectedMultiplier))
            .Returns(supportSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(supportSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);

        _selectorMock.Verify(s => s.EstimateSkillDamage(It.IsAny<DamageSkill>(), It.IsAny<IMonster>(), It.IsAny<IPlayer>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillWins_ActivatesSkillExactlyOnce()
    {
        var damageSkill = ConfigureDamageSkill(200);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(_monster, damageSkill.LastCaster);
        Assert.AreSame(_player, damageSkill.LastTarget);

        Assert.AreEqual(damageSkill.CalculateDamagePower(_monster), _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillWins_DoesNotPerformAdditionalElementalBasicAttack()
    {
        _monster.AttackElement = ElementType.Fire;
        _monster.ElementalPower = 10;

        var damageSkill = ConfigureDamageSkill(200);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(damageSkill.CalculateDamagePower(_monster), _player.DamageTaken);
        Assert.AreEqual(0M, _player.ElementalDamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_InjuredCasterWithoutCompetingSkills_SelectsSelfHealing()
    {
        _monster.CurrentHealth = 50;

        var healingSkill = CreateHealingSkill();
        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(_monster, healingSkill.LastCaster);

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, healingSkill);
    }

    [TestMethod]
    public void ExecuteAttack_InjuredCaster_RequestsMissingHealth()
    {
        _monster.MaxHealth = 200;
        _monster.CurrentHealth = 75;

        var healingSkill = CreateHealingSkill();
        ConfigureSelfHealing(healingSkill);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        _selectorMock.Verify(s => s.GetHealingSkill(_monster, 125M), Times.Once);
        Assert.IsTrue(healingSkill.Activated);
    }

    [DataTestMethod]
    [DataRow(100, 100)]
    [DataRow(100, 101)]
    [DataRow(100, 0)]
    [DataRow(100, -1)]
    [DataRow(0, 1)]
    [DataRow(-1, 1)]
    public void ExecuteAttack_InvalidOrFullHealth_DoesNotRequestSelfHealing(int maxHealth, int health)
    {
        _monster.MaxHealth = maxHealth;
        _monster.CurrentHealth = health;

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        _selectorMock.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_InjuredCasterAboveSeventyPercent_CanStillSelectHealing()
    {
        _monster.CurrentHealth = 95;

        var healingSkill = CreateHealingSkill();
        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(healingSkill.Activated);
        AssertSelectedSkill(result, healingSkill);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Healing urgency weights
    // -------------------------------------------------------

    [DataTestMethod]
    // Healing score: 100 + (20 * 1.50) = 130
    [DataRow(1, 129L, true)]
    [DataRow(19, 129L, true)]
    [DataRow(20, 129L, true)]
    [DataRow(20, 131L, false)]

    // Healing score: 100 + (20 * 1.25) = 125
    [DataRow(21, 126L, false)]
    [DataRow(39, 124L, true)]
    [DataRow(40, 124L, true)]
    [DataRow(40, 126L, false)]

    // Healing score: 100 + (20 * 0.85) = 117
    [DataRow(41, 118L, false)]
    [DataRow(69, 116L, true)]
    [DataRow(70, 116L, true)]
    [DataRow(70, 118L, false)]

    // Healing score: 100 + (20 * 0.40) = 108
    [DataRow(71, 109L, false)]
    [DataRow(75, 107L, true)]
    [DataRow(80, 109L, false)]
    public void ExecuteAttack_SelfHealingUrgencyWeight_ControlsSelection(int health, long damageScore, bool expectedHealing)
    {
        _monster.CurrentHealth = health;

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount + damageSkill.ActivationCount);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, expectedHealing ? healingSkill : damageSkill);
    }

    [DataTestMethod]
    [DataRow(200, 40, 159L, true)]
    [DataRow(200, 40, 161L, false)]
    [DataRow(200, 80, 149L, true)]
    [DataRow(200, 80, 151L, false)]
    [DataRow(200, 140, 133L, true)]
    [DataRow(200, 140, 135L, false)]
    public void ExecuteAttack_HealingUrgency_UsesHealthPercentageRatherThanAbsoluteHealth(int maxHealth, int health, long damageScore, bool expectedHealing)
    {
        _monster.MaxHealth = maxHealth;
        _monster.CurrentHealth = health;

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfHealing(healingSkill);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Effective healing and overhealing
    // -------------------------------------------------------

    [DataTestMethod]
    // 5 missing HP * 0.40 = 2 benefit
    [DataRow(95, 100, 101L, true)]
    [DataRow(95, 100, 103L, false)]

    // 10 missing HP * 0.40 = 4 benefit
    [DataRow(90, 100, 103L, true)]
    [DataRow(90, 100, 105L, false)]

    // 50 missing HP * 0.85 = 42.5 benefit
    [DataRow(50, 100, 142L, true)]
    [DataRow(50, 100, 143L, false)]
    public void ExecuteAttack_HealingExceedsMissingHealth_OnlyScoresEffectiveHealing(int health, int healingPower, long damageScore, bool expectedHealing)
    {
        _monster.CurrentHealth = health;

        var healingSkill = CreateHealingSkill(healingPower);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfHealing(healingSkill);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ZeroPowerHealing_DoesNotCreateBeneficialCandidate()
    {
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill(0);
        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Frozen healing interactions
    // -------------------------------------------------------

    [DataTestMethod]
    // No Frozen: 100 + (20 * 1.5) = 130
    [DataRow(0, 120L, true)]

    // Frozen 5: 100 + (15 * 1.5) = 122.5
    [DataRow(5, 122L, true)]
    [DataRow(5, 123L, false)]

    // Frozen 10: 100 + (10 * 1.5) = 115
    [DataRow(10, 114L, true)]
    [DataRow(10, 116L, false)]

    // Frozen eliminates all healing
    [DataRow(20, 101L, false)]
    [DataRow(30, 101L, false)]
    public void ExecuteAttack_FrozenCaster_ReducesHealingCandidateScore(int frozenPower, long damageScore, bool expectedHealing)
    {
        _monster.CurrentHealth = 20;

        if (frozenPower > 0)
            RegisterFrozen(_monster, frozenPower);

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfHealing(healingSkill);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(100)]
    public void ExecuteAttack_FrozenCompletelyNegatesHealing_FallsBackToBasicAttack(int frozenPower)
    {
        _monster.CurrentHealth = 20;
        RegisterFrozen(_monster, frozenPower);

        var healingSkill = CreateHealingSkill();
        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_FrozenAndOverhealing_SubtractsFrozenBeforeClampingToMissingHealth()
    {
        _monster.CurrentHealth = 90;
        RegisterFrozen(_monster, 15);

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(101);

        ConfigureSelfHealing(healingSkill);

        // Effective healing = min(10, 20 - 15) = 5.
        // Healing score = 100 + (5 * 0.40) = 102.
        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_AllyHealingSelection_UsesUnrestrictedHealingThreshold()
    {
        var ally = CreateMonster(90);
        var context = CreateCombatContext(_monster, _player, ally);

        _strategy.ExecuteAttack(context);

        _selectorMock.Verify(s => s.GetAllyHealingSkill(context, 1.0M), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_SingleAllyHealingWins_TargetsSelectedAlly()
    {
        var ally = CreateMonster(20);
        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        ConfigureAllyHealing(context, healingSkill, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(_monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, healingSkill);
    }

    [DataTestMethod]
    [DataRow(20, 50, true)]
    [DataRow(50, 20, false)]
    [DataRow(40, 20, false)]
    [DataRow(20, 40, true)]
    public void ExecuteAttack_SelfAndAllyHealingAvailable_PrefersHigherUrgency(int selfHealth, int allyHealth, bool expectedSelfHealing)
    {
        _monster.CurrentHealth = selfHealth;

        var ally = CreateMonster(allyHealth);
        var context = CreateCombatContext(_monster, _player, ally);

        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(20, TargetType.SingleAlly);

        ConfigureSelfHealing(selfHeal);
        ConfigureAllyHealing(context, allyHeal, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedSelfHealing, selfHeal.Activated);
        Assert.AreEqual(!expectedSelfHealing, allyHeal.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, expectedSelfHealing ? selfHeal : allyHeal);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_UsesCalculatedBenefitRatherThanSelectionEstimatedBenefit()
    {
        var ally = CreateMonster(95);
        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        var damageSkill = ConfigureDamageSkill(103);

        // The selection's EstimatedBenefit is deliberately inflated.
        // Actual healing benefit is only 5 * 0.40 = 2.
        ConfigureAllyHealing(context, healingSkill, 10000, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);
        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_AllyFrozenCompletelyNegatesHealing_IgnoresHealingCandidate()
    {
        var ally = CreateMonster(20);
        RegisterFrozen(ally, 20);

        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        ConfigureAllyHealing(context, healingSkill, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(100, 0)]
    [DataRow(100, -1)]
    [DataRow(100, 100)]
    [DataRow(0, 1)]
    public void ExecuteAttack_AllyCannotBenefitFromHealing_IgnoresCandidate(int maxHealth, int health)
    {
        var ally = CreateMonster(health, maxHealth);
        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        ConfigureAllyHealing(context, healingSkill, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Group healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(146L, true)]
    [DataRow(148L, false)]
    public void ExecuteAttack_GroupHealing_SumsIndividuallyWeightedHealingBenefits(long damageScore, bool expectedHealing)
    {
        var first = CreateMonster(20);
        var second = CreateMonster(50);

        var context = CreateCombatContext(_monster, _player, first, second);

        var healingSkill = CreateHealingSkill(20, TargetType.AllAllies);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureAllyHealing(context, healingSkill, 40, first, second);

        // First ally: 20 * 1.50 = 30.
        // Second ally: 20 * 0.85 = 17.
        // Group healing score = 100 + 30 + 17 = 147.
        var result = _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        if (expectedHealing)
        {
            Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
            Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
            Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

            AssertSelectedSkill(result, healingSkill);
        }
        else
        {
            AssertSelectedSkill(result, damageSkill);
        }
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingAvailable_CanOutscoreCriticalSelfHealing()
    {
        _monster.CurrentHealth = 20;

        var first = CreateMonster(40);
        var second = CreateMonster(40);

        var context = CreateCombatContext(_monster, _player, first, second);

        var selfHeal = CreateHealingSkill();
        var groupHeal = CreateHealingSkill(20, TargetType.AllAllies);

        ConfigureSelfHealing(selfHeal);
        ConfigureAllyHealing(context, groupHeal, 40, first, second);

        // Self score = 100 + 30 = 130.
        // Group score = 100 + 25 + 25 = 150.
        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(selfHeal.Activated);
        Assert.IsTrue(groupHeal.Activated);
        Assert.AreEqual(1, groupHeal.ActivationCount);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, groupHeal);
    }

    [DataTestMethod]
    [DataRow(129L, true)]
    [DataRow(131L, false)]
    public void ExecuteAttack_GroupHealing_IneligibleRecipientsContributeNoHealingBenefit(long damageScore, bool expectedHealing)
    {
        var injured = CreateMonster(20);
        var fullHealth = CreateMonster();
        var defeated = CreateMonster(0);
        var frozen = CreateMonster(20);

        RegisterFrozen(frozen, 20);

        var context = CreateCombatContext(_monster, _player, injured, fullHealth, defeated, frozen);

        var healingSkill = CreateHealingSkill(20, TargetType.AllAllies);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureAllyHealing(context, healingSkill, 100, injured, fullHealth, defeated, frozen);

        // Only the injured, unfrozen ally contributes benefit.
        // Expected group healing score = 130.
        _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(131L, true)]
    [DataRow(133L, false)]
    public void ExecuteAttack_GroupHealing_AppliesFrozenAndMissingHealthSeparatelyToEachRecipient(long damageScore, bool expectedHealing)
    {
        var first = CreateMonster(20);
        var second = CreateMonster(95);

        var context = CreateCombatContext(_monster, _player, first, second);

        var healingSkill = CreateHealingSkill(20, TargetType.AllAllies);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureAllyHealing(context, healingSkill, 40, first, second);

        // First: 20 * 1.50 = 30.
        // Second: 5 missing HP * 0.40 = 2.
        // Combined score = 132.
        _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
    }

    // -------------------------------------------------------
    // Self-buff scoring
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack, 138L, true)]
    [DataRow(StatType.Attack, 140L, false)]
    [DataRow(StatType.Magic, 138L, true)]
    [DataRow(StatType.Magic, 140L, false)]
    [DataRow(StatType.Defense, 135L, true)]
    [DataRow(StatType.Defense, 137L, false)]
    [DataRow(StatType.Resistance, 135L, true)]
    [DataRow(StatType.Resistance, 137L, false)]
    [DataRow(StatType.Speed, 123L, true)]
    [DataRow(StatType.Speed, 125L, false)]
    public void ExecuteAttack_SelfBuffScoring_AppliesCorrectStatWeight(StatType stat, long damageScore, bool expectedBuff)
    {
        var buffSkill = CreateBuffSkill(stat, power: 20, duration: 2);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfBuff(buffSkill);

        // Applicable power = 20.
        // Effective duration = 2 + 1 = 3.
        // Offensive benefit = 60 * 0.65 = 39.
        // Defensive benefit = 60 * 0.60 = 36.
        // Speed benefit = 60 * 0.40 = 24.

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedBuff, buffSkill.Activated);
        Assert.AreEqual(!expectedBuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, expectedBuff ? buffSkill : damageSkill);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelfBuffWins_ActivatesBuffAndPerformsBasicAttack(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);
        ConfigureSelfBuff(buffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(_monster, buffSkill.LastCaster);

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, buffSkill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAndDefensiveBuffHaveEqualRawBenefit_PrefersOffensiveBuff()
    {
        var offensiveBuff = CreateBuffSkill(StatType.Attack);
        var defensiveBuff = CreateBuffSkill(StatType.Defense);

        ConfigureSelfBuff(offensiveBuff);
        ConfigureSelfBuff(defensiveBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(offensiveBuff.Activated);
        Assert.IsFalse(defensiveBuff.Activated);
        AssertSelectedSkill(result, offensiveBuff);
    }

    [TestMethod]
    public void ExecuteAttack_StrongerDefensiveBuff_CanOutscoreOffensiveBuff()
    {
        var offensiveBuff = CreateBuffSkill(StatType.Attack, power: 20);
        var defensiveBuff = CreateBuffSkill(StatType.Defense, power: 40);

        ConfigureSelfBuff(offensiveBuff);
        ConfigureSelfBuff(defensiveBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        // Attack benefit = 39.
        // Defense benefit = 72.
        Assert.IsFalse(offensiveBuff.Activated);
        Assert.IsTrue(defensiveBuff.Activated);
        AssertSelectedSkill(result, defensiveBuff);
    }

    [TestMethod]
    public void ExecuteAttack_StrongerSpeedBuff_CanOutscoreOffensiveBuff()
    {
        var offensiveBuff = CreateBuffSkill(StatType.Attack, power: 10);
        var speedBuff = CreateBuffSkill(StatType.Speed, power: 40);

        ConfigureSelfBuff(offensiveBuff);
        ConfigureSelfBuff(speedBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(offensiveBuff.Activated);
        Assert.IsTrue(speedBuff.Activated);
        AssertSelectedSkill(result, speedBuff);
    }

    // -------------------------------------------------------
    // Modifier duration scoring
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, 125L, true)]
    [DataRow(1, 127L, false)]
    [DataRow(2, 138L, true)]
    [DataRow(2, 140L, false)]
    [DataRow(3, 151L, true)]
    [DataRow(3, 153L, false)]
    public void ExecuteAttack_ModifierDuration_IncludesCastingRound(int duration, long damageScore, bool expectedBuff)
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 20, duration: duration);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfBuff(buffSkill);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedBuff, buffSkill.Activated);
        Assert.AreEqual(!expectedBuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_WeakerLongDurationBuff_CanOutscoreStrongerShortDurationBuff()
    {
        var shortBuff = CreateBuffSkill(StatType.Attack, power: 30, duration: 1);
        var longBuff = CreateBuffSkill(StatType.Magic, power: 20, duration: 3);

        ConfigureSelfBuff(shortBuff);
        ConfigureSelfBuff(longBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        // Short buff benefit = 30 * 2 * 0.65 = 39.
        // Long buff benefit = 20 * 4 * 0.65 = 52.
        Assert.IsFalse(shortBuff.Activated);
        Assert.IsTrue(longBuff.Activated);

        AssertSelectedSkill(result, longBuff);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void ExecuteAttack_ModifierHasNonPositiveDuration_IgnoresCandidate(int duration)
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 100, duration: duration);
        ConfigureSelfBuff(buffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_ModifierHasZeroPower_IgnoresCandidate()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 0);
        ConfigureSelfBuff(buffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Modifier capacity safeguards
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_StatAlreadyAtBoostCap_IgnoresAdditionalBuff()
    {
        var existingBuff = CreateBuffSkill(StatType.Attack);
        RegisterModifier(_monster, _monster, existingBuff, 100);

        var candidate = CreateBuffSkill(StatType.Attack, power: 100);
        ConfigureSelfBuff(candidate);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(0, candidate.ActivationCount);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(109L, true)]
    [DataRow(110L, false)]
    public void ExecuteAttack_BuffPartiallyExceedsRemainingCapacity_ScoresOnlyApplicablePower(long damageScore, bool expectedBuff)
    {
        var existingBuff = CreateBuffSkill(StatType.Attack);
        RegisterModifier(_monster, _monster, existingBuff, 95);

        var candidate = CreateBuffSkill(StatType.Attack, power: 50, duration: 2);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureSelfBuff(candidate);

        // Remaining boost capacity = 5.
        // Benefit = 5 * 3 * 0.65 = 9.75.
        // Total score = 109.75.

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedBuff, candidate.Activated);
        Assert.AreEqual(!expectedBuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_LargeRawBuffWithLimitedCapacity_CanLoseToSmallerBuff()
    {
        var existingBuff = CreateBuffSkill(StatType.Attack);
        RegisterModifier(_monster, _monster, existingBuff, 95);

        var attackBuff = CreateBuffSkill(StatType.Attack, power: 100);
        var defenseBuff = CreateBuffSkill(StatType.Defense, power: 20);

        ConfigureSelfBuff(attackBuff);
        ConfigureSelfBuff(defenseBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(attackBuff.Activated);
        Assert.IsTrue(defenseBuff.Activated);
        AssertSelectedSkill(result, defenseBuff);
    }

    // -------------------------------------------------------
    // Player debuff scoring
    // -------------------------------------------------------

    private static Mock<IPlayer> CreateDebuffTarget(StatType stat, int baseStat, int effectiveStat, DummyPlayer recorder)
    {
        var target = new Mock<IPlayer>();

        target.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        target.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);
        target.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);

        target.Setup(p => p.GetBaseStat(stat)).Returns(baseStat);
        target.Setup(p => p.GetStat(stat)).Returns(effectiveStat);

        target.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return target;
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, 138L, true)]
    [DataRow(StatType.Attack, 140L, false)]
    [DataRow(StatType.Magic, 138L, true)]
    [DataRow(StatType.Magic, 140L, false)]
    [DataRow(StatType.Defense, 135L, true)]
    [DataRow(StatType.Defense, 137L, false)]
    [DataRow(StatType.Resistance, 135L, true)]
    [DataRow(StatType.Resistance, 137L, false)]
    [DataRow(StatType.Speed, 123L, true)]
    [DataRow(StatType.Speed, 125L, false)]
    public void ExecuteAttack_PlayerDebuffScoring_AppliesCorrectStatWeight(StatType stat, long damageScore, bool expectedDebuff)
    {
        var target = CreateDebuffTarget(stat, 100, 100, _player).Object;

        var debuffSkill = CreateDebuffSkill(stat, power: 20, duration: 2);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, target, ExpectedMultiplier))
            .Returns(ExpectedBasicDamage);

        _selectorMock.Setup(s => s.GetDebuffSkill(_monster, target, stat))
            .Returns(debuffSkill);

        _selectorMock.Setup(s => s.GetHighestDamageSkill(_monster, target, ExpectedMultiplier))
            .Returns(damageSkill);

        _selectorMock.Setup(s => s.EstimateSkillDamage(damageSkill, _monster, target))
            .Returns(damageScore);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, target));

        Assert.AreEqual(expectedDebuff, debuffSkill.Activated);
        Assert.AreEqual(!expectedDebuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        if (expectedDebuff)
        {
            Assert.AreSame(target, debuffSkill.LastSingleTarget);
            AssertSelectedSkill(result, debuffSkill);
        }
        else
        {
            AssertSelectedSkill(result, damageSkill);
        }
    }

    [DataTestMethod]
    [DataRow(109L, true)]
    [DataRow(110L, false)]
    public void ExecuteAttack_DebuffExceedsCurrentEffectiveStat_ScoresOnlyRemainingStatValue(long damageScore, bool expectedDebuff)
    {
        var target = CreateDebuffTarget(StatType.Attack, 100, 5, _player).Object;

        var debuffSkill = CreateDebuffSkill(StatType.Attack, power: 50, duration: 2);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, target, ExpectedMultiplier))
            .Returns(ExpectedBasicDamage);

        _selectorMock.Setup(s => s.GetDebuffSkill(_monster, target, StatType.Attack))
            .Returns(debuffSkill);

        _selectorMock.Setup(s => s.GetHighestDamageSkill(_monster, target, ExpectedMultiplier))
            .Returns(damageSkill);

        _selectorMock.Setup(s => s.EstimateSkillDamage(damageSkill, _monster, target))
            .Returns(damageScore);

        // Remaining effective Attack is 5.
        // Debuff benefit = 5 * 3 * 0.65 = 9.75.
        // Total score = 109.75.

        _strategy.ExecuteAttack(CreateCombatContext(_monster, target));

        Assert.AreEqual(expectedDebuff, debuffSkill.Activated);
        Assert.AreEqual(!expectedDebuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_PlayerEffectiveStatIsZero_IgnoresDebuffCandidate()
    {
        var target = CreateDebuffTarget(StatType.Attack, 100, 0, _player).Object;
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, target, ExpectedMultiplier))
            .Returns(ExpectedBasicDamage);

        _selectorMock.Setup(s => s.GetDebuffSkill(_monster, target, StatType.Attack))
            .Returns(debuffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, target));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_PlayerStatAlreadyAtReductionCap_IgnoresAdditionalDebuff()
    {
        var target = CreateDebuffTarget(StatType.Attack, 100, 40, _player).Object;

        var existingDebuff = CreateDebuffSkill(StatType.Attack);
        RegisterModifier(target, _monster, existingDebuff, 60);

        var candidate = CreateDebuffSkill(StatType.Attack);

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, target, ExpectedMultiplier))
            .Returns(ExpectedBasicDamage);

        _selectorMock.Setup(s => s.GetDebuffSkill(_monster, target, StatType.Attack))
            .Returns(candidate);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, target));

        Assert.IsFalse(candidate.Activated);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally buff scoring
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack, 164L, true)]
    [DataRow(StatType.Attack, 166L, false)]
    [DataRow(StatType.Magic, 164L, true)]
    [DataRow(StatType.Magic, 166L, false)]
    [DataRow(StatType.Defense, 159L, true)]
    [DataRow(StatType.Defense, 161L, false)]
    [DataRow(StatType.Resistance, 159L, true)]
    [DataRow(StatType.Resistance, 161L, false)]
    [DataRow(StatType.Speed, 139L, true)]
    [DataRow(StatType.Speed, 141L, false)]
    public void ExecuteAttack_AllyBuffScoring_WeightsSelectionEstimatedBenefit(StatType stat, long damageScore, bool expectedBuff)
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var buffSkill = CreateBuffSkill(stat, targetType: TargetType.SingleAlly);
        var damageSkill = ConfigureDamageSkill(damageScore);

        ConfigureAllyBuff(context, buffSkill, 100, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedBuff, buffSkill.Activated);
        Assert.AreEqual(!expectedBuff, damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        if (expectedBuff)
        {
            Assert.AreSame(ally, buffSkill.LastSingleTarget);
            AssertSelectedSkill(result, buffSkill);
        }
        else
        {
            AssertSelectedSkill(result, damageSkill);
        }
    }

    [DataTestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    [DataRow(-100L)]
    public void ExecuteAttack_AllyBuffHasNonPositiveBenefit_IgnoresCandidate(long benefit)
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var buffSkill = CreateBuffSkill(StatType.Attack, targetType: TargetType.SingleAlly);
        ConfigureAllyBuff(context, buffSkill, benefit, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuffHasLargeEstimatedBenefit_CanOutscoreSelfBuff()
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var selfBuff = CreateBuffSkill(StatType.Attack);
        var allyBuff = CreateBuffSkill(StatType.Attack, targetType: TargetType.SingleAlly);

        ConfigureSelfBuff(selfBuff);
        ConfigureAllyBuff(context, allyBuff, 100, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(selfBuff.Activated);
        Assert.IsTrue(allyBuff.Activated);
        Assert.AreSame(ally, allyBuff.LastSingleTarget);

        AssertSelectedSkill(result, allyBuff);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuffHasSmallEstimatedBenefit_CanLoseToSelfBuff()
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var selfBuff = CreateBuffSkill(StatType.Attack);
        var allyBuff = CreateBuffSkill(StatType.Attack, targetType: TargetType.SingleAlly);

        ConfigureSelfBuff(selfBuff);
        ConfigureAllyBuff(context, allyBuff, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(selfBuff.Activated);
        Assert.IsFalse(allyBuff.Activated);

        AssertSelectedSkill(result, selfBuff);
    }

    // -------------------------------------------------------
    // Group buff scoring
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_GroupBuffWins_TargetsAllSelectedRecipients(StatType stat)
    {
        var first = CreateMonster();
        var second = CreateMonster();

        var context = CreateCombatContext(_monster, _player, first, second);

        var buffSkill = CreateBuffSkill(stat, targetType: TargetType.AllAllies);
        ConfigureAllyBuff(context, buffSkill, 120, first, second);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(_monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, buffSkill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffWithOneBeneficialRecipient_CanStillWin()
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var buffSkill = CreateBuffSkill(StatType.Defense, targetType: TargetType.AllAllies);
        ConfigureAllyBuff(context, buffSkill, 100, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(ally, buffSkill.LastMultipleTargets[0]);

        AssertSelectedSkill(result, buffSkill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffAndSingleAllyBuffAvailable_SelectsHigherWeightedBenefit()
    {
        var first = CreateMonster();
        var second = CreateMonster();

        var context = CreateCombatContext(_monster, _player, first, second);

        var groupBuff = CreateBuffSkill(StatType.Attack, targetType: TargetType.AllAllies);
        var singleBuff = CreateBuffSkill(StatType.Defense, targetType: TargetType.SingleAlly);

        ConfigureAllyBuff(context, groupBuff, 100, first, second);
        ConfigureAllyBuff(context, singleBuff, 150, first);

        // Group score = 100 + 65 = 165.
        // Single score = 100 + 90 = 190.
        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(groupBuff.Activated);
        Assert.IsTrue(singleBuff.Activated);
        Assert.AreSame(first, singleBuff.LastSingleTarget);

        AssertSelectedSkill(result, singleBuff);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffEstimatedBenefitAlreadyIncludesRecipients_DoesNotMultiplyAgain()
    {
        var first = CreateMonster();
        var second = CreateMonster();

        var context = CreateCombatContext(_monster, _player, first, second);

        var groupBuff = CreateBuffSkill(StatType.Attack, targetType: TargetType.AllAllies);
        var damageSkill = ConfigureDamageSkill(170);

        ConfigureAllyBuff(context, groupBuff, 100, first, second);

        // Correct score = 100 + 100 * 0.65 = 165.
        // Incorrectly multiplying by two would produce 230.

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(groupBuff.Activated);
        Assert.IsTrue(damageSkill.Activated);

        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffEstimatedBenefitAlreadyIncludesDuration_DoesNotMultiplyAgain()
    {
        var ally = CreateMonster();
        var context = CreateCombatContext(_monster, _player, ally);

        var buffSkill = CreateBuffSkill(StatType.Defense, duration: 3, targetType: TargetType.AllAllies);
        var damageSkill = ConfigureDamageSkill(170);

        ConfigureAllyBuff(context, buffSkill, 100, ally);

        // Correct score = 100 + 100 * 0.60 = 160.
        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);

        AssertSelectedSkill(result, damageSkill);
    }

    // -------------------------------------------------------
    // Cross-category action comparison
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CriticalSelfHealing_CanOutscoreDamageSkill()
    {
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill(40);
        var damageSkill = ConfigureDamageSkill(150);

        ConfigureSelfHealing(healingSkill);

        // Healing score = 100 + 40 * 1.50 = 160.
        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        AssertSelectedSkill(result, healingSkill);
    }

    [TestMethod]
    public void ExecuteAttack_HighDamageSkillScore_CanOutscoreCriticalHealing()
    {
        _monster.CurrentHealth = 1;

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(200);

        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);
        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuff_CanOutscoreCriticalHealing()
    {
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 40);

        ConfigureSelfHealing(healingSkill);
        ConfigureSelfBuff(buffSkill);

        // Healing score = 130.
        // Buff score = 100 + 40 * 3 * 0.65 = 178.
        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(buffSkill.Activated);
        AssertSelectedSkill(result, buffSkill);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_CanOutscoreGroupBuff()
    {
        var first = CreateMonster(20);
        var second = CreateMonster(20);

        var context = CreateCombatContext(_monster, _player, first, second);

        var healingSkill = CreateHealingSkill(30, TargetType.AllAllies);
        var buffSkill = CreateBuffSkill(StatType.Attack, targetType: TargetType.AllAllies);

        ConfigureAllyHealing(context, healingSkill, 60, first, second);
        ConfigureAllyBuff(context, buffSkill, 100, first, second);

        // Healing score = 100 + 45 + 45 = 190.
        // Group buff score = 165.
        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        AssertSelectedSkill(result, healingSkill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuff_CanOutscoreAllyHealing()
    {
        var first = CreateMonster(20);
        var second = CreateMonster(20);

        var context = CreateCombatContext(_monster, _player, first, second);

        var healingSkill = CreateHealingSkill(20, TargetType.AllAllies);
        var buffSkill = CreateBuffSkill(StatType.Defense, targetType: TargetType.AllAllies);

        ConfigureAllyHealing(context, healingSkill, 40, first, second);
        ConfigureAllyBuff(context, buffSkill, 200, first, second);

        // Healing score = 160.
        // Group buff score = 220.
        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(buffSkill.Activated);
        AssertSelectedSkill(result, buffSkill);
    }

    // -------------------------------------------------------
    // Tie-breaking
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_BasicAttackAndDamageSkillHaveEqualScores_PrefersBasicAttack()
    {
        var damageSkill = ConfigureDamageSkill(100);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(3, 5, true)]
    [DataRow(5, 3, false)]
    [DataRow(5, 5, true)]
    public void ExecuteAttack_EqualOffensiveBuffScores_PrefersShorterCooldownThenFirstCandidate(int attackCooldown, int magicCooldown, bool expectedAttack)
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, cooldown: attackCooldown);
        var magicBuff = CreateBuffSkill(StatType.Magic, cooldown: magicCooldown);

        ConfigureSelfBuff(attackBuff);
        ConfigureSelfBuff(magicBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedAttack, attackBuff.Activated);
        Assert.AreEqual(!expectedAttack, magicBuff.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, expectedAttack ? attackBuff : magicBuff);
    }

    [DataTestMethod]
    [DataRow(3, 5, true)]
    [DataRow(5, 3, false)]
    [DataRow(5, 5, true)]
    public void ExecuteAttack_DamageAndHealingScoresEqual_UsesCooldownThenCandidateOrder(int damageCooldown, int healingCooldown, bool expectedDamage)
    {
        _monster.CurrentHealth = 20;

        var damageSkill = ConfigureDamageSkill(130, cooldown: damageCooldown);
        var healingSkill = CreateHealingSkill(cooldown: healingCooldown);

        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedDamage, damageSkill.Activated);
        Assert.AreEqual(!expectedDamage, healingSkill.Activated);

        AssertSelectedSkill(result, expectedDamage ? damageSkill : healingSkill);
    }

    [TestMethod]
    public void ExecuteAttack_EqualSelfAndAllyHealingScoresAndCooldowns_PrefersSelfHealing()
    {
        _monster.CurrentHealth = 20;

        var ally = CreateMonster(20);
        var context = CreateCombatContext(_monster, _player, ally);

        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(targetType: TargetType.SingleAlly);

        ConfigureSelfHealing(selfHeal);
        ConfigureAllyHealing(context, allyHeal, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        AssertSelectedSkill(result, selfHeal);
    }

    [TestMethod]
    public void ExecuteAttack_HigherScoreTakesPrecedenceOverShorterCooldown()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, power: 40, cooldown: 8);
        var magicBuff = CreateBuffSkill(StatType.Magic, power: 20, cooldown: 3);

        ConfigureSelfBuff(attackBuff);
        ConfigureSelfBuff(magicBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(magicBuff.Activated);

        AssertSelectedSkill(result, attackBuff);
    }

    // -------------------------------------------------------
    // Complete candidate evaluation
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_EvaluatesEverySupportedStatForBuffsDebuffsAndAllyBuffs()
    {
        _monster.CurrentHealth = 50;

        var ally = CreateMonster(50);
        var context = CreateCombatContext(_monster, _player, ally);

        _strategy.ExecuteAttack(context);

        StatType[] stats =
        [
            StatType.Attack,
            StatType.Magic,
            StatType.Defense,
            StatType.Resistance,
            StatType.Speed
        ];

        foreach (var stat in stats)
        {
            _selectorMock.Verify(s => s.GetBuffSkill(_monster, stat), Times.Once);
            _selectorMock.Verify(s => s.GetDebuffSkill(_monster, _player, stat), Times.Once);
            _selectorMock.Verify(s => s.GetAllyBuffSkill(context, stat, null, 1), Times.Once);
        }

        _selectorMock.Verify(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier), Times.Once);
        _selectorMock.Verify(s => s.GetHighestDamageSkill(_monster, _player, ExpectedMultiplier), Times.Once);
        _selectorMock.Verify(s => s.GetHealingSkill(_monster, 50M), Times.Once);
        _selectorMock.Verify(s => s.GetAllyHealingSkill(context, 1.0M), Times.Once);

        _selectorMock.VerifyNoOtherCalls();

        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_HighScoringDamageSkillAvailable_StillEvaluatesSupportCandidates()
    {
        _monster.CurrentHealth = 20;

        var ally = CreateMonster(20);
        var context = CreateCombatContext(_monster, _player, ally);

        var damageSkill = ConfigureDamageSkill(1000);

        _strategy.ExecuteAttack(context);

        _selectorMock.Verify(s => s.GetHealingSkill(_monster, 80M), Times.Once);
        _selectorMock.Verify(s => s.GetAllyHealingSkill(context, 1.0M), Times.Once);
        _selectorMock.Verify(s => s.GetBuffSkill(_monster, StatType.Speed), Times.Once);
        _selectorMock.Verify(s => s.GetDebuffSkill(_monster, _player, StatType.Speed), Times.Once);
        _selectorMock.Verify(s => s.GetAllyBuffSkill(context, StatType.Speed, null, 1), Times.Once);

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_MultipleCandidatesAvailable_OnlyExecutesHighestScoringCandidate()
    {
        _monster.CurrentHealth = 20;

        var first = CreateMonster(20);
        var second = CreateMonster(40);

        var context = CreateCombatContext(_monster, _player, first, second);

        var damageSkill = ConfigureDamageSkill(150);
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(20, TargetType.AllAllies);

        var attackBuff = CreateBuffSkill(StatType.Attack);
        var defenseBuff = CreateBuffSkill(StatType.Defense);

        var groupBuff = CreateBuffSkill(StatType.Defense, targetType: TargetType.AllAllies);

        ConfigureSelfHealing(selfHeal);
        ConfigureAllyHealing(context, allyHeal, 40, first, second);

        ConfigureSelfBuff(attackBuff);
        ConfigureSelfBuff(defenseBuff);

        ConfigureAllyBuff(context, groupBuff, 200, first, second);

        // Candidate scores:
        // Basic attack: 100
        // Damage skill: 150
        // Self-healing: 130
        // Ally healing: 155
        // Attack buff: 139
        // Defense buff: 136
        // Defensive group buff: 220 (winner)

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(damageSkill.Activated);
        Assert.IsFalse(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        Assert.IsFalse(attackBuff.Activated);
        Assert.IsFalse(defenseBuff.Activated);

        Assert.IsTrue(groupBuff.Activated);
        Assert.AreEqual(1, groupBuff.ActivationCount);
        Assert.AreEqual(2, groupBuff.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, groupBuff);
    }

    [TestMethod]
    public void ExecuteAttack_LateEvaluatedSpeedBuffHasHighestScore_SelectsSpeedBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, power: 10);
        var defenseBuff = CreateBuffSkill(StatType.Defense, power: 10);
        var speedBuff = CreateBuffSkill(StatType.Speed, power: 100);

        ConfigureSelfBuff(attackBuff);
        ConfigureSelfBuff(defenseBuff);
        ConfigureSelfBuff(speedBuff);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(attackBuff.Activated);
        Assert.IsFalse(defenseBuff.Activated);
        Assert.IsTrue(speedBuff.Activated);

        AssertSelectedSkill(result, speedBuff);
    }

    // -------------------------------------------------------
    // Deferred execution and side effects
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_LosingSupportCandidates_AreNotActivated()
    {
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = ConfigureDamageSkill(1000);

        ConfigureSelfHealing(healingSkill);
        ConfigureSelfBuff(buffSkill);

        var healingElapsedTime = healingSkill.ElapsedTime;
        var buffElapsedTime = buffSkill.ElapsedTime;

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(0, healingSkill.ActivationCount);
        Assert.AreEqual(0, buffSkill.ActivationCount);

        Assert.AreEqual(healingElapsedTime, healingSkill.ElapsedTime);
        Assert.AreEqual(buffElapsedTime, buffSkill.ElapsedTime);

        Assert.AreEqual((long)20, _monster.CurrentHealth);
        Assert.AreEqual(100M, _monster.GetStat(StatType.Attack));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_LosingDamageCandidate_IsNotActivatedBeforeSupportExecution()
    {
        var damageSkill = ConfigureDamageSkill(110);
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 50);

        ConfigureSelfBuff(buffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(0, damageSkill.ActivationCount);

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, buffSkill);
    }

    // -------------------------------------------------------
    // Specialized skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_DoesNotRequestSpecializedSkillSelection()
    {
        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        _selectorMock.Verify(s => s.GetUltimateSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>()), Times.Never);
        _selectorMock.Verify(s => s.GetStrongestBossSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>()), Times.Never);

        _selectorMock.Verify(s => s.CanBasicAttackDefeatTarget(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), It.IsAny<decimal>()), Times.Never);
        _selectorMock.Verify(s => s.GetFinishingDamageSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>()), Times.Never);
    }

    // -------------------------------------------------------
    // Elemental damage
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void ExecuteAttack_BasicAttackWins_PreservesElementalDamage(ElementType element)
    {
        _monster.AttackElement = element;
        _monster.ElementalPower = 10;

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(10M, _player.ElementalDamageTaken);
        Assert.AreEqual(element, _player.ElementDealt);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(0M, _player.ElementalDamageTaken);
        Assert.IsNull(_player.ElementDealt);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuffWins_FollowUpAttackPreservesElementalDamage()
    {
        _monster.AttackElement = ElementType.Fire;
        _monster.ElementalPower = 10;

        var buffSkill = CreateBuffSkill(StatType.Attack);
        ConfigureSelfBuff(buffSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(10M, _player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, _player.ElementDealt);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, buffSkill);
    }

    [TestMethod]
    public void ExecuteAttack_AllySupportWins_FollowUpAttackPreservesElementalDamage()
    {
        _monster.AttackElement = ElementType.Nature;
        _monster.ElementalPower = 15;

        var ally = CreateMonster(20);
        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        ConfigureAllyHealing(context, healingSkill, 20, ally);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(15M, _player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, _player.ElementDealt);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, healingSkill);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedCaster_ReducesBasicAttackDamage(int elementalPower, int expectedElementalDamage)
    {
        _monster.AttackElement = ElementType.Fire;
        _monster.ElementalPower = elementalPower;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3);

        _monster.ActiveEffectManager.Register(effect);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(90M, _player.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, _player.ElementalDamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 120)]
    [DataRow(SupportEffectType.Boost, 200, 200)]
    [DataRow(SupportEffectType.Reduce, 20, 80)]
    [DataRow(SupportEffectType.Reduce, 200, 40)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        _monster.DamageType = DamageType.Martial;

        var skill = effectType == SupportEffectType.Boost
            ? CreateBuffSkill(StatType.Attack)
            : CreateDebuffSkill(StatType.Attack);

        RegisterModifier(
            _monster,
            effectType == SupportEffectType.Boost ? _monster : _player,
            skill,
            power);

        _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual((decimal)expectedDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(101, false)]
    [DataRow(100, true)]
    [DataRow(50, true)]
    public void ExecuteAttack_BasicAttackWins_PreservesTargetDeathResult(int playerHealth, bool expectedDeath)
    {
        _player.CurrentHealth = playerHealth;

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.AreEqual(expectedDeath, result.TargetDied);
        Assert.AreEqual(ExpectedBasicDamage, _player.DamageTaken);
        Assert.AreEqual(1, _player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkillWins_PreservesTargetDiedAndSkillResult()
    {
        _player.CurrentHealth = 150;

        var damageSkill = ConfigureDamageSkill(200);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(_player.CurrentHealth <= 0);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        _player.CurrentHealth = 100;
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill();
        ConfigureSelfHealing(healingSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(_monster, _player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(_player.CurrentHealth <= 0);
        Assert.AreEqual(1, _player.AttackCount);

        AssertSelectedSkill(result, healingSkill);
    }

    // -------------------------------------------------------
    // Repeated execution and changing combat conditions
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CasterHealthDecreases_ReevaluatesHealingUrgency()
    {
        _monster.CurrentHealth = 80;

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(120);

        ConfigureSelfHealing(healingSkill);

        var context = CreateCombatContext(_monster, _player);

        // At 80% HP: healing score = 108.
        var firstResult = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);
        AssertSelectedSkill(firstResult, damageSkill);

        _monster.CurrentHealth = 20;

        // At 20% HP: healing score = 130.
        var secondResult = _strategy.ExecuteAttack(context);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);

        Assert.AreEqual(300M, _player.DamageTaken);
        Assert.AreEqual(2, _player.AttackCount);

        AssertSelectedSkill(secondResult, healingSkill);
    }

    [TestMethod]
    public void ExecuteAttack_CasterRecoversHealth_ReevaluatesHealingUrgency()
    {
        _monster.CurrentHealth = 20;

        var healingSkill = CreateHealingSkill();
        var damageSkill = ConfigureDamageSkill(120);

        ConfigureSelfHealing(healingSkill);

        var context = CreateCombatContext(_monster, _player);

        var firstResult = _strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        AssertSelectedSkill(firstResult, healingSkill);

        _monster.CurrentHealth = 80;

        var secondResult = _strategy.ExecuteAttack(context);

        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        Assert.AreEqual(300M, _player.DamageTaken);
        Assert.AreEqual(2, _player.AttackCount);

        AssertSelectedSkill(secondResult, damageSkill);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealthDecreases_ReevaluatesAllyHealingScore()
    {
        var ally = CreateMonster(80);
        var context = CreateCombatContext(_monster, _player, ally);

        var healingSkill = CreateHealingSkill(20, TargetType.SingleAlly);
        var damageSkill = ConfigureDamageSkill(120);

        ConfigureAllyHealing(context, healingSkill, 20, ally);

        var firstResult = _strategy.ExecuteAttack(context);

        Assert.IsFalse(healingSkill.Activated);
        AssertSelectedSkill(firstResult, damageSkill);

        ally.CurrentHealth = 20;

        var secondResult = _strategy.ExecuteAttack(context);

        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        AssertSelectedSkill(secondResult, healingSkill);
        Assert.AreEqual(2, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageEstimateChanges_ReevaluatesBestAction()
    {
        var damageSkill = ConfigureDamageSkill(200);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        ConfigureSelfBuff(buffSkill);

        var context = CreateCombatContext(_monster, _player);

        var firstResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(firstResult, damageSkill);

        _selectorMock.Setup(s => s.EstimateSkillDamage(damageSkill, _monster, _player))
            .Returns(110);

        var secondResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(secondResult, buffSkill);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(2, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_BasicAttackEstimateChanges_ReevaluatesSkillAdvantage()
    {
        var damageSkill = ConfigureDamageSkill(110);

        var context = CreateCombatContext(_monster, _player);

        var firstResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(firstResult, damageSkill);

        _selectorMock.Setup(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier))
            .Returns(120);

        var secondResult = _strategy.ExecuteAttack(context);

        Assert.IsNull(secondResult.SkillResult);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(2, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ModifierCapacityChanges_ReevaluatesBuffBenefit()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, power: 20);
        var damageSkill = ConfigureDamageSkill(110);

        ConfigureSelfBuff(buffSkill);

        var context = CreateCombatContext(_monster, _player);

        var firstResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(firstResult, buffSkill);

        // Simulate another skill filling the remaining modifier capacity.
        var externalBuff = CreateBuffSkill(StatType.Attack);
        RegisterModifier(_monster, _monster, externalBuff, 100);

        var secondResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(secondResult, damageSkill);

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(2, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelectedSkillBecomesUnavailable_ReevaluatesRemainingCandidates()
    {
        var damageSkill = ConfigureDamageSkill(200);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        ConfigureSelfBuff(buffSkill);

        var context = CreateCombatContext(_monster, _player);

        var firstResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(firstResult, damageSkill);

        _selectorMock.Setup(s => s.GetHighestDamageSkill(_monster, _player, ExpectedMultiplier))
            .Returns((Skill?)null);

        var secondResult = _strategy.ExecuteAttack(context);

        AssertSelectedSkill(secondResult, buffSkill);

        _selectorMock.Setup(s => s.GetBuffSkill(_monster, StatType.Attack))
            .Returns((SupportSkill?)null);

        var thirdResult = _strategy.ExecuteAttack(context);

        Assert.IsNull(thirdResult.SkillResult);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreEqual(400M, _player.DamageTaken);
        Assert.AreEqual(3, _player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_RepeatedExecutionsWithoutSkills_PerformsOneBasicAttackEachTime()
    {
        var context = CreateCombatContext(_monster, _player);

        _strategy.ExecuteAttack(context);
        _strategy.ExecuteAttack(context);
        _strategy.ExecuteAttack(context);

        Assert.AreEqual(300M, _player.DamageTaken);
        Assert.AreEqual((long)700, _player.CurrentHealth);
        Assert.AreEqual(3, _player.AttackCount);

        _selectorMock.Verify(s => s.EstimateBasicAttackDamage(_monster, _player, ExpectedMultiplier), Times.Exactly(3));
    }
}