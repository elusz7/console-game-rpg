using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class StrategyValidationTests
{
    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static IMonsterStrategy CreateStrategy(string name, IMonsterSkillSelector selector)
    {
        return name switch
        {
            "Default" => new DefaultStrategy(selector),
            "Berserker" => new BerserkerStrategy(selector),
            "Boss" => new BossStrategy(selector),
            "Cautious" => new CautiousStrategy(selector),
            "Cunning" => new CunningStrategy(selector),
            "Defensive" => new DefensiveStrategy(selector),
            "Elite" => new EliteStrategy(selector, new DummyFallbackStrategy()),
            "Offensive" => new OffensiveStrategy(selector),
            "Guardian" => new GuardianStrategy(selector),
            "Assassin" => new AssassinStrategy(selector),
            "Disruptor" => new DisruptorStrategy(selector),
            "Commander" => new CommanderStrategy(selector),
            "Tactician" => new TacticianStrategy(selector),

            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    public static IEnumerable<object[]> AllStrategies =>
    [
        ["Default"],
        ["Berserker"],
        ["Boss"],
        ["Cautious"],
        ["Cunning"],
        ["Defensive"],
        ["Elite"],
        ["Offensive"],
        ["Guardian"],
        ["Assassin"],
        ["Disruptor"],
        ["Commander"],
        ["Tactician"]
    ];

    public static IEnumerable<object[]> SelfHealingStrategies =>
    [
        ["Default"],
        ["Boss"],
        ["Cautious"],
        ["Cunning"],
        ["Defensive"],
        ["Offensive"],
        ["Guardian"],
        ["Tactician"]
    ];

    public static IEnumerable<object[]> NonHealingStrategies =>
    [
        ["Berserker"],
        ["Assassin"],
        ["Disruptor"],
        ["Commander"]
    ];

    // -------------------------------------------------------
    // Constructor validation
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(AllStrategies))]
    public void Constructor_NullSelector_ThrowsArgumentNullException(string strategyName)
    {
        Assert.AreEqual("skillSelector", Assert.ThrowsException<ArgumentNullException>(() => CreateStrategy(strategyName, null!)).ParamName);
    }

    [TestMethod]
    public void EliteConstructor_NullBehaviorStrategy_ThrowsArgumentNullException()
    {
        var selector = new FakeSkillSelector();

        Assert.AreEqual("strategy", Assert.ThrowsException<ArgumentNullException>(() => new EliteStrategy(selector, null!)).ParamName);
    }

    [TestMethod]
    public void BossConstructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var selector = new FakeSkillSelector();

        Assert.AreEqual("randomProvider", Assert.ThrowsException<ArgumentNullException>(() => new BossStrategy(selector, null!)).ParamName);
    }

    // -------------------------------------------------------
    // Null combat context
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(AllStrategies))]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        Assert.AreEqual("context", Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!)).ParamName);

        selector.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Null caster
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(AllStrategies))]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var player = new DummyPlayer();
        var context = CreateCombatContext(null!, player);

        var originalHealth = player.CurrentHealth;
        var originalAttackCount = player.AttackCount;

        Assert.AreEqual("monster", Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context)).ParamName);

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalAttackCount, player.AttackCount);
        Assert.AreEqual(0M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);

        selector.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Null target
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(AllStrategies))]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster();
        var context = CreateCombatContext(monster, null!);

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;
        var originalEffectCount = monster.ActiveEffectManager.ActiveEffects.Count;

        Assert.AreEqual("target", Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context)).ParamName);

        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
        Assert.AreEqual(originalEffectCount, monster.ActiveEffectManager.ActiveEffects.Count);

        selector.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Large health values
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_LargeHealthDifference_RequestsCorrectHealingAmount(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster
        {
            MaxHealth = int.MaxValue,
            CurrentHealth = 1
        };

        var player = CreatePlayer();
        var context = CreateCombatContext(monster, player);

        var healingSkill = CreateHealingSkill();

        selector.Setup(s => s.GetHealingSkill(monster, int.MaxValue - 1))
            .Returns(healingSkill);

        var result = strategy.ExecuteAttack(context);

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetHealingSkill(monster, int.MaxValue - 1), Times.Once);
    }

    // -------------------------------------------------------
    // Healing restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_FullHealth_DoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster
        {
            MaxHealth = 100,
            CurrentHealth = 100
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_DefeatedCaster_DoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster
        {
            MaxHealth = 100,
            CurrentHealth = 0
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_ExtremeNegativeHealth_DoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster
        {
            MaxHealth = int.MaxValue,
            CurrentHealth = int.MinValue
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [DataTestMethod]
    [DynamicData(nameof(NonHealingStrategies))]
    public void ExecuteAttack_CriticalHealth_NonHealingStrategyDoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);

        var monster = new DummyMonster
        {
            MaxHealth = 100,
            CurrentHealth = 1
        };

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    // -------------------------------------------------------
    // Supporting helpers
    // -------------------------------------------------------

    private static DummySupportSkill CreateHealingSkill()
    {
        return new DummySupportSkill
        {
            Name = "Test Healing",
            Power = 25,
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            Duration = 0,
            Cooldown = 5,
            ElapsedTime = 5
        };
    }

    private static IPlayer CreatePlayer()
    {
        var recorder = new DummyPlayer { CurrentHealth = 500 };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);

        player.Setup(p => p.GetStat(It.IsAny<StatType>())).Returns(50);
        player.Setup(p => p.GetBaseStat(It.IsAny<StatType>())).Returns(50);

        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => recorder.CurrentHealth);
        player.Setup(p => p.GetDamageModifiers(It.IsAny<ElementType?>())).Returns(new PlayerDamageModifiers(50M, 50M, 0));

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return player.Object;
    }

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_HealthAboveMaximum_DoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);
        var monster = new DummyMonster { MaxHealth = 100, CurrentHealth = 150 };

        strategy.ExecuteAttack(CreateCombatContext(monster, CreatePlayer()));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [DataTestMethod]
    [DynamicData(nameof(SelfHealingStrategies))]
    public void ExecuteAttack_ZeroMaximumHealth_DoesNotRequestSelfHealing(string strategyName)
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = CreateStrategy(strategyName, selector.Object);
        var monster = new DummyMonster { MaxHealth = 0, CurrentHealth = 1 };

        strategy.ExecuteAttack(CreateCombatContext(monster, CreatePlayer()));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);
    }

    [TestMethod]
    public void Elite_NullContext_DoesNotInvokeFallback()
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var fallback = new Mock<IMonsterStrategy>();
        var strategy = new EliteStrategy(selector.Object, fallback.Object);

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));

        selector.VerifyNoOtherCalls();
        fallback.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Elite_NoUltimate_DelegatesToFallbackWithOriginalContext()
    {
        var selector = new Mock<IMonsterSkillSelector>();
        var fallback = new Mock<IMonsterStrategy>();
        var strategy = new EliteStrategy(selector.Object, fallback.Object);
        var context = CreateCombatContext(new DummyMonster(), new DummyPlayer());
        var expected = new AttackResolutionResult(5M, 5, DamageType.Martial, 0M, 0, null, false, false);
        fallback.Setup(s => s.ExecuteAttack(context)).Returns(expected);

        var result = strategy.ExecuteAttack(context);

        Assert.AreSame(expected, result);
        selector.Verify(s => s.GetUltimateSkill(context.Caster, context.Target), Times.Once);
        fallback.Verify(s => s.ExecuteAttack(context), Times.Once);
    }
}