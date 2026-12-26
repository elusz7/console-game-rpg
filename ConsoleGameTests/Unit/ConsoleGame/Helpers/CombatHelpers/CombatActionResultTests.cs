using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatActionResultTests
{
    [TestMethod]
    public void Success_ReturnsSuccessfulResultAndConsumesTurn()
    {
        var result = CombatActionResult.Success();

        Assert.AreEqual(CombatActionOutcome.Success, result.Outcome);
        Assert.IsTrue(result.TurnConsumed);
        Assert.IsNotNull(result.DeadTargets);
        Assert.AreEqual(0, result.DeadTargets.Count);
    }

    [TestMethod]
    public void Failed_ReturnsFailedResultWithoutConsumingTurn()
    {
        var result = CombatActionResult.Failed();

        Assert.AreEqual(CombatActionOutcome.Failed, result.Outcome);
        Assert.IsFalse(result.TurnConsumed);
        Assert.IsNotNull(result.DeadTargets);
        Assert.AreEqual(0, result.DeadTargets.Count);
    }

    [TestMethod]
    public void Cancelled_ReturnsCancelledResultWithoutConsumingTurn()
    {
        var result = CombatActionResult.Cancelled();

        Assert.AreEqual(CombatActionOutcome.Cancelled, result.Outcome);
        Assert.IsFalse(result.TurnConsumed);
        Assert.IsNotNull(result.DeadTargets);
        Assert.AreEqual(0, result.DeadTargets.Count);
    }

    [TestMethod]
    public void Skipped_ReturnsSkippedResultAndConsumesTurn()
    {
        var result = CombatActionResult.Skipped();

        Assert.AreEqual(CombatActionOutcome.TurnSkipped, result.Outcome);
        Assert.IsTrue(result.TurnConsumed);
        Assert.IsNotNull(result.DeadTargets);
        Assert.AreEqual(0, result.DeadTargets.Count);
    }

    [TestMethod]
    public void FactoryResults_DoNotShareDeadTargetsCollections()
    {
        Func<CombatActionResult>[] factories =
        [
            CombatActionResult.Success,
            CombatActionResult.Failed,
            CombatActionResult.Cancelled,
            CombatActionResult.Skipped
        ];

        foreach (var factory in factories)
        {
            var first = factory();
            var second = factory();
            var monster = new Monster { Name = "Defeated Monster", CurrentHealth = 0 };

            first.DeadTargets.Add(monster);

            Assert.AreNotSame(first.DeadTargets, second.DeadTargets);
            Assert.AreEqual(1, first.DeadTargets.Count);
            Assert.AreSame(monster, first.DeadTargets[0]);
            Assert.AreEqual(0, second.DeadTargets.Count);
        }
    }

    [TestMethod]
    public void Success_WithDeadTarget_PreservesSuccessfulOutcomeAndConsumedTurn()
    {
        var monster = new Monster { Name = "Defeated Monster", CurrentHealth = 0 };
        var original = CombatActionResult.Success();

        var result = original with { DeadTargets = [monster] };

        Assert.AreEqual(CombatActionOutcome.Success, result.Outcome);
        Assert.IsTrue(result.TurnConsumed);
        Assert.AreEqual(1, result.DeadTargets.Count);
        Assert.AreSame(monster, result.DeadTargets[0]);
        Assert.AreEqual(0, original.DeadTargets.Count);
    }

    [TestMethod]
    public void Success_WithMultipleDeadTargets_PreservesAllDefeatedMonsters()
    {
        var first = new Monster { Name = "First Monster", CurrentHealth = 0 };
        var second = new Monster { Name = "Second Monster", CurrentHealth = 0 };

        var result = CombatActionResult.Success() with { DeadTargets = [first, second] };

        Assert.AreEqual(CombatActionOutcome.Success, result.Outcome);
        Assert.IsTrue(result.TurnConsumed);
        Assert.AreEqual(2, result.DeadTargets.Count);
        Assert.AreSame(first, result.DeadTargets[0]);
        Assert.AreSame(second, result.DeadTargets[1]);
    }

    [TestMethod]
    public void Failed_WithDeadTargets_PreservesFailedOutcomeAndUnconsumedTurn()
    {
        var monster = new Monster { Name = "Defeated Monster", CurrentHealth = 0 };

        var result = CombatActionResult.Failed() with { DeadTargets = [monster] };

        Assert.AreEqual(CombatActionOutcome.Failed, result.Outcome);
        Assert.IsFalse(result.TurnConsumed);
        Assert.AreEqual(1, result.DeadTargets.Count);
        Assert.AreSame(monster, result.DeadTargets[0]);
    }
}