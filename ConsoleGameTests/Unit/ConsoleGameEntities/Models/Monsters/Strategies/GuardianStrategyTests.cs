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
public class GuardianStrategyTests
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

    private static DummyPlayer CreatePlayer(int health = 500)
    {
        return new DummyPlayer
        {
            MaxHealth = 500,
            CurrentHealth = health
        };
    }

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayerWithStats(int attack = 100, int magic = 50)
    {
        var recorder = CreatePlayer();
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        player.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => (decimal)recorder.CurrentHealth);

        player.Setup(p => p.GetStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetStat(StatType.Magic)).Returns(magic);
        player.Setup(p => p.GetBaseStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetBaseStat(StatType.Magic)).Returns(magic);

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return (player.Object, recorder);
    }

    // -------------------------------------------------------
    // Emergency ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(10, true)]
    [DataRow(24, true)]
    [DataRow(25, true)]
    [DataRow(26, false)]
    [DataRow(50, false)]
    [DataRow(75, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_EmergencyAllyHealingThreshold_ControlsPriorityOverDefensiveBuff(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, buffSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount + buffSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(expectedHealing ? healingSkill : buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(49, true)]
    [DataRow(50, true)]
    [DataRow(51, false)]
    public void ExecuteAttack_EmergencyAllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyAllyHealingAvailable_PrioritizesAllyOverSelfHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHeal.Activated);
        Assert.IsFalse(selfHeal.Activated);
        Assert.AreSame(monster, allyHeal.LastCaster);
        Assert.AreSame(ally, allyHeal.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyAllyHealingAvailable_PrioritizesHealingOverOffensiveDebuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var ally = new DummyMonster { CurrentHealth = 25 };

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyAllyHealingAvailable_DoesNotEvaluateLowerPriorityActions()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = CreatePlayer();
        var ally = new DummyMonster { CurrentHealth = 20 };

        var context = CreateCombatContext(monster, player, ally);
        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyHealingSkill(context, 0.25M))
            .Returns(new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetAllyHealingSkill(context, 0.25M), Times.Once);
        selector.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyGroupHealingAvailable_TargetsSelectedRecipients()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster { CurrentHealth = 60 };
        var third = new DummyMonster { CurrentHealth = 100 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 50));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second, third));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Defensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense, TargetType.SingleAlly)]
    [DataRow(StatType.Resistance, TargetType.SingleAlly)]
    [DataRow(StatType.Defense, TargetType.AllAllies)]
    [DataRow(StatType.Resistance, TargetType.AllAllies)]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_TargetsSelectedRecipients(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selection = targetType == TargetType.SingleAlly
            ? new SupportSkillSelection(buffSkill, [first], 75)
            : new SupportSkillSelection(buffSkill, [first, second], 150);

        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);

        if (targetType == TargetType.SingleAlly)
        {
            Assert.AreSame(first, buffSkill.LastSingleTarget);
            Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);
        }
        else
        {
            Assert.IsNull(buffSkill.LastSingleTarget);
            Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
            Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
            Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);
        }

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Defense)]
    [DataRow(50, 100, StatType.Resistance)]
    public void ExecuteAttack_MultipleDefensiveAllyBuffs_SelectsHighestBenefit(int defenseBenefit, int resistanceBenefit, StatType expectedStat)
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = CreatePlayer();
        var ally = new DummyMonster();

        var context = CreateCombatContext(monster, player, ally);
        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
            .Returns(new SupportSkillSelection(defenseBuff, [ally], defenseBenefit));

        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Resistance, null, 1))
            .Returns(new SupportSkillSelection(resistanceBuff, [ally], resistanceBenefit));

        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedStat == StatType.Defense, defenseBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffsHaveEqualBenefit_PrefersShorterCooldown()
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        defenseBuff.Cooldown = 8;

        var resistanceBuff = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);
        resistanceBuff.Cooldown = 5;

        var monster = new DummyMonster();
        var player = CreatePlayer();
        var ally = new DummyMonster();

        var context = CreateCombatContext(monster, player, ally);
        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
            .Returns(new SupportSkillSelection(defenseBuff, [ally], 75));

        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Resistance, null, 1))
            .Returns(new SupportSkillSelection(resistanceBuff, [ally], 75));

        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.IsFalse(defenseBuff.Activated);
        Assert.IsTrue(resistanceBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesBuffOverOffensiveDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesAllyOverSelfBuff()
    {
        var allyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var selfBuff = CreateBuffSkill(StatType.Defense);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 1,
            TookMoreMartial = true
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyBuff.Activated);
        Assert.IsFalse(selfBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesBuffOverCriticalSelfHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);
        var healingSkill = CreateHealingSkill();

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveGroupBuffWithOneRecipient_StillActivatesBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(ally, buffSkill.LastMultipleTargets[0]);
        Assert.AreEqual(1, player.AttackCount);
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

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayerWithStats(attack, magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack)).Returns(attackDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Magic)).Returns(magicDebuff);

        var strategy = new GuardianStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Attack, attackDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Magic, magicDebuff.Activated);

        var selectedSkill = expectedStat == StatType.Attack ? attackDebuff : magicDebuff;

        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.AreSame(player, selectedSkill.LastSingleTarget);
        Assert.AreEqual(1, selectedSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Magic)]
    [DataRow(50, 100, StatType.Attack)]
    public void ExecuteAttack_PreferredOffensiveDebuffUnavailable_UsesAlternativeDebuff(int attack, int magic, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);

        var strategy = new GuardianStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayerWithStats(attack, magic);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(26)]
    [DataRow(50)]
    [DataRow(75)]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverSecondaryAllyHealing(int allyHealth)
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = allyHealth };

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverDefensiveSelfBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, buffSkill: buffSkill);
        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Secondary ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(26, true)]
    [DataRow(40, true)]
    [DataRow(50, true)]
    [DataRow(74, true)]
    [DataRow(75, true)]
    [DataRow(76, false)]
    [DataRow(90, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SecondaryAllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);

        Assert.AreEqual(expectedHealing ? ExpectedBasicDamage : 70, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);

        if (expectedHealing)
        {
            Assert.AreSame(ally, healingSkill.LastSingleTarget);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.AreSame(damageSkill, result.SkillResult.Skill);
        }
    }

    [DataTestMethod]
    [DataRow(149, true)]
    [DataRow(150, true)]
    [DataRow(151, false)]
    public void ExecuteAttack_SecondaryAllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_RequestsBothAllyHealingThresholdsInOrder()
    {
        var monster = new DummyMonster();
        var player = CreatePlayer();
        var ally = new DummyMonster { CurrentHealth = 50 };

        var context = CreateCombatContext(monster, player, ally);
        var selector = new Mock<IMonsterSkillSelector>();

        var requestedThresholds = new List<decimal>();

        selector.Setup(s => s.GetAllyHealingSkill(context, It.IsAny<decimal>()))
            .Callback<MonsterCombatContext, decimal>((_, threshold) => requestedThresholds.Add(threshold))
            .Returns((SupportSkillSelection?)null);

        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        CollectionAssert.AreEqual(new[] { 0.25M, 0.75M }, requestedThresholds.ToArray());

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryGroupHealingAvailable_TargetsSelectedRecipients()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 50 };
        var second = new DummyMonster { CurrentHealth = 80 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 45));

        var strategy = new GuardianStrategy(selector);
        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryAllyHealingAvailable_PrioritizesHealingOverDefensiveSelfBuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var ally = new DummyMonster { CurrentHealth = 75 };

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryAllyHealingAvailable_PrioritizesAllyOverCriticalSelfHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 75 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHeal.Activated);
        Assert.IsFalse(selfHeal.Activated);
        Assert.AreSame(ally, allyHeal.LastSingleTarget);
        Assert.AreEqual(1, player.AttackCount);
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

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(monster, StatType.Defense)).Returns(defenseBuff);
        selector.Setup(s => s.GetBuffSkill(monster, StatType.Resistance)).Returns(resistanceBuff);

        var strategy = new GuardianStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceBuff.Activated);

        var selectedSkill = expectedStat == StatType.Defense ? defenseBuff : resistanceBuff;
        var alternativeStat = expectedStat == StatType.Defense ? StatType.Resistance : StatType.Defense;

        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.IsNull(selectedSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetBuffSkill(monster, expectedStat), Times.Once);
        selector.Verify(s => s.GetBuffSkill(monster, alternativeStat), Times.Never);
    }

    [DataTestMethod]
    [DataRow(true, StatType.Resistance)]
    [DataRow(false, StatType.Defense)]
    public void ExecuteAttack_PreferredDefensiveBuffUnavailable_UsesAlternativeBuff(bool tookMoreMartial, StatType availableStat)
    {
        var buffSkill = CreateBuffSkill(availableStat);

        var strategy = new GuardianStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(40)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_HasNoHealthRestriction(int health)
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new GuardianStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster
        {
            CurrentHealth = health,
            TookMoreMartial = true
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_PrioritizesBuffOverSelfHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(buffSkill: buffSkill, healingSkill: healingSkill);
        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 1,
            TookMoreMartial = true
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(39, true)]
    [DataRow(40, true)]
    [DataRow(41, false)]
    [DataRow(75, false)]
    [DataRow(99, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(healingSkill: healingSkill, damageSkill: damageSkill);
        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);

        Assert.AreEqual(expectedHealing ? ExpectedBasicDamage : 70, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);

        if (expectedHealing)
        {
            Assert.AreSame(monster, healingSkill.LastCaster);
            Assert.IsNull(healingSkill.LastSingleTarget);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.AreSame(damageSkill, result.SkillResult.Skill);
        }
    }

    [DataTestMethod]
    [DataRow(79, true)]
    [DataRow(80, true)]
    [DataRow(81, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new GuardianStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingSelected_RequestsMissingHealth()
    {
        var healingSkill = CreateHealingSkill();

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = 80
        };

        var player = CreatePlayer();
        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetHealingSkill(monster, 120M)).Returns(healingSkill);

        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetHealingSkill(monster, 120M), Times.Once);
    }

    // -------------------------------------------------------
    // Unsupported support skills
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonDefensiveSelfBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new GuardianStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, TargetType.SingleAlly)]
    [DataRow(StatType.Magic, TargetType.SingleAlly)]
    [DataRow(StatType.Speed, TargetType.SingleAlly)]
    [DataRow(StatType.Attack, TargetType.AllAllies)]
    [DataRow(StatType.Magic, TargetType.AllAllies)]
    [DataRow(StatType.Speed, TargetType.AllAllies)]
    public void ExecuteAttack_NonDefensiveAllyBuffAvailable_DoesNotActivateBuff(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var selection = targetType == TargetType.SingleAlly
            ? new SupportSkillSelection(buffSkill, [first], 75)
            : new SupportSkillSelection(buffSkill, [first, second], 150);

        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonOffensiveDebuffAvailable_DoesNotActivateDebuff(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new GuardianStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new GuardianStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(140, 70)]
    [DataRow(160, 80)]
    [DataRow(200, 100)]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyGuardianMultiplier(int power, int expectedDamage)
    {
        var damageSkill = new DummyAttackSkill { Power = power };

        var strategy = new GuardianStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new GuardianStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Fire,
            ElementalPower = 10
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesGuardianBasicAttackMultiplier()
    {
        var monster = new DummyMonster();
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new GuardianStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier), Times.Once);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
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
        var emergencyAllyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var defensiveAllyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var offensiveDebuff = CreateDebuffSkill(StatType.Attack);
        var secondaryAllyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var defensiveSelfBuff = CreateBuffSkill(StatType.Defense);
        var selfHeal = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var monster = new DummyMonster
        {
            CurrentHealth = 20,
            TookMoreMartial = true
        };

        var ally = new DummyMonster
        {
            CurrentHealth = expectedPriority == 1 ? 20 : 50
        };

        var player = CreatePlayer();
        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority == 1)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.25M))
                .Returns(new SupportSkillSelection(emergencyAllyHeal, [ally], 25));
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
                .Returns(new SupportSkillSelection(defensiveAllyBuff, [ally], 75));
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack))
                .Returns(offensiveDebuff);
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.75M))
                .Returns(new SupportSkillSelection(secondaryAllyHeal, [ally], 25));
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Defense))
                .Returns(defensiveSelfBuff);
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetHealingSkill(monster, 80M))
                .Returns(selfHeal);
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        var strategy = new GuardianStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority == 1, emergencyAllyHeal.Activated);
        Assert.AreEqual(expectedPriority == 2, defensiveAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 3, offensiveDebuff.Activated);
        Assert.AreEqual(expectedPriority == 4, secondaryAllyHeal.Activated);
        Assert.AreEqual(expectedPriority == 5, defensiveSelfBuff.Activated);
        Assert.AreEqual(expectedPriority == 6, selfHeal.Activated);
        Assert.AreEqual(expectedPriority == 7, damageSkill.Activated);

        var totalActivations = emergencyAllyHeal.ActivationCount
                               + defensiveAllyBuff.ActivationCount
                               + offensiveDebuff.ActivationCount
                               + secondaryAllyHeal.ActivationCount
                               + defensiveSelfBuff.ActivationCount
                               + selfHeal.ActivationCount
                               + damageSkill.ActivationCount;

        Assert.AreEqual(expectedPriority == 8 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 7 ? 70M : ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Skill? expectedSkill = expectedPriority switch
        {
            1 => emergencyAllyHeal,
            2 => defensiveAllyBuff,
            3 => offensiveDebuff,
            4 => secondaryAllyHeal,
            5 => defensiveSelfBuff,
            6 => selfHeal,
            7 => damageSkill,
            _ => null
        };

        if (expectedSkill == null)
        {
            Assert.IsNull(result.SkillResult);
        }
        else
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(expectedSkill, result.SkillResult.Skill);
        }
    }

    // -------------------------------------------------------
    // Solo Guardian behavior
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoAlliesAvailable_CanStillUseDefensiveSelfBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new GuardianStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NoAlliesAvailable_CanStillHealSelf()
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new GuardianStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = 30 };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NoAlliesOrSkillsAvailable_PerformsBasicAttack()
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(10, 8)]
    [DataRow(20, 16)]
    [DataRow(33, 26)]
    [DataRow(50, 40)]
    [DataRow(75, 60)]
    [DataRow(100, 80)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(40)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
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

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer(20);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.IsFalse(bossSkill.Activated);
        Assert.IsFalse(finishingSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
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
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster
        {
            AttackElement = element,
            ElementalPower = 5
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingSelected_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Nature,
            ElementalPower = 10
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffSelected_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Radiance,
            ElementalPower = 8
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffSelected_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var strategy = new GuardianStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Lightning,
            ElementalPower = 6
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(6M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuffSelected_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var strategy = new GuardianStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Ice,
            ElementalPower = 4,
            TookMoreMartial = true
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(4M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingSelected_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new GuardianStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Fire,
            ElementalPower = 7,
            CurrentHealth = 40
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterGuardianMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster
        {
            AttackElement = ElementType.Fire,
            ElementalPower = elementalPower
        };

        var player = CreatePlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(30M, player.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(player.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 56)]
    [DataRow(SupportEffectType.Boost, 100, 80)]
    [DataRow(SupportEffectType.Reduce, 20, 24)]
    [DataRow(SupportEffectType.Reduce, 100, 16)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = CreatePlayer();

        var skill = effectType == SupportEffectType.Boost
            ? CreateBuffSkill(StatType.Attack)
            : CreateDebuffSkill(StatType.Attack);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            3,
            sourceCaster: effectType == SupportEffectType.Boost ? monster : player,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveDefenseBoost_DoesNotIncreaseBasicAttackDamage()
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DefensePower = 50 };
        var player = CreatePlayer();

        var buffSkill = CreateBuffSkill(StatType.Defense);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(buffSkill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: buffSkill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(70M, monster.GetStat(StatType.Defense));
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, false)]
    [DataRow(41, false)]
    [DataRow(40, true)]
    [DataRow(20, true)]
    public void ExecuteAttack_BasicAttack_PreservesTargetDeathResult(int health, bool expectedDeath)
    {
        var strategy = new GuardianStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = CreatePlayer(health);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedDeath, result.TargetDied);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new GuardianStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = CreatePlayer(70);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalAllyHealingFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer(40);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and changing combat conditions
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_AllyHealthBecomesCritical_ReevaluatesEmergencyHealingPriority()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();
        var context = CreateCombatContext(monster, player, ally);

        var firstResult = strategy.ExecuteAttack(context);

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);

        Assert.IsNotNull(firstResult.SkillResult);
        Assert.AreSame(buffSkill, firstResult.SkillResult.Skill);

        ally.CurrentHealth = 25;

        var secondResult = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(healingSkill, secondResult.SkillResult.Skill);

        Assert.AreEqual(80M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyRecoversAboveEmergencyThreshold_UsesDefensiveBuffInstead()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster();
        var player = CreatePlayer();
        var context = CreateCombatContext(monster, player, ally);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);

        ally.CurrentHealth = 50;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreEqual(80M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_IncomingDamageHistoryChanges_AdaptsDefensiveSelfBuff()
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance);

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(monster, StatType.Defense)).Returns(defenseBuff);
        selector.Setup(s => s.GetBuffSkill(monster, StatType.Resistance)).Returns(resistanceBuff);

        var strategy = new GuardianStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(defenseBuff.Activated);
        Assert.IsFalse(resistanceBuff.Activated);

        monster.TookMoreMartial = false;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, defenseBuff.ActivationCount);
        Assert.AreEqual(1, resistanceBuff.ActivationCount);

        Assert.AreEqual(80M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AlliesDefeated_FallsBackToSelfPreservation()
    {
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var selfHeal = CreateHealingSkill();

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 30 };
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHeal.Activated);
        Assert.IsFalse(selfHeal.Activated);

        ally.CurrentHealth = 0;
        selector.AllyHealingSkill = null;

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(1, allyHeal.ActivationCount);
        Assert.AreEqual(1, selfHeal.ActivationCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selfHeal, result.SkillResult.Skill);

        Assert.AreEqual(80M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var allyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var selfBuff = CreateBuffSkill(StatType.Defense);
        var selfHeal = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75),
            debuffSkill: debuffSkill,
            buffSkill: selfBuff,
            healingSkill: selfHeal,
            damageSkill: damageSkill);

        var strategy = new GuardianStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 30,
            TookMoreMartial = true
        };

        var player = CreatePlayer();
        var context = CreateCombatContext(monster, player, ally);

        strategy.ExecuteAttack(context);

        ally.CurrentHealth = 50;
        strategy.ExecuteAttack(context);

        selector.AllyBuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.AllyHealingSkill = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.HealingSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(2, allyHeal.ActivationCount);
        Assert.AreEqual(1, allyBuff.ActivationCount);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, selfBuff.ActivationCount);
        Assert.AreEqual(1, selfHeal.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Emergency ally healing: 40
        // Defensive ally buff: 40
        // Offensive debuff: 40
        // Secondary ally healing: 40
        // Defensive self-buff: 40
        // Self-healing: 40
        // Damage skill: 70
        // Basic attack: 40

        Assert.AreEqual(350M, player.DamageTaken);
        Assert.AreEqual(8, player.AttackCount);
        Assert.AreEqual(150, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }
}