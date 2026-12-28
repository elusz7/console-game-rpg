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
public class DefensiveStrategyTests
{
    private const decimal ExpectedMultiplier = 0.8M;
    private const decimal ExpectedBasicDamage = 40M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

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

    private static DummySupportSkill CreateBuffSkill(StatType stat, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };
    }

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayer(int attack = 50, int magic = 25, int health = 500)
    {
        var recorder = new DummyPlayer { CurrentHealth = health, MaxHealth = health };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        player.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);

        player.SetupSet(p => p.CurrentHealth = It.IsAny<int>())
            .Callback<int>(value => recorder.CurrentHealth = value);

        player.Setup(p => p.GetStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetStat(StatType.Magic)).Returns(magic);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => (decimal)recorder.CurrentHealth);

        player.Setup(p => p.GetBaseStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetBaseStat(StatType.Magic)).Returns(magic);

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return (player.Object, recorder);
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new DefensiveStrategy(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, player.AttackCount);
        Assert.AreEqual(0M, player.DamageTaken);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
    }

    // -------------------------------------------------------
    // Emergency self-healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CriticalHealth_UsesEmergencyHealing()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 20 };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(34, true)]
    [DataRow(35, true)]
    [DataRow(36, false)]
    [DataRow(50, false)]
    [DataRow(80, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_ControlsPriorityOverDefensiveBuff(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(healingSkill: healingSkill, buffSkill: buffSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = health,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(69, true)]
    [DataRow(70, true)]
    [DataRow(71, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(healingSkill: healingSkill, buffSkill: buffSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingAvailable_PrioritizesHealingOverOffensiveDebuff()
    {
        var healingSkill = CreateHealingSkill();
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(healingSkill: healingSkill, debuffSkill: debuffSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 10 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingAvailable_PrioritizesSelfOverAllyHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 20 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingUnavailable_FallsBackToDefensiveBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster
        {
            CurrentHealth = 1,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Adaptive defensive self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(true, StatType.Defense)]
    [DataRow(false, StatType.Resistance)]
    public void ExecuteAttack_IncomingDamageHistory_PrioritizesMatchingDefensiveBuff(bool tookMoreMartial, StatType expectedStat)
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Defense))
            .Returns(defenseBuff);

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Resistance))
            .Returns(resistanceBuff);

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceBuff.Activated);

        var selectedSkill = expectedStat == StatType.Defense ? defenseBuff : resistanceBuff;

        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.IsNull(selectedSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetBuffSkill(monster, expectedStat), Times.Once);
    }

    [DataTestMethod]
    [DataRow(true, StatType.Resistance)]
    [DataRow(false, StatType.Defense)]
    public void ExecuteAttack_PreferredDefensiveBuffUnavailable_UsesAlternativeDefensiveBuff(bool tookMoreMartial, StatType availableStat)
    {
        var buffSkill = CreateBuffSkill(availableStat);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(35)]
    [DataRow(36)]
    [DataRow(80)]
    [DataRow(100)]
    public void ExecuteAttack_DefensiveBuffAvailable_HasNoHealthRestriction(int health)
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster
        {
            CurrentHealth = health,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveBuffAvailable_PrioritizesBuffOverOffensiveDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(buffSkill: buffSkill, debuffSkill: debuffSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = true };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveBuffAvailable_PrioritizesBuffOverSecondaryHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(buffSkill: buffSkill, healingSkill: healingSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 50,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_PrioritizesSelfOverAllyBuff()
    {
        var selfBuff = CreateBuffSkill(StatType.Defense);
        var allyBuff = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = true };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfBuff.Activated);
        Assert.IsFalse(allyBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonDefensiveSelfBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Offensive stat reduction
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 50, StatType.Attack)]
    [DataRow(50, 100, StatType.Magic)]
    [DataRow(100, 100, StatType.Attack)]
    public void ExecuteAttack_PlayerOffensiveStats_PrioritizesDominantOffensiveStat(int attack, int magic, StatType expectedStat)
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Attack))
            .Returns(attackDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Magic))
            .Returns(magicDebuff);

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack, magic);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Attack, attackDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Magic, magicDebuff.Activated);

        var selectedSkill = expectedStat == StatType.Attack ? attackDebuff : magicDebuff;

        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.AreSame(player, selectedSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Magic)]
    [DataRow(50, 100, StatType.Attack)]
    public void ExecuteAttack_PreferredOffensiveDebuffUnavailable_UsesAlternativeOffensiveDebuff(int attack, int magic, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack, magic);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverSecondaryHealing()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, healingSkill: healingSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonOffensiveDebuffAvailable_DoesNotActivateDebuff(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Secondary self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(36, true)]
    [DataRow(50, true)]
    [DataRow(79, true)]
    [DataRow(80, true)]
    [DataRow(81, false)]
    [DataRow(90, false)]
    [DataRow(99, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new DefensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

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
    [DataRow(159, true)]
    [DataRow(160, true)]
    [DataRow(161, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new DefensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryHealingAvailable_PrioritizesHealingOverAllyHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 80 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryHealingAvailable_PrioritizesHealingOverDamageSkill()
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill, damageSkill: damageSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 80 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AboveSecondaryHealingThreshold_UsesDamageSkillInstead()
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(healingSkill: healingSkill, damageSkill: damageSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 81 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_HealingSelected_RequestsMissingHealth()
    {
        var healingSkill = CreateHealingSkill();

        var selector = new Mock<IMonsterSkillSelector>();

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = 150
        };

        selector.Setup(s => s.GetHealingSkill(monster, 50M))
            .Returns(healingSkill);

        var strategy = new DefensiveStrategy(selector.Object);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);

        selector.Verify(s => s.GetHealingSkill(monster, 50M), Times.Once);

        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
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

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(119, true)]
    [DataRow(120, true)]
    [DataRow(121, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SingleAllyHealingSelected_TargetsCorrectAlly()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingSelected_TargetsSelectedAllies()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 40 };
        var second = new DummyMonster { CurrentHealth = 80 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 45));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverDefensiveAllyBuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 60 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverDamageSkill()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Defensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense, TargetType.SingleAlly)]
    [DataRow(StatType.Resistance, TargetType.SingleAlly)]
    [DataRow(StatType.Defense, TargetType.AllAllies)]
    [DataRow(StatType.Resistance, TargetType.AllAllies)]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_TargetsSelectedAlly(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);

        if (targetType == TargetType.SingleAlly)
        {
            Assert.AreSame(ally, buffSkill.LastSingleTarget);
            Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);
        }
        else
        {
            Assert.IsNull(buffSkill.LastSingleTarget);
            Assert.AreSame(ally, buffSkill.LastMultipleTargets.Single());
        }

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveGroupBuffAvailable_TargetsAllSelectedRecipients()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Defense)]
    [DataRow(50, 100, StatType.Resistance)]
    public void ExecuteAttack_MultipleDefensiveAllyBuffs_SelectsHighestBenefit(int defenseBenefit, int resistanceBenefit, StatType expectedStat)
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Defense, null, 1))
            .Returns(new SupportSkillSelection(defenseBuff, [ally], defenseBenefit));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Resistance, null, 1))
            .Returns(new SupportSkillSelection(resistanceBuff, [ally], resistanceBenefit));

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffsHaveEqualBenefit_PrefersShorterCooldown()
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        defenseBuff.Cooldown = 8;

        var resistanceBuff = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);
        resistanceBuff.Cooldown = 5;

        var ally = new DummyMonster();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Defense, null, 1))
            .Returns(new SupportSkillSelection(defenseBuff, [ally], 75));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Resistance, null, 1))
            .Returns(new SupportSkillSelection(resistanceBuff, [ally], 75));

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(defenseBuff.Activated);
        Assert.IsTrue(resistanceBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonDefensiveAllyBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(70M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyDefensiveMultiplier()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new DefensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(100M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new DefensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster(ElementType.Fire, 10);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70M, recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesDefensiveBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, _) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(ExpectedMultiplier, selector.LastBasicAttackMultiplier.Value);
    }

    // -------------------------------------------------------
    // Complete action priority chain
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var selfHeal = CreateHealingSkill();
        var selfBuff = CreateBuffSkill(StatType.Defense);
        var debuff = CreateDebuffSkill(StatType.Attack);
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var allyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var ally = new DummyMonster { CurrentHealth = 20 };

        var monster = new DummyMonster
        {
            CurrentHealth = expectedPriority == 1 ? 20 : 50,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();
        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetHealingSkill(monster, It.IsAny<decimal>()))
                .Returns(selfHeal);
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Defense))
                .Returns(selfBuff);
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack))
                .Returns(debuff);
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.60M))
                .Returns(new SupportSkillSelection(allyHeal, [ally], 25));
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
                .Returns(new SupportSkillSelection(allyBuff, [ally], 75));
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        var strategy = new DefensiveStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority is 1 or 4, selfHeal.Activated);
        Assert.AreEqual(expectedPriority == 2, selfBuff.Activated);
        Assert.AreEqual(expectedPriority == 3, debuff.Activated);
        Assert.AreEqual(expectedPriority == 5, allyHeal.Activated);
        Assert.AreEqual(expectedPriority == 6, allyBuff.Activated);
        Assert.AreEqual(expectedPriority == 7, damageSkill.Activated);

        var totalActivations = selfHeal.ActivationCount
                               + selfBuff.ActivationCount
                               + debuff.ActivationCount
                               + allyHeal.ActivationCount
                               + allyBuff.ActivationCount
                               + damageSkill.ActivationCount;

        Assert.AreEqual(expectedPriority == 8 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 7 ? 70M : ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        if (expectedPriority == 8)
            Assert.IsNull(result.SkillResult);
        else
            Assert.IsNotNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsReducedBasicAttack()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10, 8)]
    [DataRow(20, 16)]
    [DataRow(33, 26)]
    [DataRow(50, 40)]
    [DataRow(75, 60)]
    [DataRow(100, 80)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, recorder.DamageTaken);
        Assert.AreEqual((long)expectedDamage, recorder.FinalStandardDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(35)]
    [DataRow(50)]
    [DataRow(80)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Specialized skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_OnlySpecializedSkillsAvailable_PerformsBasicAttack()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var bossSkill = new DummyBossSkill();
        var finishingSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            ultimateSkill: ultimateSkill,
            bossSkill: bossSkill,
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 20);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.IsFalse(bossSkill.Activated);
        Assert.IsFalse(finishingSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNull(result.SkillResult);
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
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 5);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(5M, recorder.ElementalDamageTaken);
        Assert.AreEqual(element, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.IsNull(recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void ExecuteAttack_ElementalPower_DoesNotReceiveDefensiveMultiplier(int elementalPower)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)elementalPower, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new DefensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster(ElementType.Nature, 7)
        {
            CurrentHealth = 80
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(7M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster(ElementType.Ice, 4)
        {
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(4M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster(ElementType.Lightning, 6);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(6M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster(ElementType.Radiance, 8);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(8M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster(ElementType.Ice, 8);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(8M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterDefensiveMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(30M, recorder.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(recorder.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, recorder.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 56)]
    [DataRow(SupportEffectType.Boost, 100, 80)]
    [DataRow(SupportEffectType.Reduce, 20, 24)]
    [DataRow(SupportEffectType.Reduce, 100, 16)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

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
            sourceCaster: monster,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(60, recorder.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new DefensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 40);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new DefensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 50);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new DefensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { TookMoreMartial = true };
        var (player, recorder) = CreatePlayer(health: 40);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and adaptation
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_IncomingDamageHistoryChanges_AdaptsDefensiveBuffSelection()
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Defense))
            .Returns(defenseBuff);

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Resistance))
            .Returns(resistanceBuff);

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster { TookMoreMartial = true };
        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        monster.TookMoreMartial = false;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, defenseBuff.ActivationCount);
        Assert.AreEqual(1, resistanceBuff.ActivationCount);

        Assert.AreEqual(80M, recorder.DamageTaken);
        Assert.AreEqual(2, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_PlayerOffensiveStatsChange_AdaptsDebuffSelection()
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Attack))
            .Returns(attackDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Magic))
            .Returns(magicDebuff);

        var strategy = new DefensiveStrategy(selector.Object);

        var monster = new DummyMonster();

        var (martialPlayer, martialRecorder) = CreatePlayer(attack: 100, magic: 25);
        var (magicalPlayer, magicalRecorder) = CreatePlayer(attack: 25, magic: 100);

        strategy.ExecuteAttack(CreateCombatContext(monster, martialPlayer));
        strategy.ExecuteAttack(CreateCombatContext(monster, magicalPlayer));

        Assert.AreEqual(1, attackDebuff.ActivationCount);
        Assert.AreEqual(1, magicDebuff.ActivationCount);

        Assert.AreSame(martialPlayer, attackDebuff.LastSingleTarget);
        Assert.AreSame(magicalPlayer, magicDebuff.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, martialRecorder.DamageTaken);
        Assert.AreEqual(ExpectedBasicDamage, magicalRecorder.DamageTaken);

        Assert.AreEqual(1, martialRecorder.AttackCount);
        Assert.AreEqual(1, magicalRecorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            debuffSkill: debuffSkill,
            healingSkill: healingSkill,
            damageSkill: damageSkill);

        var strategy = new DefensiveStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 50,
            TookMoreMartial = true
        };

        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.HealingSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Defensive buff follow-up: 40
        // Offensive debuff follow-up: 40
        // Secondary healing follow-up: 40
        // Damage skill: 70
        // Basic attack: 40
        Assert.AreEqual(230M, recorder.DamageTaken);
        Assert.AreEqual(5, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }
}