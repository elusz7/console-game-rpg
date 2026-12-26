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
public class CommanderStrategyTests
{
    private const decimal ExpectedMultiplier = 1.0M;
    private const decimal ExpectedBasicDamage = 50M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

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

    private static DummySupportSkill CreateHealingSkill(TargetType target = TargetType.SingleAlly)
    {
        return new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target,
            Duration = 0
        };
    }

    // -------------------------------------------------------
    // Group buff selection
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_GroupBuffAvailable_TargetsAllSelectedRecipients(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.AllAllies);

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffSelection_RequiresAllAlliesAndTwoRecipients()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var first = new DummyMonster();
        var second = new DummyMonster();

        var context = CreateCombatContext(monster, player, first, second);

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new CommanderStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        foreach (var stat in new[]
                 {
                     StatType.Attack,
                     StatType.Magic,
                     StatType.Defense,
                     StatType.Resistance,
                     StatType.Speed
                 })
        {
            selector.Verify(s => s.GetAllyBuffSkill(context, stat, TargetType.AllAllies, 2), Times.Once);
        }

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    [DataRow(3, true)]
    public void ExecuteAttack_GroupBuffRecipientCount_ControlsPriorityOverAllyHealing(int recipientCount, bool expectedGroupBuff)
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var healingSkill = CreateHealingSkill();

        IMonster[] allies =
        [
            .. Enumerable.Range(0, recipientCount)
                .Select(_ => new DummyMonster { CurrentHealth = 20 })
        ];

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, allies, 75L * recipientCount),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [allies[0]], 25));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, allies));

        Assert.AreEqual(expectedGroupBuff, buffSkill.Activated);
        Assert.AreEqual(!expectedGroupBuff, healingSkill.Activated);

        Assert.AreEqual(1, buffSkill.ActivationCount + healingSkill.ActivationCount);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(expectedGroupBuff ? buffSkill : healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_SingleAllyBuffWithMultipleAllies_DoesNotQualifyAsGroupBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var healingSkill = CreateHealingSkill();

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [second], 75),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first], 25));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsTrue(healingSkill.Activated);
        Assert.AreSame(first, healingSkill.LastSingleTarget);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffWithOneRecipient_FallsBackToGeneralAllyBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(ally, buffSkill.LastMultipleTargets[0]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Group buff priorities
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack, StatType.Defense)]
    [DataRow(StatType.Magic, StatType.Resistance)]
    [DataRow(StatType.Attack, StatType.Speed)]
    [DataRow(StatType.Defense, StatType.Speed)]
    [DataRow(StatType.Resistance, StatType.Speed)]
    public void ExecuteAttack_CompetingGroupBuffCategories_PrioritizesCorrectCategory(StatType preferredStat, StatType secondaryStat)
    {
        var preferredBuff = CreateBuffSkill(preferredStat, TargetType.AllAllies);
        var secondaryBuff = CreateBuffSkill(secondaryStat, TargetType.AllAllies);

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var context = CreateCombatContext(monster, player, first, second);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, preferredStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(preferredBuff, [first, second], 100));

        selector.Setup(s => s.GetAllyBuffSkill(context, secondaryStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(secondaryBuff, [first, second], 500));

        var strategy = new CommanderStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.IsTrue(preferredBuff.Activated);
        Assert.IsFalse(secondaryBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(preferredBuff, result.SkillResult.Skill);

        selector.Verify(s => s.GetAllyBuffSkill(context, secondaryStat, TargetType.AllAllies, 2), Times.Never);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, StatType.Magic, 150, 100, true)]
    [DataRow(StatType.Attack, StatType.Magic, 100, 150, false)]
    [DataRow(StatType.Defense, StatType.Resistance, 150, 100, true)]
    [DataRow(StatType.Defense, StatType.Resistance, 100, 150, false)]
    public void ExecuteAttack_GroupBuffsWithinSameCategory_SelectsHighestBenefit(
        StatType firstStat, StatType secondStat, int firstBenefit, int secondBenefit, bool expectedFirst)
    {
        var firstBuff = CreateBuffSkill(firstStat, TargetType.AllAllies);
        var secondBuff = CreateBuffSkill(secondStat, TargetType.AllAllies);

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var context = CreateCombatContext(monster, player, first, second);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, firstStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(firstBuff, [first, second], firstBenefit));

        selector.Setup(s => s.GetAllyBuffSkill(context, secondStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(secondBuff, [first, second], secondBenefit));

        var strategy = new CommanderStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedFirst, firstBuff.Activated);
        Assert.AreEqual(!expectedFirst, secondBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, StatType.Magic)]
    [DataRow(StatType.Defense, StatType.Resistance)]
    public void ExecuteAttack_GroupBuffsHaveEqualBenefit_PrefersShorterCooldown(StatType firstStat, StatType secondStat)
    {
        var firstBuff = CreateBuffSkill(firstStat, TargetType.AllAllies);
        firstBuff.Cooldown = 8;
        firstBuff.ElapsedTime = 8;

        var secondBuff = CreateBuffSkill(secondStat, TargetType.AllAllies);
        secondBuff.Cooldown = 5;
        secondBuff.ElapsedTime = 5;

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var context = CreateCombatContext(monster, player, first, second);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, firstStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(firstBuff, [first, second], 150));

        selector.Setup(s => s.GetAllyBuffSkill(context, secondStat, TargetType.AllAllies, 2))
            .Returns(new SupportSkillSelection(secondBuff, [first, second], 150));

        var strategy = new CommanderStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.IsFalse(firstBuff.Activated);
        Assert.IsTrue(secondBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_GroupBuffAvailable_PrioritizesBuffOverCriticalAllyHealing(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.AllAllies);
        var healingSkill = CreateHealingSkill();

        var first = new DummyMonster
        {
            CurrentHealth = 1,
            DamageType = DamageType.Hybrid
        };

        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first], 25));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(29, true)]
    [DataRow(30, true)]
    [DataRow(31, false)]
    [DataRow(50, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedHealing)
        {
            Assert.AreSame(monster, healingSkill.LastCaster);
            Assert.AreSame(ally, healingSkill.LastSingleTarget);
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(59, true)]
    [DataRow(60, true)]
    [DataRow(61, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingSelection_RequestsThirtyPercentThreshold()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 30 };

        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new CommanderStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        selector.Verify(s => s.GetAllyHealingSkill(context, 0.30M), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingAvailable_TargetsSelectedRecipients()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster { CurrentHealth = 70 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 50));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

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

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_CriticalAllyHealingAvailable_PrioritizesHealingOverIndividualBuff(StatType stat)
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            CurrentHealth = 20,
            DamageType = DamageType.Hybrid
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Individual ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_IndividualAllyBuffAvailable_TargetsSelectedAlly(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);

        var ally = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, StatType.Defense)]
    [DataRow(StatType.Magic, StatType.Resistance)]
    [DataRow(StatType.Attack, StatType.Speed)]
    [DataRow(StatType.Defense, StatType.Speed)]
    public void ExecuteAttack_CompetingIndividualBuffCategories_PrioritizesCorrectCategory(StatType preferredStat, StatType secondaryStat)
    {
        var preferredBuff = CreateBuffSkill(preferredStat, TargetType.SingleAlly);
        var secondaryBuff = CreateBuffSkill(secondaryStat, TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { DamageType = DamageType.Hybrid };

        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(context, preferredStat, null, 1))
            .Returns(new SupportSkillSelection(preferredBuff, [ally], 50));

        selector.Setup(s => s.GetAllyBuffSkill(context, secondaryStat, null, 1))
            .Returns(new SupportSkillSelection(secondaryBuff, [ally], 200));

        var strategy = new CommanderStrategy(selector.Object);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(preferredBuff.Activated);
        Assert.IsFalse(secondaryBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetAllyBuffSkill(context, secondaryStat, null, 1), Times.Never);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_IndividualAllyBuffAvailable_PrioritizesAllyOverSelfBuff(StatType stat)
    {
        var allyBuff = CreateBuffSkill(stat, TargetType.SingleAlly);
        var selfBuff = CreateBuffSkill(StatType.Attack);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyBuff.Activated);
        Assert.IsFalse(selfBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_GroupBuffSelection_OnlyPassesSelectedRecipientsToSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var incompatible = new DummyMonster { DamageType = DamageType.Magical };
        var defeated = new DummyMonster { CurrentHealth = 0 };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, monster, first, second, incompatible, defeated));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.IsFalse(buffSkill.LastMultipleTargets.Contains(monster));
        Assert.IsFalse(buffSkill.LastMultipleTargets.Contains(incompatible));
        Assert.IsFalse(buffSkill.LastMultipleTargets.Contains(defeated));

        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage-amplifying debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Magical, StatType.Resistance)]
    public void ExecuteAttack_CompatibleMitigationDebuffAvailable_TargetsPlayer(DamageType damageType, StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new CommanderStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverOffensiveSelfBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, buffSkill: buffSkill);
        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonMitigationDebuffAvailable_DoesNotActivateDebuff(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new CommanderStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Offensive self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Attack)]
    [DataRow(DamageType.Magical, StatType.Magic)]
    public void ExecuteAttack_CompatibleOffensiveSelfBuffAvailable_ActivatesBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new CommanderStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(buffSkill: buffSkill, damageSkill: damageSkill);
        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Magic)]
    [DataRow(DamageType.Magical, StatType.Attack)]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Martial, StatType.Resistance)]
    [DataRow(DamageType.Martial, StatType.Speed)]
    public void ExecuteAttack_UnsupportedSelfBuffAvailable_DoesNotActivateBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new CommanderStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Self-healing restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(50)]
    [DataRow(100)]
    public void ExecuteAttack_SelfHealingAvailable_IgnoresHealingRegardlessOfHealth(int health)
    {
        var healingSkill = CreateHealingSkill(TargetType.Self);

        var strategy = new CommanderStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(health, monster.CurrentHealth);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_CommanderCriticallyInjured_PrioritizesAllyHealingOverSelfHealing()
    {
        var selfHeal = CreateHealingSkill(TargetType.Self);
        var allyHeal = CreateHealingSkill();

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(selfHeal.Activated);
        Assert.IsTrue(allyHeal.Activated);
        Assert.AreSame(ally, allyHeal.LastSingleTarget);

        Assert.AreEqual(1, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new CommanderStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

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
    public void ExecuteAttack_DamageSkillSelected_UsesPercentageBasedDamage(int power, int expectedDamage)
    {
        var damageSkill = new DummyAttackSkill { Power = power };

        var strategy = new CommanderStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new CommanderStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesDefaultBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(ExpectedMultiplier, selector.LastBasicAttackMultiplier.Value, 0.0001M);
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
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var offensiveGroupBuff = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var defensiveGroupBuff = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);
        var speedGroupBuff = CreateBuffSkill(StatType.Speed, TargetType.AllAllies);

        var allyHeal = CreateHealingSkill();

        var offensiveAllyBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var defensiveAllyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var speedAllyBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster();

        var monster = new DummyMonster { DamageType = DamageType.Martial };
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var context = CreateCombatContext(monster, player, first, second);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority <= 1)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Attack, TargetType.AllAllies, 2))
                .Returns(new SupportSkillSelection(offensiveGroupBuff, [first, second], 150));
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, TargetType.AllAllies, 2))
                .Returns(new SupportSkillSelection(defensiveGroupBuff, [first, second], 150));
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Speed, TargetType.AllAllies, 2))
                .Returns(new SupportSkillSelection(speedGroupBuff, [first, second], 150));
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.30M))
                .Returns(new SupportSkillSelection(allyHeal, [first], 25));
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Attack, null, 1))
                .Returns(new SupportSkillSelection(offensiveAllyBuff, [first], 75));
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
                .Returns(new SupportSkillSelection(defensiveAllyBuff, [first], 75));
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Speed, null, 1))
                .Returns(new SupportSkillSelection(speedAllyBuff, [first], 75));
        }

        if (expectedPriority <= 8)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
                .Returns(mitigationDebuff);
        }

        if (expectedPriority <= 9)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Attack))
                .Returns(selfBuff);
        }

        if (expectedPriority <= 10)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        var strategy = new CommanderStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority == 1, offensiveGroupBuff.Activated);
        Assert.AreEqual(expectedPriority == 2, defensiveGroupBuff.Activated);
        Assert.AreEqual(expectedPriority == 3, speedGroupBuff.Activated);
        Assert.AreEqual(expectedPriority == 4, allyHeal.Activated);
        Assert.AreEqual(expectedPriority == 5, offensiveAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 6, defensiveAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 7, speedAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 8, mitigationDebuff.Activated);
        Assert.AreEqual(expectedPriority == 9, selfBuff.Activated);
        Assert.AreEqual(expectedPriority == 10, damageSkill.Activated);

        var totalActivations = offensiveGroupBuff.ActivationCount
                               + defensiveGroupBuff.ActivationCount
                               + speedGroupBuff.ActivationCount
                               + allyHeal.ActivationCount
                               + offensiveAllyBuff.ActivationCount
                               + defensiveAllyBuff.ActivationCount
                               + speedAllyBuff.ActivationCount
                               + mitigationDebuff.ActivationCount
                               + selfBuff.ActivationCount
                               + damageSkill.ActivationCount;

        Assert.AreEqual(expectedPriority == 11 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 10 ? 70M : ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Skill? expectedSkill = expectedPriority switch
        {
            1 => offensiveGroupBuff,
            2 => defensiveGroupBuff,
            3 => speedGroupBuff,
            4 => allyHeal,
            5 => offensiveAllyBuff,
            6 => defensiveAllyBuff,
            7 => speedAllyBuff,
            8 => mitigationDebuff,
            9 => selfBuff,
            10 => damageSkill,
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
    // Solo Commander behavior
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoAlliesOrSkillsAvailable_PerformsBasicAttack()
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_NoAlliesAvailable_CanStillUseOffensiveSelfBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var strategy = new CommanderStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NoAlliesAvailable_CanStillUseDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new CommanderStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(10, 10)]
    [DataRow(20, 20)]
    [DataRow(50, 50)]
    [DataRow(75, 75)]
    [DataRow(100, 100)]
    public void ExecuteAttack_VaryingAttackPower_AppliesNormalMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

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
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new CommanderStrategy(selector.Object);

        var monster = new DummyMonster { DamageType = damageType };
        var recorder = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var playerMock = new Mock<IPlayer>();

        playerMock.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        playerMock.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);
        playerMock.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        playerMock.Setup(p => p.GetStat(It.IsAny<StatType>())).Returns(50M);
        playerMock.Setup(p => p.GetBaseStat(It.IsAny<StatType>())).Returns(50M);

        playerMock.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        strategy.ExecuteAttack(CreateCombatContext(monster, playerMock.Object));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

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

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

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
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 5);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_GroupBuffSelected_FollowUpAttackIncludesElementalDamage(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingSelected_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CommanderStrategy(selector);
        var monster = new DummyMonster(ElementType.Nature, 7);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_ReducesBothDamageComponents(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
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
        Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(player.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 70)]
    [DataRow(SupportEffectType.Boost, 100, 100)]
    [DataRow(SupportEffectType.Reduce, 20, 30)]
    [DataRow(SupportEffectType.Reduce, 100, 20)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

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

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 100 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(50, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new CommanderStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new CommanderStrategy(new FakeSkillSelector(damageSkill: damageSkill));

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

    [TestMethod]
    public void ExecuteAttack_LethalGroupBuffFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and encounter changes
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_GroupBuffNoLongerAvailable_FallsBackToAllyHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var healingSkill = CreateHealingSkill();

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first], 25));

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var context = CreateCombatContext(monster, player, first, second);

        strategy.ExecuteAttack(context);

        selector.AllyBuffSkill = null;

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(first, healingSkill.LastSingleTarget);

        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_EligibleGroupRecipientsDecrease_ReevaluatesSupportPriority()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var healingSkill = CreateHealingSkill();

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first], 25));

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var firstResult = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsNotNull(firstResult.SkillResult);
        Assert.AreSame(buffSkill, firstResult.SkillResult.Skill);

        // Simulate the selector reevaluating recipients after an ally dies.
        second.CurrentHealth = 0;
        selector.AllyBuffSkill = new SupportSkillSelection(buffSkill, [first], 75);

        var secondResult = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(healingSkill, secondResult.SkillResult.Skill);

        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var groupBuff = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);
        var allyHeal = CreateHealingSkill();
        var individualBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(groupBuff, [first, second], 150),
            allyHealingSkill: new SupportSkillSelection(allyHeal, [first], 25),
            debuffSkill: debuffSkill,
            buffSkill: selfBuff,
            damageSkill: damageSkill);

        var strategy = new CommanderStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { MaxHealth = 500, CurrentHealth = 500 };

        var context = CreateCombatContext(monster, player, first, second);

        strategy.ExecuteAttack(context);

        selector.AllyBuffSkill = new SupportSkillSelection(individualBuff, [first], 75);
        strategy.ExecuteAttack(context);

        selector.AllyHealingSkill = null;
        strategy.ExecuteAttack(context);

        selector.AllyBuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, groupBuff.ActivationCount);
        Assert.AreEqual(1, allyHeal.ActivationCount);
        Assert.AreEqual(1, individualBuff.ActivationCount);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, selfBuff.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Six basic attacks at 50 damage and one damage skill at 70.
        Assert.AreEqual(370M, player.DamageTaken);
        Assert.AreEqual(7, player.AttackCount);
        Assert.AreEqual(130, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }
}