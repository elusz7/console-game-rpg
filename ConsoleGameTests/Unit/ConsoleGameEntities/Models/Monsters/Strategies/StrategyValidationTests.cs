using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class StrategyValidationTests
{
    private static IMonsterStrategy CreateStrategy(string name)
    {
        var selector = new FakeSkillSelector();

        return name switch
        {
            "Default" => new DefaultStrategy(selector),
            "Berserker" => new BerserkerStrategy(selector),
            "Boss" => new BossStrategy(selector),
            "Cautious" => new CautiousStrategy(selector),
            "Cunning" => new CunningStrategy(selector),
            "Defensive" => new DefensiveStrategy(selector),
            "Elite" => new EliteStrategy(
                selector,
                MonsterBehaviorType.Berserker),
            "Offensive" => new OffensiveStrategy(selector),

            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    [DataTestMethod]
    [DataRow("Default")]
    [DataRow("Berserker")]
    [DataRow("Boss")]
    [DataRow("Cautious")]
    [DataRow("Cunning")]
    [DataRow("Defensive")]
    [DataRow("Elite")]
    [DataRow("Offensive")]
    public void ExecuteAttack_NullMonster_ThrowsArgumentNullException(
        string strategyName)
    {
        var strategy = CreateStrategy(strategyName);
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(
            () => strategy.ExecuteAttack(null!, player));
    }

    [DataTestMethod]
    [DataRow("Default")]
    [DataRow("Berserker")]
    [DataRow("Boss")]
    [DataRow("Cautious")]
    [DataRow("Cunning")]
    [DataRow("Defensive")]
    [DataRow("Elite")]
    [DataRow("Offensive")]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException(
        string strategyName)
    {
        var strategy = CreateStrategy(strategyName);
        var monster = new DummyMonster();

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        Assert.ThrowsException<ArgumentNullException>(
            () => strategy.ExecuteAttack(monster, null!));

        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow("Default")]
    [DataRow("Berserker")]
    [DataRow("Boss")]
    [DataRow("Cautious")]
    [DataRow("Cunning")]
    [DataRow("Defensive")]
    [DataRow("Elite")]
    [DataRow("Offensive")]
    public void Constructor_NullSelector_ThrowsArgumentNullException(
        string strategyName)
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => CreateStrategyWithNullSelector(strategyName));
    }

    private static IMonsterStrategy CreateStrategyWithNullSelector(
        string name)
    {
        return name switch
        {
            "Default" => new DefaultStrategy(null!),
            "Berserker" => new BerserkerStrategy(null!),
            "Boss" => new BossStrategy(null!),
            "Cautious" => new CautiousStrategy(null!),
            "Cunning" => new CunningStrategy(null!),
            "Defensive" => new DefensiveStrategy(null!),
            "Elite" => new EliteStrategy(
                null!,
                MonsterBehaviorType.Berserker),
            "Offensive" => new OffensiveStrategy(null!),

            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }
    
    private sealed class RecordingHealingSelector : MonsterSkillSelector
    {
        public int? RequestedHealing { get; private set; }

        public override SupportSkill? GetHealingSkill(
            IMonster monster,
            int desiredHealingPower)
        {
            RequestedHealing = desiredHealingPower;
            return null;
        }
    }
    
    [DataTestMethod]
    [DataRow("Default")]
    [DataRow("Cautious")]
    [DataRow("Cunning")]
    [DataRow("Defensive")]
    [DataRow("Offensive")]
    public void ExecuteAttack_ExtremeHealthDifference_ClampsHealingRequest(
        string strategyName)
    {
        // Arrange
        var selector = new RecordingHealingSelector();

        IMonsterStrategy strategy = strategyName switch
        {
            "Default" => new DefaultStrategy(selector),
            "Cautious" => new CautiousStrategy(selector),
            "Cunning" => new CunningStrategy(selector),
            "Defensive" => new DefensiveStrategy(selector),
            "Offensive" => new OffensiveStrategy(selector),
            _ => throw new ArgumentOutOfRangeException(nameof(strategyName))
        };

        var monster = new DummyMonster
        {
            MaxHealth = int.MaxValue,
            CurrentHealth = int.MinValue,
            Strategy = strategy
        };

        var player = new DummyPlayer();

        // Act
        strategy.ExecuteAttack(monster, player);

        // Assert
        Assert.AreEqual(int.MaxValue, selector.RequestedHealing);
    }
}