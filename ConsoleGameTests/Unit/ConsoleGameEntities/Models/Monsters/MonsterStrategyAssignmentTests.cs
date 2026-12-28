using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterStrategyAssignmentTests
{
    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default, typeof(DefaultStrategy))]
    [DataRow(MonsterBehaviorType.Berserker, typeof(BerserkerStrategy))]
    [DataRow(MonsterBehaviorType.Offensive, typeof(OffensiveStrategy))]
    [DataRow(MonsterBehaviorType.Defensive, typeof(DefensiveStrategy))]
    [DataRow(MonsterBehaviorType.Cautious, typeof(CautiousStrategy))]
    [DataRow(MonsterBehaviorType.Cunning, typeof(CunningStrategy))]
    [DataRow(MonsterBehaviorType.Guardian, typeof(GuardianStrategy))]
    [DataRow(MonsterBehaviorType.Assassin, typeof(AssassinStrategy))]
    [DataRow(MonsterBehaviorType.Disruptor, typeof(DisruptorStrategy))]
    [DataRow(MonsterBehaviorType.Commander, typeof(CommanderStrategy))]
    [DataRow(MonsterBehaviorType.Tactician, typeof(TacticianStrategy))]
    public void GetStrategyFor_KnownBehavior_ReturnsExactStrategyType(MonsterBehaviorType behavior, Type expectedType)
    {
        var result = Monster.GetStrategyFor(behavior, new MonsterSkillSelector());
        Assert.AreEqual(expectedType, result.GetType());
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Default, typeof(DefaultStrategy))]
    [DataRow(MonsterBehaviorType.Berserker, typeof(BerserkerStrategy))]
    [DataRow(MonsterBehaviorType.Offensive, typeof(OffensiveStrategy))]
    [DataRow(MonsterBehaviorType.Defensive, typeof(DefensiveStrategy))]
    [DataRow(MonsterBehaviorType.Cautious, typeof(CautiousStrategy))]
    [DataRow(MonsterBehaviorType.Cunning, typeof(CunningStrategy))]
    [DataRow(MonsterBehaviorType.Guardian, typeof(GuardianStrategy))]
    [DataRow(MonsterBehaviorType.Assassin, typeof(AssassinStrategy))]
    [DataRow(MonsterBehaviorType.Disruptor, typeof(DisruptorStrategy))]
    [DataRow(MonsterBehaviorType.Commander, typeof(CommanderStrategy))]
    [DataRow(MonsterBehaviorType.Tactician, typeof(TacticianStrategy))]
    public void SetStrategy_KnownBehavior_AssignsMatchingStrategyAndBehavior(MonsterBehaviorType behavior, Type expectedType)
    {
        var monster = new Monster();
        monster.SetStrategy(behavior, new MonsterSkillSelector());
        Assert.AreEqual(behavior, monster.BehaviorType);
        Assert.AreEqual(expectedType, monster.Strategy.GetType());
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Boss)]
    [DataRow((MonsterBehaviorType)999)]
    public void GetStrategyFor_UnmappedBehavior_CurrentlyFallsBackToDefault(MonsterBehaviorType behavior)
    {
        var strategy = Monster.GetStrategyFor(behavior, new MonsterSkillSelector());
        Assert.AreEqual(typeof(DefaultStrategy), strategy.GetType());
    }

    [TestMethod]
    public void GetStrategyFor_NullSelector_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => Monster.GetStrategyFor(MonsterBehaviorType.Default, null!));
    }

    [TestMethod]
    public void SetStrategy_NullSelector_DoesNotChangeExistingState()
    {
        var monster = new Monster();
        monster.SetStrategy(MonsterBehaviorType.Defensive, new MonsterSkillSelector());
        var previous = monster.Strategy;

        Assert.ThrowsException<ArgumentNullException>(() => monster.SetStrategy(MonsterBehaviorType.Offensive, null!));
        Assert.AreSame(previous, monster.Strategy);
        Assert.AreEqual(MonsterBehaviorType.Defensive, monster.BehaviorType);
    }

    [TestMethod]
    public void GetStrategyFor_RepeatedCalls_ReturnIndependentInstances()
    {
        var selector = new MonsterSkillSelector();
        var first = Monster.GetStrategyFor(MonsterBehaviorType.Offensive, selector);
        var second = Monster.GetStrategyFor(MonsterBehaviorType.Offensive, selector);
        Assert.AreNotSame(first, second);
    }
}
