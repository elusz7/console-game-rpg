using ConsoleGameEntities.Models.Skills;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class BerserkerStrategyTests
{
    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new BerserkerStrategy(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();
        var context = CreateCombatContext(null!, player);

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context));

        Assert.AreEqual(0, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();
        var context = CreateCombatContext(monster, null!);

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context));

        Assert.AreEqual(100, monster.CurrentHealth);
    }

    // -------------------------------------------------------
// Dynamic basic attack multiplier
// -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoDamageSkill_AtFullHealth_PerformsNormalBasicAttack()
    {
        var selector = new FakeSkillSelector();
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 100 };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1.0M, selector.LastBasicAttackMultiplier.Value, 0.0001M);
    }

    [DataTestMethod]
    [DataRow(100, 100, 50)]
    [DataRow(90, 100, 50)]
    [DataRow(71, 100, 50)]
    [DataRow(70, 120, 60)]
    [DataRow(69, 120, 60)]
    [DataRow(50, 120, 60)]
    [DataRow(41, 120, 60)]
    [DataRow(40, 135, 68)]
    [DataRow(39, 135, 68)]
    [DataRow(30, 135, 68)]
    [DataRow(21, 135, 68)]
    [DataRow(20, 150, 75)]
    [DataRow(19, 150, 75)]
    [DataRow(10, 150, 75)]
    [DataRow(1, 150, 75)]
    public void ExecuteAttack_VaryingHealth_AppliesExpectedMultiplier(int health, int multiplierPercent, int expectedDamage)
    {
        var expectedMultiplier = multiplierPercent / 100M;

        var selector = new FakeSkillSelector();
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = 100,
            CurrentHealth = health
        };

        var player = new DummyPlayer { CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M * expectedMultiplier, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);

        Assert.AreEqual(500 - expectedDamage, player.CurrentHealth);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(expectedMultiplier, selector.LastBasicAttackMultiplier.Value);
    }

    [DataTestMethod]
    [DataRow(200, 141, 100)]
    [DataRow(200, 140, 120)]
    [DataRow(200, 81, 120)]
    [DataRow(200, 80, 135)]
    [DataRow(200, 41, 135)]
    [DataRow(200, 40, 150)]
    [DataRow(1000, 701, 100)]
    [DataRow(1000, 700, 120)]
    [DataRow(1000, 401, 120)]
    [DataRow(1000, 400, 135)]
    [DataRow(1000, 201, 135)]
    [DataRow(1000, 200, 150)]
    [DataRow(99, 70, 100)]
    [DataRow(99, 69, 120)]
    [DataRow(99, 40, 120)]
    [DataRow(99, 39, 135)]  
    [DataRow(99, 20, 135)]
    [DataRow(99, 19, 150)]
    public void ExecuteAttack_VaryingMaximumHealth_UsesHealthRatioRatherThanAbsoluteHealth(int maxHealth, int health, int intMultiplier)
    {
        var expectedMultiplier = intMultiplier / 100M;
        
        var selector = new FakeSkillSelector();
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = maxHealth,
            CurrentHealth = health,
            AttackPower = 100
        };

        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        var expectedDamage = (int)Math.Round(100 * expectedMultiplier, MidpointRounding.AwayFromZero);

        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(expectedMultiplier, selector.LastBasicAttackMultiplier.Value, 0.0001M);
    }

    [DataTestMethod]
    [DataRow(100, 10, 10)]
    [DataRow(100, 50, 50)]
    [DataRow(70, 10, 12)]
    [DataRow(70, 33, 40)]
    [DataRow(70, 50, 60)]
    [DataRow(40, 20, 27)]
    [DataRow(40, 50, 68)]
    [DataRow(40, 100, 135)]
    [DataRow(20, 10, 15)]
    [DataRow(20, 33, 50)]
    [DataRow(20, 50, 75)]
    [DataRow(20, 75, 113)]
    [DataRow(20, 100, 150)]
    public void ExecuteAttack_VaryingHealthAndAttackPower_AppliesExpectedDamage(int health, int attackPower,
        int expectedDamage)
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());

        var monster = new DummyMonster
        {
            AttackPower = attackPower,
            CurrentHealth = health
        };

        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 100, 50)]
    [DataRow(DamageType.Martial, 70, 60)]
    [DataRow(DamageType.Martial, 40, 68)]
    [DataRow(DamageType.Martial, 20, 75)]
    [DataRow(DamageType.Magical, 100, 50)]
    [DataRow(DamageType.Magical, 70, 60)]
    [DataRow(DamageType.Magical, 40, 68)]
    [DataRow(DamageType.Magical, 20, 75)]
    [DataRow(DamageType.Hybrid, 100, 50)]
    [DataRow(DamageType.Hybrid, 70, 60)]
    [DataRow(DamageType.Hybrid, 40, 68)]
    [DataRow(DamageType.Hybrid, 20, 75)]
    public void ExecuteAttack_DifferentDamageTypes_AppliesHealthBasedMultiplier(DamageType damageType, int health,
        int expectedDamage)
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());

        var monster = new DummyMonster
        {
            DamageType = damageType,
            CurrentHealth = health
        };

        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // Exposes the protected multiplier method without executing combat.
    private sealed class TestableBerserkerStrategy(IMonsterSkillSelector selector) : BerserkerStrategy(selector)
    {
        public decimal CalculateMultiplier(IMonster monster) => GetBasicAttackMultiplier(monster);
    }

    [TestMethod]
    public void GetBasicAttackMultiplier_NullMonster_ThrowsArgumentNullException()
    {
        var strategy = new TestableBerserkerStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.CalculateMultiplier(null!));
    }

    [DataTestMethod]
    [DataRow(101, 100)]
    [DataRow(200, 100)]
    [DataRow(int.MaxValue, 100)]
    [DataRow(0, 150)]
    [DataRow(-1, 150)]
    [DataRow(int.MinValue, 150)]
    public void GetBasicAttackMultiplier_HealthOutsideValidRange_ClampsHealthRatio(int health, int multiplierPercent)
    {
        var strategy = new TestableBerserkerStrategy(new FakeSkillSelector());

        var monster = new DummyMonster
        {
            MaxHealth = 100,
            CurrentHealth = health
        };

        var multiplier = strategy.CalculateMultiplier(monster);

        Assert.AreEqual(multiplierPercent / 100M, multiplier);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GetBasicAttackMultiplier_InvalidMaximumHealth_ThrowsArgumentOutOfRangeException(int maxHealth)
    {
        var strategy = new TestableBerserkerStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { MaxHealth = maxHealth };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => strategy.CalculateMultiplier(monster));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void ExecuteAttack_InvalidMaximumHealth_ThrowsBeforeSelectingSkillOrAttacking(int maxHealth)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new BerserkerStrategy(selector.Object);

        var monster = new DummyMonster { MaxHealth = maxHealth };
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            strategy.ExecuteAttack(CreateCombatContext(monster, player)));

        Assert.AreEqual(0L, player.FinalStandardDamageTaken);
        Assert.AreEqual(0, player.AttackCount);

        selector.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Damage skill execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_ActivatesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(100L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 1.00)]
    [DataRow(70, 1.20)]
    [DataRow(40, 1.35)]
    [DataRow(20, 1.50)]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyBasicAttackMultiplierToSkill(int health,
        double expectedMultiplierValue)
    {
        var expectedMultiplier = (decimal)expectedMultiplierValue;
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        Assert.AreEqual(100L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(expectedMultiplier, selector.LastBasicAttackMultiplier.Value, 0.0001M);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster(ElementType.Fire, 10)
        {
            CurrentHealth = 20
        };

        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(100L, player.FinalStandardDamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(50)]
    [DataRow(100)]
    public void ExecuteAttack_DamageSkillSelected_ActivatesRegardlessOfHealth(int health)
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(100L, player.FinalStandardDamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50)]
    [DataRow(70, 60)]
    [DataRow(40, 68)]
    [DataRow(20, 75)]
    public void ExecuteAttack_DamageSkillNoLongerSelected_FallsBackToHealthBasedBasicAttack(int health,
        int expectedBasicDamage)
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500 };
        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual((long)(100 + expectedBasicDamage), player.FinalStandardDamageTaken);
        Assert.AreEqual(2, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

// -------------------------------------------------------
// Dynamic damage skill selection
// -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 1.00)]
    [DataRow(71, 1.00)]
    [DataRow(70, 1.20)]
    [DataRow(41, 1.20)]
    [DataRow(40, 1.35)]
    [DataRow(21, 1.35)]
    [DataRow(20, 1.50)]
    [DataRow(1, 1.50)]
    public void ExecuteAttack_DamageSelection_PassesCurrentHealthBasedMultiplierToSelector(int health,
        double expectedMultiplierValue)
    {
        var expectedMultiplier = (decimal)expectedMultiplierValue;
        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new BerserkerStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, expectedMultiplier), Times.Once);
        selector.VerifyNoOtherCalls();

        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 1.00, true, 70)]
    [DataRow(70, 1.20, true, 70)]
    [DataRow(40, 1.35, true, 70)]
    [DataRow(20, 1.50, false, 75)]
    public void ExecuteAttack_IncreasingBasicAttackDamage_CanMakeDamageSkillLessDesirable(int health,
        double expectedMultiplierValue, bool expectedSkillActivation, int expectedDamage)
    {
        var expectedMultiplier = (decimal)expectedMultiplierValue;
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, It.IsAny<decimal>()))
            .Returns((IMonster caster, IPlayer _, decimal multiplier) =>
            {
                var basicDamage = (int)Math.Round(caster.AttackPower * multiplier, MidpointRounding.AwayFromZero);
                var skillDamage = damageSkill.CalculateDamagePower(caster);

                return skillDamage > basicDamage ? damageSkill : null;
            });

        var strategy = new BerserkerStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedSkillActivation, damageSkill.Activated);
        Assert.AreEqual(expectedSkillActivation ? 1 : 0, damageSkill.ActivationCount);

        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, expectedMultiplier), Times.Once);

        if (expectedSkillActivation)
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(damageSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [TestMethod]
    public void ExecuteAttack_HealthDecreasesBetweenTurns_TransitionsFromDamageSkillToBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var monster = new DummyMonster { CurrentHealth = 100 };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, 1.00M))
            .Returns(damageSkill);

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, 1.50M))
            .Returns((DummyAttackSkill?)null);

        var strategy = new BerserkerStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        var firstResult = strategy.ExecuteAttack(context);

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70L, player.FinalStandardDamageTaken);

        Assert.IsNotNull(firstResult.SkillResult);
        Assert.AreSame(damageSkill, firstResult.SkillResult.Skill);

        monster.CurrentHealth = 20;

        var secondResult = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(145L, player.FinalStandardDamageTaken);
        Assert.AreEqual(2, player.AttackCount);
        Assert.IsNull(secondResult.SkillResult);

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, 1.00M), Times.Once);
        selector.Verify(s => s.GetHighestDamageSkill(monster, player, 1.50M), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_HealthRecoversBetweenTurns_TransitionsFromBasicAttackToDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var monster = new DummyMonster { CurrentHealth = 20 };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, 1.50M))
            .Returns((DummyAttackSkill?)null);

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, 1.00M))
            .Returns(damageSkill);

        var strategy = new BerserkerStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        var firstResult = strategy.ExecuteAttack(context);

        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(75L, player.FinalStandardDamageTaken);
        Assert.IsNull(firstResult.SkillResult);

        // Simulate healing received from another monster.
        monster.CurrentHealth = 100;

        var secondResult = strategy.ExecuteAttack(context);

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        Assert.AreEqual(145L, player.FinalStandardDamageTaken);
        Assert.AreEqual(2, player.AttackCount);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(damageSkill, secondResult.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100)]
    [DataRow(70)]
    [DataRow(40)]
    [DataRow(20)]
    [DataRow(1)]
    public void ExecuteAttack_RegardlessOfHealth_OnlyEvaluatesRegularDamageSkills(int health)
    {
        var monster = new DummyMonster { CurrentHealth = health };
        var ally = new DummyMonster { CurrentHealth = 1 };

        var player = new DummyPlayer { CurrentHealth = 500 };

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new BerserkerStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, It.IsAny<decimal>()), Times.Once);
        selector.VerifyNoOtherCalls();

        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, ally.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Support skills are ignored
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CriticallyLowHealth_IgnoresSelfHealing()
    {
        var healingSkill = new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.Self,
            Duration = 0
        };

        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, monster.CurrentHealth);
        Assert.AreEqual(75L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelfBuffAvailable_IgnoresBuff(StatType stat)
    {
        var buffSkill = new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.Self
        };

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_PlayerDebuffAvailable_IgnoresDebuff(StatType stat)
    {
        var debuffSkill = new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_CriticallyInjuredAlly_IgnoresAllyHealing(TargetType targetType)
    {
        var healingSkill = new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = targetType,
            Duration = 0
        };

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 1 };

        var selection = new SupportSkillSelection(healingSkill, [ally], 25);
        var selector = new FakeSkillSelector(allyHealingSkill: selection);
        var strategy = new BerserkerStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, ally.CurrentHealth);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_AllyBuffAvailable_IgnoresAllyBuff(TargetType targetType)
    {
        var buffSkill = new DummySupportSkill
        {
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost,
            TargetType = targetType
        };

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster();

        var selection = new SupportSkillSelection(buffSkill, [ally], 75);
        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new BerserkerStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllSupportTypesAvailable_PrioritizesDamageSkill()
    {
        var healingSkill = new DummySupportSkill
        {
            StatAffected = StatType.Health,
            TargetType = TargetType.Self,
            Duration = 0
        };

        var buffSkill = new DummySupportSkill();

        var debuffSkill = new DummySupportSkill
        {
            StatAffected = StatType.Defense,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };

        var allyHealingSkill = new DummySupportSkill
        {
            StatAffected = StatType.Health,
            TargetType = TargetType.SingleAlly,
            Duration = 0
        };

        var allyBuffSkill = new DummySupportSkill
        {
            StatAffected = StatType.Attack,
            TargetType = TargetType.SingleAlly
        };

        var damageSkill = new DummyAttackSkill { Power = 200 };

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            debuffSkill: debuffSkill,
            healingSkill: healingSkill,
            buffSkill: buffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new BerserkerStrategy(selector);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsFalse(allyHealingSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);

        Assert.AreEqual(100L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_OnlySupportSkillsAvailable_PerformsBasicAttack()
    {
        var healingSkill = new DummySupportSkill
        {
            StatAffected = StatType.Health,
            Duration = 0
        };

        var buffSkill = new DummySupportSkill();

        var debuffSkill = new DummySupportSkill
        {
            TargetType = TargetType.SingleEnemy,
            SupportEffect = SupportEffectType.Reduce
        };

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            buffSkill: buffSkill,
            debuffSkill: debuffSkill);

        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 10 };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);

        Assert.AreEqual(75L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Specialized skill selection
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_OnlyUltimateAvailable_DoesNotActivateUltimate()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyBossSkillAvailable_DoesNotActivateBossSkill()
    {
        var bossSkill = new DummyBossSkill();
        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(bossSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyFinishingSkillAvailable_DoesNotUseFinishingSelection()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(finishingSkill.Activated);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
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
public void ExecuteAttack_ElementalBasicAttack_PreservesElementAndPower(ElementType element)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster(element, 10)
    {
        CurrentHealth = 20
    };

    var player = new DummyPlayer { CurrentHealth = 500 };

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual(75L, player.FinalStandardDamageTaken);
    Assert.AreEqual(10M, player.ElementalDamageTaken);
    Assert.AreEqual(element, player.ElementDealt);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100, 50, 10)]
[DataRow(70, 60, 10)]
[DataRow(40, 68, 10)]
[DataRow(20, 75, 10)]
[DataRow(20, 75, 1)]
[DataRow(20, 75, 5)]
[DataRow(20, 75, 20)]
public void ExecuteAttack_ElementalPower_DoesNotReceiveHealthBasedMultiplier(int health, int expectedStandardDamage, int elementalPower)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster(ElementType.Fire, elementalPower)
    {
        CurrentHealth = health
    };

    var player = new DummyPlayer { CurrentHealth = 500 };

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedStandardDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual((decimal)elementalPower, player.ElementalDamageTaken);
    Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100, 50)]
