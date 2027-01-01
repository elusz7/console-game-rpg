using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class BossStrategyTests
{
    private Mock<IRandomProvider> _randomMock = null!;

    [TestInitialize]
    public void Setup()
    {
        _randomMock = new Mock<IRandomProvider>();
        _randomMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private BossStrategy CreateStrategy(FakeSkillSelector selector)
    {
        return new BossStrategy(selector, _randomMock.Object);
    }

    private static DummySupportSkill CreateHealingSkill(TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target,
            Duration = 0
        };
    }

    private static DummySupportSkill CreateBuffSkill(StatType stat = StatType.Attack, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat = StatType.Attack)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new BossStrategy(null!, _randomMock.Object));
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new BossStrategy(new FakeSkillSelector(), null!));
    }

    [TestMethod]
    public void Constructor_WithoutRandomProvider_CreatesUsableStrategy()
    {
        var selector = new FakeSkillSelector();
        var strategy = new BossStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = CreateStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = CreateStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);
        var monster = new DummyBossMonster(selector);

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(100, monster.CurrentHealth);
    }

    // -------------------------------------------------------
    // Boss signature skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_BossSkillAvailable_ActivatesBossSkill()
    {
        var bossSkill = new DummyBossSkill { Power = 300 };
        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(bossSkill.Activated);
        Assert.AreEqual(1, bossSkill.ActivationCount);
        Assert.AreSame(monster, bossSkill.LastCaster);
        Assert.AreSame(player, bossSkill.LastTarget);

        Assert.AreEqual(150M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(bossSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_BossSkillAndUltimateAvailable_PrioritizesBossSkill()
    {
        var bossSkill = new DummyBossSkill();
        var ultimateSkill = new DummyUltimateSkill();

        var selector = new FakeSkillSelector(bossSkill: bossSkill, ultimateSkill: ultimateSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(bossSkill.Activated);
        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_BossSkillAvailableAtCriticalHealth_PrioritizesBossSkillOverHealing()
    {
        var bossSkill = new DummyBossSkill();
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(bossSkill: bossSkill, healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 1 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(bossSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_BossSkillAvailable_DoesNotEvaluateRandomSupport()
    {
        var bossSkill = new DummyBossSkill();
        var buffSkill = CreateBuffSkill();

        var selector = new FakeSkillSelector(bossSkill: bossSkill, buffSkill: buffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(bossSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_BossSkillActivated_DoesNotPerformAdditionalBasicAttack()
    {
        var bossSkill = new DummyBossSkill { Power = 300 };
        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Fire,
            ElementalPower = 10
        };

        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };
        var expectedDamage = bossSkill.CalculateDamagePower(monster);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1, 150.0, 150)]
    [DataRow(2, 180.0, 180)]
    [DataRow(3, 217.5, 218)]
    public void ExecuteAttack_BossSkillPhase_UsesPhaseAdjustedDamage(int phase, double expectedRawDamage, int expectedFinalDamage)
    {
        var bossSkill = new DummyBossSkill
        {
            Power = 300,
            Phase = phase
        };

        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedRawDamage, player.DamageTaken);
        Assert.AreEqual((long)expectedFinalDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual((decimal)expectedRawDamage, result.IncomingStandardDamage);
        Assert.AreEqual(expectedFinalDamage, result.FinalStandardDamage);
        Assert.AreEqual(500 - expectedFinalDamage, player.CurrentHealth);

        Assert.AreEqual(1, player.AttackCount);
        Assert.AreEqual(1, bossSkill.ActivationCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(bossSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Ultimate skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoBossSkill_UsesAvailableUltimate()
    {
        var ultimateSkill = new DummyUltimateSkill { Power = 250 };
        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreSame(monster, ultimateSkill.LastCaster);
        Assert.AreSame(player, ultimateSkill.LastTarget);

        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateAvailable_PrioritizesUltimateOverEmergencyHealing()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill, healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 1 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateAvailable_PrioritizesUltimateOverSupportAndDamage()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            ultimateSkill: ultimateSkill,
            buffSkill: buffSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateActivated_DoesNotPerformAdditionalBasicAttack()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Lightning,
            ElementalPower = 10
        };

        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };
        var expectedDamage = ultimateSkill.CalculateDamagePower(monster);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Emergency self-healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CriticalHealth_UsesEmergencySelfHealing()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 20 };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(29, true)]
    [DataRow(30, true)]
    [DataRow(31, false)]
    [DataRow(50, false)]
    [DataRow(65, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_ControlsPriorityOverDamage(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(expectedHealing ? 50M : 100M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(59, true)]
    [DataRow(60, true)]
    [DataRow(61, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingAvailable_PrioritizesSelfOverAllyHealing()
    {
        var healingSkill = CreateHealingSkill();
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 20 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(allyHealingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingUnavailable_FallsBackToAllyHealing()
    {
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 10 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHealingSkill.Activated);
        Assert.AreSame(ally, allyHealingSkill.LastSingleTarget);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_InjuredAlly_UsesSingleAllyHealing()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingAvailable_TargetsSelectedAllies()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 30 };
        var second = new DummyMonster { CurrentHealth = 80 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 45));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(30, true)]
    [DataRow(59, true)]
    [DataRow(60, true)]
    [DataRow(61, false)]
    [DataRow(80, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverRandomSupport()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill();
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Random self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelfBuffAvailable_ActivatesSelectedBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);

        _randomMock.Verify(r => r.Next(1), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Random player debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_PlayerDebuffAvailable_TargetsPlayer(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);
        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);

        _randomMock.Verify(r => r.Next(1), Times.Once);
    }

    // -------------------------------------------------------
    // Random ally buffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_SingleAllyBuffAvailable_TargetsSelectedAlly()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);

        _randomMock.Verify(r => r.Next(1), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffAvailable_TargetsAllSelectedRecipients()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Deterministic randomized support selection
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, true, false, false)]
    [DataRow(1, false, true, false)]
    [DataRow(2, false, false, true)]
    public void ExecuteAttack_MultipleSupportCandidates_ActivatesRandomlySelectedCandidate(
        int selectedIndex,
        bool expectedBuff,
        bool expectedDebuff,
        bool expectedAllyBuff)
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var allyBuffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75));

        _randomMock.Setup(r => r.Next(3)).Returns(selectedIndex);

        var strategy = CreateStrategy(selector);
        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedBuff, buffSkill.Activated);
        Assert.AreEqual(expectedDebuff, debuffSkill.Activated);
        Assert.AreEqual(expectedAllyBuff, allyBuffSkill.Activated);

        var totalActivations = buffSkill.ActivationCount
                               + debuffSkill.ActivationCount
                               + allyBuffSkill.ActivationCount;

        Assert.AreEqual(1, totalActivations);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);

        var expectedSkill = selectedIndex switch
        {
            0 => buffSkill,
            1 => debuffSkill,
            2 => allyBuffSkill,
            _ => throw new ArgumentOutOfRangeException(nameof(selectedIndex))
        };

        Assert.AreSame(expectedSkill, result.SkillResult.Skill);

        _randomMock.Verify(r => r.Next(3), Times.Once);
        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_SupportCandidatesFromDifferentStats_AreIncludedInRandomPool()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Speed);
        var allyBuffSkill = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75));

        // Candidate order: Attack buff, ally resistance buff , Speed debuff.
        _randomMock.Setup(r => r.Next(3)).Returns(2);

        var strategy = CreateStrategy(selector);
        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);
        Assert.IsTrue(debuffSkill.Activated);

        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(1, player.AttackCount);

        _randomMock.Verify(r => r.Next(3), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_NoSupportCandidates_DoesNotInvokeRandomProvider()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_HealingAboveThreshold_IsNotIncludedInRandomPool()
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            buffSkill: buffSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 100 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        _randomMock.Verify(r => r.Next(1), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_RandomSupportSelected_DoesNotEvaluateDamageSkill()
    {
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
    }

    // -------------------------------------------------------
    // Regular damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillActivated_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Fire,
            ElementalPower = 10
        };

        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverSecondaryHealing()
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            healingSkill: healingSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesDefaultBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1.0M, selector.LastBasicAttackMultiplier.Value);
    }

    // -------------------------------------------------------
    // Secondary self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(31, true)]
    [DataRow(40, true)]
    [DataRow(50, true)]
    [DataRow(64, true)]
    [DataRow(65, true)]
    [DataRow(66, false)]
    [DataRow(75, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = health };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedHealing)
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(129, true)]
    [DataRow(130, true)]
    [DataRow(131, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryHealingAvailable_PrioritizesRandomSupport()
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            buffSkill: buffSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryHealingSelected_DamageSelectionWasAttemptedFirst()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1.0M, selector.LastBasicAttackMultiplier.Value);

        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsBasicAttack()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(30)]
    [DataRow(50)]
    [DataRow(65)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_BasicAttackHasNoHealthRestriction(int health)
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesNormalBasicAttackMultiplier(DamageType damageType)
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector) { DamageType = damageType };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyFinishingSkillAvailable_DoesNotUseAssassinSelection()
    {
        var finishingSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(finishingSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
    }

    // -------------------------------------------------------
    // Full action priority
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var bossSkill = new DummyBossSkill();
        var ultimateSkill = new DummyUltimateSkill();
        var healingSkill = CreateHealingSkill();
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            bossSkill: expectedPriority == 0 ? bossSkill : null,
            ultimateSkill: expectedPriority <= 1 ? ultimateSkill : null,
            healingSkill: expectedPriority <= 6 ? healingSkill : null,
            allyHealingSkill: expectedPriority <= 3
                ? new SupportSkillSelection(allyHealingSkill, [ally], 25)
                : null,
            buffSkill: expectedPriority <= 4 ? buffSkill : null,
            damageSkill: expectedPriority <= 5 ? damageSkill : null);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            CurrentHealth = expectedPriority <= 2 ? 20 : 50
        };

        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedPriority == 0, bossSkill.Activated);
        Assert.AreEqual(expectedPriority == 1, ultimateSkill.Activated);
        Assert.AreEqual(expectedPriority is 2 or 6, healingSkill.Activated);
        Assert.AreEqual(expectedPriority == 3, allyHealingSkill.Activated);
        Assert.AreEqual(expectedPriority == 4, buffSkill.Activated);
        Assert.AreEqual(expectedPriority == 5, damageSkill.Activated);

        Assert.AreEqual(1, player.AttackCount);

        var totalActivations = bossSkill.ActivationCount
                               + ultimateSkill.ActivationCount
                               + healingSkill.ActivationCount
                               + allyHealingSkill.ActivationCount
                               + buffSkill.ActivationCount
                               + damageSkill.ActivationCount;

        Assert.AreEqual(expectedPriority == 7 ? 0 : 1, totalActivations);

        if (expectedPriority == 7)
            Assert.IsNull(result.SkillResult);
        else
            Assert.IsNotNull(result.SkillResult);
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
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = element,
            ElementalPower = 10
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Ice,
            ElementalPower = 4
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(4M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_PlayerDebuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill();
        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Abyssal,
            ElementalPower = 8
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Abyssal, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            CurrentHealth = 20,
            AttackElement = ElementType.Nature,
            ElementalPower = 7
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Radiance,
            ElementalPower = 10
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CorruptedEffect_ReducesStandardAndElementalDamage()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector)
        {
            AttackElement = ElementType.Fire,
            ElementalPower = 20
        };

        var player = new DummyPlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(40M, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 70)]
    [DataRow(SupportEffectType.Boost, 100, 100)]
    [DataRow(SupportEffectType.Reduce, 20, 30)]
    [DataRow(SupportEffectType.Reduce, 100, 20)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(
        SupportEffectType effectType,
        int power,
        int expectedDamage)
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var skill = new DummySupportSkill
        {
            StatAffected = StatType.Attack,
            SupportEffect = effectType
        };

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            3,
            sourceCaster: monster,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_ReturnsTargetDiedFalse()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 100 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(50, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var selector = new FakeSkillSelector();
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBossSkill_PreservesTargetDiedAndSkillResult()
    {
        var bossSkill = new DummyBossSkill();
        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(bossSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(bossSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalUltimate_PreservesTargetDiedAndSkillResult()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill();
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 100, CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_PreviouslyAvailableBossSkillUnavailable_FallsBackToUltimate()
    {
        var bossSkill = new DummyBossSkill();
        var ultimateSkill = new DummyUltimateSkill();

        var selector = new FakeSkillSelector(
            bossSkill: bossSkill,
            ultimateSkill: ultimateSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 1000, CurrentHealth = 1000 };
        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.SignatureSkill = null;

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, bossSkill.ActivationCount);
        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreEqual(275M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var bossSkill = new DummyBossSkill();
        var ultimateSkill = new DummyUltimateSkill();
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            bossSkill: bossSkill,
            ultimateSkill: ultimateSkill,
            buffSkill: buffSkill,
            damageSkill: damageSkill);

        var strategy = CreateStrategy(selector);

        var monster = new DummyBossMonster(selector);
        var player = new DummyPlayer { MaxHealth = 1000, CurrentHealth = 1000 };
        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.SignatureSkill = null;
        strategy.ExecuteAttack(context);

        selector.Ultimate = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, bossSkill.ActivationCount);
        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Signature: 150
        // Ultimate: 125
        // Support follow-up: 50
        // Damage skill: 100
        // Basic attack: 50
        Assert.AreEqual(475M, player.DamageTaken);
        Assert.AreEqual(5, player.AttackCount);
        Assert.AreEqual(525, player.CurrentHealth);
    }
}