using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class EliteStrategyTests
{
    private Mock<IMonsterSkillSelector> _selectorMock = null!;
    private Mock<IMonsterStrategy> _behaviorMock = null!;
    private EliteStrategy _strategy = null!;

    [TestInitialize]
    public void Setup()
    {
        _selectorMock = new Mock<IMonsterSkillSelector>();
        _behaviorMock = new Mock<IMonsterStrategy>();

        _strategy = new EliteStrategy(_selectorMock.Object, _behaviorMock.Object);
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummyUltimateSkill CreateUltimate(int power = 250, bool ready = true)
    {
        return new DummyUltimateSkill
        {
            Power = power,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate,
            RequiredLevel = 1,
            Cooldown = 5,
            ElapsedTime = ready ? 5 : 0
        };
    }

    private static AttackResolutionResult CreateFallbackResult(bool targetDied = false)
    {
        return new AttackResolutionResult(50M, 50, DamageType.Martial, 0M, 0, null, false, false)
        {
            TargetDied = targetDied
        };
    }

    private static DummySupportSkill CreateBuffSkill(StatType stat, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            Power = 25,
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target,
            SkillCategory = SkillCategory.Support,
            Duration = 2,
            Cooldown = 5,
            ElapsedTime = 5
        };
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new EliteStrategy(null!, _behaviorMock.Object));
    }

    [TestMethod]
    public void Constructor_NullBehaviorStrategy_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new EliteStrategy(_selectorMock.Object, null!));
    }

    [TestMethod]
    public void Constructor_BehaviorType_CreatesUsableStrategy()
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Default);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _strategy.ExecuteAttack(null!));

        _selectorMock.VerifyNoOtherCalls();
        _behaviorMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(
            () => _strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, player.AttackCount);

        _selectorMock.VerifyNoOtherCalls();
        _behaviorMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var monster = new DummyMonster();

        Assert.ThrowsException<ArgumentNullException>(
            () => _strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(100, monster.CurrentHealth);

        _selectorMock.VerifyNoOtherCalls();
        _behaviorMock.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Ultimate skill execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_ReadyUltimateAvailable_ActivatesUltimate()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreSame(monster, ultimateSkill.LastCaster);
        Assert.AreSame(player, ultimateSkill.LastTarget);

        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Once);
        _behaviorMock.Verify(s => s.ExecuteAttack(It.IsAny<MonsterCombatContext>()), Times.Never);
    }

    [DataTestMethod]
    [DataRow(100, 50)]
    [DataRow(150, 75)]
    [DataRow(200, 100)]
    [DataRow(250, 125)]
    [DataRow(300, 150)]
    public void ExecuteAttack_UltimateSelected_UsesPercentageBasedDamage(int power, int expectedDamage)
    {
        var ultimateSkill = CreateUltimate(power);
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(35)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_ReadyUltimate_ActivatesRegardlessOfHealth(int health)
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        _behaviorMock.Verify(s => s.ExecuteAttack(It.IsAny<MonsterCombatContext>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_ReadyUltimate_DoesNotPerformAdditionalBasicAttack()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        _behaviorMock.Verify(s => s.ExecuteAttack(It.IsAny<MonsterCombatContext>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_ReadyUltimate_DoesNotEvaluateRegularSkills()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Once);
        _selectorMock.VerifyNoOtherCalls();

        _behaviorMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ExecuteAttack_ReadyUltimateWithAllies_DoesNotDelegateToBehavior()
    {
        var ultimateSkill = CreateUltimate();

        var monster = new DummyMonster { CurrentHealth = 10 };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var ally = new DummyMonster { CurrentHealth = 1 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        _strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreSame(player, ultimateSkill.LastTarget);
        Assert.AreEqual(125M, player.DamageTaken);

        Assert.AreEqual(10, monster.CurrentHealth);
        Assert.AreEqual(1, ally.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);

        _behaviorMock.VerifyNoOtherCalls();
    }

    // -------------------------------------------------------
    // Ultimate readiness and cooldown boundaries
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(4, false)]
    [DataRow(5, true)]
    [DataRow(6, true)]
    public void ExecuteAttack_UltimateCooldownBoundary_ControlsActivation(int elapsedTime, bool expectedActivation)
    {
        var ultimateSkill = CreateUltimate();
        ultimateSkill.ElapsedTime = elapsedTime;

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult();

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);
        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedActivation, ultimateSkill.Activated);
        Assert.AreEqual(expectedActivation ? 1 : 0, ultimateSkill.ActivationCount);

        _behaviorMock.Verify(s => s.ExecuteAttack(context), expectedActivation ? Times.Never() : Times.Once());

        if (expectedActivation)
        {
            Assert.AreEqual(125M, player.DamageTaken);
            Assert.AreEqual(1, player.AttackCount);

            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(ultimateSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.AreSame(fallbackResult, result);
            Assert.AreEqual(0, player.AttackCount);
        }
    }

    [TestMethod]
    public void ExecuteAttack_SelectorReturnsNotReadyUltimate_DelegatesToBehavior()
    {
        var ultimateSkill = CreateUltimate(ready: false);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult();

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);
        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var result = _strategy.ExecuteAttack(context);

        Assert.IsFalse(ultimateSkill.IsReady);
        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreSame(fallbackResult, result);

        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateBecomesReady_ActivatesOnSubsequentExecution()
    {
        var ultimateSkill = CreateUltimate(ready: false);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult();

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);
        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var firstResult = _strategy.ExecuteAttack(context);

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreSame(fallbackResult, firstResult);

        ultimateSkill.ElapsedTime = ultimateSkill.Cooldown;

        var secondResult = _strategy.ExecuteAttack(context);

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreEqual(125M, player.DamageTaken);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(ultimateSkill, secondResult.SkillResult.Skill);

        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Exactly(2));
    }

    // -------------------------------------------------------
    // Behavior strategy delegation
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoUltimateAvailable_DelegatesToBehavior()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult();

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreSame(fallbackResult, result);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Once);
        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_NoUltimateAvailable_PassesOriginalCombatContext()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var first = new DummyMonster();
        var second = new DummyMonster();

        var context = CreateCombatContext(monster, player, first, second);

        MonsterCombatContext? receivedContext = null;

        _behaviorMock.Setup(s => s.ExecuteAttack(It.IsAny<MonsterCombatContext>()))
            .Callback<MonsterCombatContext>(received => receivedContext = received)
            .Returns(CreateFallbackResult());

        _strategy.ExecuteAttack(context);

        Assert.IsNotNull(receivedContext);
        Assert.AreSame(context, receivedContext);
        Assert.AreSame(monster, receivedContext.Caster);
        Assert.AreSame(player, receivedContext.Target);

        Assert.AreEqual(2, receivedContext.Allies.Count);
        Assert.AreSame(first, receivedContext.Allies[0]);
        Assert.AreSame(second, receivedContext.Allies[1]);
    }

    [TestMethod]
    public void ExecuteAttack_DelegatesToBehavior_DoesNotPerformAdditionalAttack()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var context = CreateCombatContext(monster, player);

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(CreateFallbackResult());

        _strategy.ExecuteAttack(context);

        // The mocked behavior does not actually attack.
        // Any damage here would indicate an additional attack by EliteStrategy.
        Assert.AreEqual(0M, player.DamageTaken);
        Assert.AreEqual(0, player.AttackCount);

        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_DelegatesToBehavior_PreservesLethalResult()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult(targetDied: true);

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreSame(fallbackResult, result);
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void ExecuteAttack_DelegatesToBehavior_PreservesSkillResult()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        var skill = CreateBuffSkill(StatType.Defense);
        var skillResult = new SkillResolutionResult(skill, []);

        var fallbackResult = CreateFallbackResult() with
        {
            SkillResult = skillResult
        };

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var result = _strategy.ExecuteAttack(context);

        Assert.AreSame(fallbackResult, result);
        Assert.AreSame(skillResult, result.SkillResult);
        Assert.AreSame(skill, result.SkillResult?.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DelegatesToBehavior_DoesNotSelectOtherSkillsDirectly()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(CreateFallbackResult());

        _strategy.ExecuteAttack(context);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Once);
        _selectorMock.VerifyNoOtherCalls();

        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_BehaviorThrowsException_PropagatesException()
    {
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player);

        var exception = new InvalidOperationException("Behavior strategy failed.");

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Throws(exception);

        var result = Assert.ThrowsException<InvalidOperationException>(() => _strategy.ExecuteAttack(context));

        Assert.AreSame(exception, result);

        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    // -------------------------------------------------------
    // Behavior constructor and basic attack multipliers
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default, 50)]
    [DataRow(MonsterBehaviorType.Berserker, 50)]
    [DataRow(MonsterBehaviorType.Offensive, 60)]
    [DataRow(MonsterBehaviorType.Defensive, 40)]
    [DataRow(MonsterBehaviorType.Cautious, 40)]
    [DataRow(MonsterBehaviorType.Cunning, 55)]
    public void ExecuteAttack_ConfiguredBehavior_PreservesBehaviorMultiplier(MonsterBehaviorType behavior, int expectedDamage)
    {
        var selector = new FakeSkillSelector();
        var strategy = new EliteStrategy(selector, behavior);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default)]
    [DataRow(MonsterBehaviorType.Berserker)]
    [DataRow(MonsterBehaviorType.Offensive)]
    [DataRow(MonsterBehaviorType.Defensive)]
    [DataRow(MonsterBehaviorType.Cautious)]
    [DataRow(MonsterBehaviorType.Cunning)]
    public void ExecuteAttack_UltimateAvailable_IgnoresBehaviorMultiplier(MonsterBehaviorType behavior)
    {
        var ultimateSkill = CreateUltimate();

        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = new EliteStrategy(selector, behavior);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Delegated support skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoUltimate_DefaultBehaviorUsesSelfBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var selector = new FakeSkillSelector(buffSkill: buffSkill);

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_NoUltimate_BehaviorUsesSingleAllySupport()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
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
    }

    [TestMethod]
    public void ExecuteAttack_NoUltimate_BehaviorUsesGroupAllySupport()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_NoUltimate_BehaviorUsesAllyHealing()
    {
        var healingSkill = new DummySupportSkill
        {
            Power = 25,
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.SingleAlly,
            Duration = 0
        };

        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateAvailable_PreventsBehaviorSupportExecution()
    {
        var ultimateSkill = CreateUltimate();
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(
            ultimateSkill: ultimateSkill,
            buffSkill: buffSkill);

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);

        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Delegated damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoUltimate_BehaviorUsesRegularDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);

        var strategy = new EliteStrategy(selector, new BerserkerStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        Assert.AreEqual(100M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_UltimateAndRegularDamageSkillAvailable_PrioritizesUltimate()
    {
        var ultimateSkill = CreateUltimate();
        var damageSkill = new DummyAttackSkill { Power = 300 };

        var selector = new FakeSkillSelector(
            ultimateSkill: ultimateSkill,
            damageSkill: damageSkill);

        var strategy = new EliteStrategy(selector, new BerserkerStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Elemental damage
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void ExecuteAttack_DelegatedBasicAttack_PreservesElementalDamage(ElementType element)
    {
        var selector = new FakeSkillSelector();

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster(element, 5);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DelegatedNeutralBasicAttack_HasNoElementalDamage()
    {
        var selector = new FakeSkillSelector();

        var strategy = new EliteStrategy(selector, new DefaultStrategy(selector));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Berserker, 50)]
    [DataRow(MonsterBehaviorType.Defensive, 40)]
    [DataRow(MonsterBehaviorType.Cunning, 55)]
    public void ExecuteAttack_DelegatedBehaviorMultiplier_DoesNotScaleElementalDamage(MonsterBehaviorType behavior, int expectedDamage)
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), behavior);

        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default, 40)]
    [DataRow(MonsterBehaviorType.Berserker, 40)]
    [DataRow(MonsterBehaviorType.Defensive, 30)]
    [DataRow(MonsterBehaviorType.Cunning, 45)]
    public void ExecuteAttack_CorruptedEffect_DelegatesDamageReductionToBehavior(MonsterBehaviorType behavior, int expectedDamage)
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), behavior);

        var monster = new DummyMonster(ElementType.Fire, 20);
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_CorruptedEffect_CompletelyNegatesElementalDamage()
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Default);

        var monster = new DummyMonster(ElementType.Fire, 5);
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
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 70)]
    [DataRow(SupportEffectType.Boost, 100, 100)]
    [DataRow(SupportEffectType.Reduce, 20, 30)]
    [DataRow(SupportEffectType.Reduce, 100, 20)]
    public void ExecuteAttack_DelegatedBehavior_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Berserker);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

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

    [DataTestMethod]
    [DataRow(100, 50)]
    [DataRow(70, 60)]
    [DataRow(40, 68)]
    [DataRow(20, 75)]
    public void ExecuteAttack_EliteBerserker_PreservesDynamicHealthBasedMultiplier(int health, int expectedDamage)
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Berserker);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(health == 40 ? 67.5M : expectedDamage, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalUltimate_PreservesTargetDiedFalse()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 200, MaxHealth = 200 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(75, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalUltimate_PreservesTargetDiedAndSkillResult()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 125, MaxHealth = 125 };

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);

        var result = _strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimateSkill, result.SkillResult.Skill);

        _behaviorMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ExecuteAttack_DelegatedLethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Berserker);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 50, MaxHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Repeated execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_UltimateNoLongerReady_FallsBackToBehaviorOnNextTurn()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var context = CreateCombatContext(monster, player);

        var fallbackResult = CreateFallbackResult();

        _selectorMock.Setup(s => s.GetUltimateSkill(monster, player)).Returns(ultimateSkill);
        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var firstResult = _strategy.ExecuteAttack(context);

        Assert.IsTrue(ultimateSkill.Activated);
        Assert.IsNotNull(firstResult.SkillResult);

        // Simulate the ultimate entering cooldown.
        ultimateSkill.ElapsedTime = 0;

        var secondResult = _strategy.ExecuteAttack(context);

        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreSame(fallbackResult, secondResult);
        Assert.AreEqual(125M, player.DamageTaken);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Exactly(2));
        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_SelectorAvailabilityChanges_ReevaluatesUltimateEachTurn()
    {
        var ultimateSkill = CreateUltimate();
        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var context = CreateCombatContext(monster, player);
        var fallbackResult = CreateFallbackResult();

        _selectorMock.SetupSequence(s => s.GetUltimateSkill(monster, player))
            .Returns((UltimateSkill?)null)
            .Returns(ultimateSkill)
            .Returns((UltimateSkill?)null);

        _behaviorMock.Setup(s => s.ExecuteAttack(context)).Returns(fallbackResult);

        var firstResult = _strategy.ExecuteAttack(context);
        var secondResult = _strategy.ExecuteAttack(context);
        var thirdResult = _strategy.ExecuteAttack(context);

        Assert.AreSame(fallbackResult, firstResult);
        Assert.AreSame(fallbackResult, thirdResult);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(ultimateSkill, secondResult.SkillResult.Skill);

        Assert.AreEqual(1, ultimateSkill.ActivationCount);
        Assert.AreEqual(125M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        _selectorMock.Verify(s => s.GetUltimateSkill(monster, player), Times.Exactly(3));
        _behaviorMock.Verify(s => s.ExecuteAttack(context), Times.Exactly(2));
    }

    [TestMethod]
    public void ExecuteAttack_RepeatedBehaviorDelegation_PerformsOneAttackPerExecution()
    {
        var strategy = new EliteStrategy(new FakeSkillSelector(), MonsterBehaviorType.Berserker);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);

        Assert.AreEqual(150M, player.DamageTaken);
        Assert.AreEqual(3, player.AttackCount);
        Assert.AreEqual(350, player.CurrentHealth);
    }
}