[DataRow(70, 60)]
[DataRow(40, 68)]
[DataRow(20, 75)]
public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage(int health, int expectedDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer { CurrentHealth = 500 };

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual(0M, player.ElementalDamageTaken);
    Assert.IsNull(player.ElementDealt);
    Assert.AreEqual(1, player.AttackCount);
}

    // -------------------------------------------------------
// Active effect interactions
// -------------------------------------------------------

[DataTestMethod]
[DataRow(100, 40)]
[DataRow(70, 50)]
[DataRow(40, 58)]
[DataRow(20, 65)]
public void ExecuteAttack_CorruptedEffect_AppliesAfterHealthBasedMultiplier(int health, int expectedDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer();

    var effect = new ActiveEffect(
        ActiveEffectType.ElementalStatus,
        new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
        power: 10,
        duration: 3,
        sourceCaster: monster);

    monster.ActiveEffectManager.Register(effect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100, 20, 40, 10)]
[DataRow(70, 20, 50, 10)]
[DataRow(40, 20, 58, 10)]
[DataRow(20, 20, 65, 10)]
[DataRow(20, 10, 65, 0)]
[DataRow(20, 5, 65, 0)]
public void ExecuteAttack_CorruptedEffect_ReducesStandardAndElementalDamage(int health, int elementalPower, int expectedStandardDamage, int expectedElementalDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster(ElementType.Fire, elementalPower)
    {
        CurrentHealth = health
    };

    var player = new DummyPlayer { CurrentHealth = 500 };

    var effect = new ActiveEffect(
        ActiveEffectType.ElementalStatus,
        new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
        power: 10,
        duration: 3,
        sourceCaster: monster);

    monster.ActiveEffectManager.Register(effect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedStandardDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
    Assert.AreEqual(1, player.AttackCount);

    if (expectedElementalDamage == 0)
        Assert.IsNull(player.ElementDealt);
    else
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
}

[DataTestMethod]
// Normal Attack boosts
[DataRow(100, SupportEffectType.Boost, 20, 70)]
[DataRow(70, SupportEffectType.Boost, 20, 84)]
[DataRow(40, SupportEffectType.Boost, 20, 95)]
[DataRow(20, SupportEffectType.Boost, 20, 105)]

// Normal Attack reductions
[DataRow(100, SupportEffectType.Reduce, 20, 30)]
[DataRow(70, SupportEffectType.Reduce, 20, 36)]
[DataRow(40, SupportEffectType.Reduce, 20, 41)]
[DataRow(20, SupportEffectType.Reduce, 20, 45)]

// Boosts exceeding the +100% cap
[DataRow(100, SupportEffectType.Boost, 100, 100)]
[DataRow(70, SupportEffectType.Boost, 100, 120)]
[DataRow(40, SupportEffectType.Boost, 100, 135)]
[DataRow(20, SupportEffectType.Boost, 100, 150)]

// Reductions exceeding the -60% cap
[DataRow(100, SupportEffectType.Reduce, 100, 20)]
[DataRow(70, SupportEffectType.Reduce, 100, 24)]
[DataRow(40, SupportEffectType.Reduce, 100, 27)]
[DataRow(20, SupportEffectType.Reduce, 100, 30)]
public void ExecuteAttack_ActiveAttackModifier_AppliesHealthMultiplierToCappedEffectiveAttack(int health, SupportEffectType effectType, int power, int expectedDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var skill = new DummySupportSkill
    {
        StatAffected = StatType.Attack,
        SupportEffect = effectType,
        TargetType = effectType == SupportEffectType.Boost
            ? TargetType.Self
            : TargetType.SingleEnemy
    };

    var effect = new ActiveEffect(
        ActiveEffectType.SupportStatModifier,
        new SupportSkillEffectKey(skill),
        power,
        3,
        sourceCaster: effectType == SupportEffectType.Boost ? monster : player,
        sourceSkill: skill);

    monster.ActiveEffectManager.Register(effect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual((decimal)power, effect.Power);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100, 70)]
[DataRow(70, 84)]
[DataRow(40, 95)]
[DataRow(20, 105)]
public void ExecuteAttack_ActiveMagicBoost_MagicalAttackUsesEffectiveMagic(int health, int expectedDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster
    {
        DamageType = DamageType.Magical,
        CurrentHealth = health
    };

    var player = new DummyPlayer { CurrentHealth = 500 };

    var skill = new DummySupportSkill
    {
        StatAffected = StatType.Magic,
        SupportEffect = SupportEffectType.Boost
    };

    var effect = new ActiveEffect(
        ActiveEffectType.SupportStatModifier,
        new SupportSkillEffectKey(skill),
        power: 20,
        duration: 3,
        sourceCaster: monster,
        sourceSkill: skill);

    monster.ActiveEffectManager.Register(effect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100, 60)]
[DataRow(70, 74)]
[DataRow(40, 85)]
[DataRow(20, 95)]
public void ExecuteAttack_ActiveAttackBoostAndCorruptedEffect_AppliesModifiersInCorrectOrder(int health, int expectedDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var buffSkill = new DummySupportSkill
    {
        StatAffected = StatType.Attack,
        SupportEffect = SupportEffectType.Boost,
        TargetType = TargetType.Self
    };

    var attackBoost = new ActiveEffect(
        ActiveEffectType.SupportStatModifier,
        new SupportSkillEffectKey(buffSkill),
        power: 20,
        duration: 3,
        sourceCaster: monster,
        sourceSkill: buffSkill);

    var corruptedEffect = new ActiveEffect(
        ActiveEffectType.ElementalStatus,
        new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
        power: 10,
        duration: 3,
        sourceCaster: monster);

    monster.ActiveEffectManager.Register(attackBoost);
    monster.ActiveEffectManager.Register(corruptedEffect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    // Apply support modifier, then the health multiplier, then Corrupted. Round only the final damage.
    Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual(1, player.AttackCount);
}

[DataTestMethod]
[DataRow(100)]
[DataRow(70)]
[DataRow(40)]
[DataRow(20)]
public void ExecuteAttack_ActiveAttackBoost_DamageSkillUsesEffectiveAttackWithoutHealthMultiplier(int health)
{
    var damageSkill = new DummyAttackSkill { Power = 200 };
    var strategy = new BerserkerStrategy(new FakeSkillSelector(damageSkill: damageSkill));

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var buffSkill = new DummySupportSkill
    {
        StatAffected = StatType.Attack,
        SupportEffect = SupportEffectType.Boost,
        TargetType = TargetType.Self
    };

    var effect = new ActiveEffect(
        ActiveEffectType.SupportStatModifier,
        new SupportSkillEffectKey(buffSkill),
        power: 20,
        duration: 3,
        sourceCaster: monster,
        sourceSkill: buffSkill);

    monster.ActiveEffectManager.Register(effect);

    strategy.ExecuteAttack(CreateCombatContext(monster, player));

    // (50 + 20) * 200% = 140 at every health tier.
    Assert.IsTrue(damageSkill.Activated);
    Assert.AreEqual(140L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1, player.AttackCount);
}

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 51, 50, false)]
    [DataRow(100, 50, 50, true)]
    [DataRow(70, 61, 60, false)]
    [DataRow(70, 60, 60, true)]
    [DataRow(40, 69, 68, false)]
    [DataRow(40, 68, 68, true)]
    [DataRow(20, 76, 75, false)]
    [DataRow(20, 75, 75, true)]
    public void ExecuteAttack_BasicAttack_PreservesTargetDeathResultAtEachHealthTier(int monsterHealth, int playerHealth, int expectedDamage, bool expectedDeath)
    {
        var strategy = new BerserkerStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = monsterHealth };
        var player = new DummyPlayer { CurrentHealth = playerHealth };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedDeath, result.TargetDied);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(playerHealth - expectedDamage, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new BerserkerStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
// Repeated execution and changing health
// -------------------------------------------------------

[DataTestMethod]
[DataRow(100, 150)]
[DataRow(70, 180)]
[DataRow(40, 204)]
[DataRow(20, 225)]
public void ExecuteAttack_RepeatedExecutionsAtSameHealth_PerformsOneAttackPerExecution(int health, int expectedTotalDamage)
{
    var strategy = new BerserkerStrategy(new FakeSkillSelector());

    var monster = new DummyMonster { CurrentHealth = health };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var context = CreateCombatContext(monster, player);

    strategy.ExecuteAttack(context);
    strategy.ExecuteAttack(context);
    strategy.ExecuteAttack(context);

    Assert.AreEqual(health == 40 ? 202.5M : (decimal)expectedTotalDamage, player.DamageTaken);
    Assert.AreEqual((long)expectedTotalDamage, player.FinalStandardDamageTaken);
    Assert.AreEqual(3, player.AttackCount);
    Assert.AreEqual(500 - expectedTotalDamage, player.CurrentHealth);
    Assert.AreEqual(health, monster.CurrentHealth);
}

[TestMethod]
public void ExecuteAttack_HealthDecreasesAcrossAllTiers_IncreasesDamageEachTurn()
{
    var selector = new FakeSkillSelector();
    var strategy = new BerserkerStrategy(selector);

    var monster = new DummyMonster { CurrentHealth = 100 };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var context = CreateCombatContext(monster, player);

    strategy.ExecuteAttack(context);

    Assert.AreEqual(50L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.00M, selector.LastBasicAttackMultiplier!.Value, 0.0001M);

    monster.CurrentHealth = 70;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(110L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.20M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    monster.CurrentHealth = 40;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(178L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.35M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    monster.CurrentHealth = 20;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(253L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.50M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    Assert.AreEqual(4, player.AttackCount);
    Assert.AreEqual(247, player.CurrentHealth);
}

[TestMethod]
public void ExecuteAttack_HealthRecoversAcrossAllTiers_DecreasesDamageEachTurn()
{
    var selector = new FakeSkillSelector();
    var strategy = new BerserkerStrategy(selector);

    var monster = new DummyMonster { CurrentHealth = 20 };
    var player = new DummyPlayer { CurrentHealth = 500 };

    var context = CreateCombatContext(monster, player);

    strategy.ExecuteAttack(context);

    Assert.AreEqual(75L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.50M, selector.LastBasicAttackMultiplier!.Value, 0.0001M);

    monster.CurrentHealth = 40;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(143L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.35M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    monster.CurrentHealth = 70;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(203L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.20M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    monster.CurrentHealth = 100;

    strategy.ExecuteAttack(context);

    Assert.AreEqual(253L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.00M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    Assert.AreEqual(4, player.AttackCount);
    Assert.AreEqual(247, player.CurrentHealth);
}

[TestMethod]
public void ExecuteAttack_MaximumHealthChanges_RecalculatesHealthRatio()
{
    var selector = new FakeSkillSelector();
    var strategy = new BerserkerStrategy(selector);

    var monster = new DummyMonster
    {
        CurrentHealth = 50,
        MaxHealth = 100
    };

    var player = new DummyPlayer { CurrentHealth = 500 };
    var context = CreateCombatContext(monster, player);

    strategy.ExecuteAttack(context);

    Assert.AreEqual(60L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.20M, selector.LastBasicAttackMultiplier!.Value, 0.0001M);

    monster.MaxHealth = 250;

    strategy.ExecuteAttack(context);

    // Current health is now 50 / 250 = 20%.
    Assert.AreEqual(135L, player.FinalStandardDamageTaken);
    Assert.AreEqual(1.50M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    Assert.AreEqual(2, player.AttackCount);
}

[TestMethod]
public void ExecuteAttack_SharedStrategyInstance_CalculatesMultiplierIndependentlyForEachMonster()
{
    var selector = new FakeSkillSelector();
    var strategy = new BerserkerStrategy(selector);

    var firstMonster = new DummyMonster { CurrentHealth = 20 };
    var secondMonster = new DummyMonster { CurrentHealth = 100 };

    var firstPlayer = new DummyPlayer { CurrentHealth = 500 };
    var secondPlayer = new DummyPlayer { CurrentHealth = 500 };

    strategy.ExecuteAttack(CreateCombatContext(firstMonster, firstPlayer));

    Assert.AreEqual(75L, firstPlayer.FinalStandardDamageTaken);
    Assert.AreEqual(1.50M, selector.LastBasicAttackMultiplier!.Value, 0.0001M);

    strategy.ExecuteAttack(CreateCombatContext(secondMonster, secondPlayer));

    Assert.AreEqual(50L, secondPlayer.FinalStandardDamageTaken);
    Assert.AreEqual(1.00M, selector.LastBasicAttackMultiplier.Value, 0.0001M);

    Assert.AreEqual(1, firstPlayer.AttackCount);
    Assert.AreEqual(1, secondPlayer.AttackCount);
}

    [DataTestMethod]
    [DataRow(40, true, 70)]
    [DataRow(20, false, 75)]
    public void ExecuteAttack_RealSelector_HealthTierChangesWhetherDamageSkillIsWorthUsing(int health, bool usesSkill, int expectedDamage)
    {
        var skill = CreateReadyDamageSkill(140);
        var monster = new DummyMonster { CurrentHealth = health, Skills = [skill] };
        var player = CreateCombatPlayer();

        var result = new BerserkerStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);
        Assert.AreEqual(500 - expectedDamage, player.CurrentHealth);
        Assert.AreEqual(usesSkill, skill.IsOnCooldown);
        if (usesSkill)
            Assert.AreSame(skill, result.SkillResult!.Skill);
        else
            Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_EqualRoundedDamagePrefersBasicAttack()
    {
        var skill = CreateReadyDamageSkill(135);
        var monster = new DummyMonster { CurrentHealth = 40, Skills = [skill] };
        var player = CreateCombatPlayer();

        var result = new BerserkerStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(67.5M, result.IncomingStandardDamage);
        Assert.AreEqual(68, result.FinalStandardDamage);
        Assert.IsNull(result.SkillResult);
        Assert.IsFalse(skill.IsOnCooldown);
        Assert.AreEqual(432, player.CurrentHealth);
    }

    [TestMethod]
    public void ExecuteAttack_CorruptedFractionalPower_AppliesAfterMultiplierBeforeMitigationAndRounding()
    {
        var monster = new DummyMonster { CurrentHealth = 40 };
        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 0.25M, duration: 3));
        var player = CreateCombatPlayer(defense: 0.5M);

        var result = new BerserkerStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(67.25M, result.IncomingStandardDamage);
        Assert.AreEqual(67, result.FinalStandardDamage);
        Assert.AreEqual(433, player.CurrentHealth);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_SkillCooldownForcesHealthScaledBasicAttack()
    {
        var skill = CreateReadyDamageSkill(150);
        var monster = new DummyMonster { CurrentHealth = 40, Skills = [skill] };
        var player = CreateCombatPlayer();
        var strategy = new BerserkerStrategy(new MonsterSkillSelector());
        var context = CreateCombatContext(monster, player);

        var first = strategy.ExecuteAttack(context);
        var second = strategy.ExecuteAttack(context);

        Assert.AreSame(skill, first.SkillResult!.Skill);
        Assert.AreEqual(75, first.FinalStandardDamage);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.IsNull(second.SkillResult);
        Assert.AreEqual(67.5M, second.IncomingStandardDamage);
        Assert.AreEqual(68, second.FinalStandardDamage);
        Assert.AreEqual(357, player.CurrentHealth);
    }

    [TestMethod]
    public void ExecuteAttack_BasicAttackDodged_PreservesHealthAndDoesNotApplyElementalEffects()
    {
        var monster = new DummyMonster(ElementType.Fire, 10) { CurrentHealth = 20 };
        var player = CreateCombatPlayer(dodgeRoll: 0);
        player.DodgeChance = 0.2M;

        var result = new BerserkerStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.IsDodged);
        Assert.AreEqual(75M, result.IncomingStandardDamage);
        Assert.AreEqual(10M, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(500, player.CurrentHealth);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.IsNull(result.SkillResult);
    }

    private static Player CreateCombatPlayer(int health = 500, decimal defense = 0M, double dodgeRoll = 0.99)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(dodgeRoll);
        return new Player(random.Object)
        {
            Name = "Combat Target",
            CurrentHealth = health,
            MaxHealth = health,
            DodgeChance = 0M,
            Archetype = new Archetype { DefenseBonus = defense }
        };
    }

    private static MartialSkill CreateReadyDamageSkill(int power)
    {
        return new MartialSkill
        {
            Name = "Power Strike", Power = power, RequiredLevel = 1,
            DamageType = DamageType.Martial, TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic, Cooldown = 3, ElapsedTime = 3
        };
    }
}