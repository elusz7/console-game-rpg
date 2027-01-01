using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class EliteMonsterTests
{
    private static EliteMonster CreateElite(IMonsterSkillSelector selector, MonsterBehaviorType behavior = MonsterBehaviorType.Default) =>
        new(selector, behavior) { Name = "Elite Test Monster", Level = 1, ThreatLevel = ThreatLevel.Elite, DamageType = DamageType.Martial, AttackPower = 50M, CurrentHealth = 100, MaxHealth = 100 };

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default)]
    [DataRow(MonsterBehaviorType.Offensive)]
    [DataRow(MonsterBehaviorType.Defensive)]
    [DataRow(MonsterBehaviorType.Berserker)]
    [DataRow(MonsterBehaviorType.Commander)]
    public void Constructor_ValidBehavior_WrapsBehaviorInEliteStrategy(MonsterBehaviorType behavior)
    {
        var monster = CreateElite(new MonsterSkillSelector(), behavior);
        Assert.AreEqual(behavior, monster.BehaviorType);
        Assert.IsInstanceOfType<EliteStrategy>(monster.Strategy);
    }

    [TestMethod]
    public void Constructor_RejectsBossBehavior()
    {
        Assert.ThrowsException<ArgumentException>(() => new EliteMonster(new MonsterSkillSelector(), MonsterBehaviorType.Boss));
    }

    [TestMethod]
    public void Constructor_NullSelector_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new EliteMonster(null!, MonsterBehaviorType.Default));
    }

    [TestMethod]
    public void SetStrategy_ChangesBehaviorButPreservesEliteWrapper()
    {
        var selector = new MonsterSkillSelector();
        var monster = CreateElite(selector);
        var previous = monster.Strategy;

        monster.SetStrategy(MonsterBehaviorType.Offensive, selector);

        Assert.AreEqual(MonsterBehaviorType.Offensive, monster.BehaviorType);
        Assert.IsInstanceOfType<EliteStrategy>(monster.Strategy);
        Assert.AreNotSame(previous, monster.Strategy);
    }

    [TestMethod]
    public void SetStrategy_BossBehaviorRejected_PreservesPreviousStrategy()
    {
        var selector = new MonsterSkillSelector();
        var monster = CreateElite(selector, MonsterBehaviorType.Defensive);
        var previous = monster.Strategy;

        Assert.ThrowsException<ArgumentException>(() => monster.SetStrategy(MonsterBehaviorType.Boss, selector));
        Assert.AreEqual(MonsterBehaviorType.Defensive, monster.BehaviorType);
        Assert.AreSame(previous, monster.Strategy);
    }

    [TestMethod]
    public void SetStrategy_NullSelector_PreservesPreviousStrategy()
    {
        var monster = CreateElite(new MonsterSkillSelector(), MonsterBehaviorType.Defensive);
        var previous = monster.Strategy;

        Assert.ThrowsException<ArgumentNullException>(() => monster.SetStrategy(MonsterBehaviorType.Offensive, null!));
        Assert.AreSame(previous, monster.Strategy);
        Assert.AreEqual(MonsterBehaviorType.Defensive, monster.BehaviorType);
    }

    [TestMethod]
    public void Attack_ChangingBehavior_ChangesFallbackDamage()
    {
        var selector = new FakeSkillSelector();
        var monster = CreateElite(selector, MonsterBehaviorType.Defensive);
        var firstTarget = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        monster.Attack(firstTarget, []);
        Assert.AreEqual(40M, firstTarget.DamageTaken);

        monster.SetStrategy(MonsterBehaviorType.Offensive, selector);
        var secondTarget = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        monster.Attack(secondTarget, []);
        Assert.AreEqual(60M, secondTarget.DamageTaken);
        Assert.AreEqual(1, secondTarget.AttackCount);
    }

    [TestMethod]
    public void Attack_AfterStrategyChange_StillSelectsReadyUltimate()
    {
        var ultimate = new DummyUltimateSkill { Cooldown = 3, ElapsedTime = 3 };
        var selector = new FakeSkillSelector(ultimateSkill: ultimate);
        var monster = CreateElite(selector);
        monster.SetStrategy(MonsterBehaviorType.Offensive, selector);
        var target = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var result = monster.Attack(target, []);

        Assert.AreEqual(1, ultimate.ActivationCount);
        Assert.AreSame(monster, ultimate.LastCaster);
        Assert.AreSame(target, ultimate.LastTarget);
        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(ultimate, result.SkillResult.Skill);
        Assert.AreEqual(1, target.AttackCount);
    }
}
