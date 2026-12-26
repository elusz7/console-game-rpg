using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class JackpotTests : GenerateLootTestBase
{
    [TestMethod]
    public void LowValueLootWithValuable_ReplacesLowestValuableWithJackpot()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Low Valuable"),
            CreateValuable("Jackpot Valuable", 3));

        _randomProviderMock
            .SetupSequence(r => r.Next(2))
            .Returns(0) // First original valuable.
            .Returns(0) // Second original valuable.
            .Returns(1); // Select the jackpot candidate.

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.0) // First original: 6.75 G.
            .Returns(0.5) // Second original: 9 G.
            .Returns(0.5) // Level 1 replacement candidate.
            .Returns(0.5); // Level 3 replacement candidate.

        // Act
        var loot = _factory.GenerateLoot(10, 2, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.AreEqual(1, loot.Count(item => item.Name == "Low Valuable"));
        Assert.AreEqual(1, loot.Count(item => item.Name == "Jackpot Valuable"));

        var remainingOriginal = loot.Single(item => item.Name == "Low Valuable");
        var jackpot = loot.Single(item => item.Name == "Jackpot Valuable");

        Assert.AreEqual(9M, remainingOriginal.Value);
        Assert.AreEqual(19.95M, jackpot.Value);
        Assert.AreEqual(28.95M, loot.Sum(item => item.Value));
    }

    [TestMethod]
    public void LowValueLootWithoutSuitableJackpot_RetainsOriginalValuable()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"));

        // Act
        var loot = _factory.GenerateLoot(10, 2, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));
        Assert.IsTrue(loot.All(item => item.Name == "Original Valuable"));
        Assert.IsTrue(loot.All(item => item.Value == 9M));
        Assert.AreEqual(18M, loot.Sum(item => item.Value));

        // One budget roll, two original valuables,
        // and one unsuccessful jackpot candidate.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(4));

        // Only the original valuables required selection.
        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(2));
    }

    [TestMethod]
    public void LootAboveJackpotThreshold_DoesNotReplaceValuable()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.6) // Original valuable: 9.45 G.
            .Returns(0.999999); // Potential jackpot: 11.25 G.

        // Act
        var loot = _factory.GenerateLoot(4, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.AreEqual("Original Valuable", loot[0].Name);
        Assert.AreEqual(9.45M, loot[0].Value);

        // Jackpot generation should never consume
        // the third variance roll.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [TestMethod]
    public void LootBelowMaximumCount_DoesNotTriggerJackpot()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable", 5));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.5) // Original valuable: 32.59 G.
            .Returns(0.75); // Potential jackpot.

        const int numMonsters = 4;
        const decimal targetBudget = 45.30M;
        const decimal hardBudget = 56.625M;

        // Act
        var loot = _factory.GenerateLoot(
            10,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.AreEqual(32.59M, loot[0].Value);
        Assert.IsTrue(loot.Count < numMonsters);
        Assert.IsTrue(loot.Sum(item => item.Value) < targetBudget * 0.75M);
        Assert.IsTrue(hardBudget - loot[0].Value < Valuable.CalculateMinimumValue(5));

        // Only the budget and original valuable
        // should have consumed variance rolls.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }

    [TestMethod]
    public void JackpotReplacement_ExcludesFunctionalLootFromBudget()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Expensive Weapon", 10),
            CreateValuable("Original Valuable"),
            CreateValuable("Jackpot Valuable", 5));

        const decimal targetValuableBudget = 40.50M;

        // Act
        var loot = _factory.GenerateLoot(10, 2, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.AreEqual(1, loot.OfType<Weapon>().Count());
        Assert.AreEqual(1, loot.OfType<Valuable>().Count());

        var weapon = loot.OfType<Weapon>().Single();
        var valuable = loot.OfType<Valuable>().Single();

        // Confirm that the weapon alone exceeds
        // the dedicated valuable budget.
        Assert.IsTrue(weapon.Value > targetValuableBudget);
        Assert.AreEqual("Expensive Weapon", weapon.Name);
        Assert.AreEqual("Jackpot Valuable", valuable.Name);
        Assert.AreEqual(32.59M, valuable.Value);
        Assert.IsTrue(valuable.Value <= targetValuableBudget);
        Assert.IsTrue(loot.Sum(item => item.Value) > targetValuableBudget);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void JackpotReplacement_PreservesLootCount(int numMonsters)
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"),
            CreateValuable("Jackpot Valuable", 5));

        // Act
        var loot = _factory.GenerateLoot(20, numMonsters, false);

        // Assert
        Assert.AreEqual(numMonsters, loot.Count);
        Assert.AreEqual(1, loot.Count(item => item.Name == "Jackpot Valuable"));
        Assert.AreEqual(numMonsters - 1, loot.Count(item => item.Name == "Original Valuable"));
        Assert.IsTrue(loot.All(item => item is Valuable));

        var expectedTotal = (numMonsters - 1) * 9M + 32.59M;

        Assert.AreEqual(expectedTotal, loot.Sum(item => item.Value));
    }

    [TestMethod]
    public void JackpotReplacement_DoesNotExceedValuableBudget()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"),
            CreateValuable("Affordable Jackpot", 3),
            CreateValuable("Unaffordable Jackpot", 5));

        const decimal targetBudget = 40.50M;
        const decimal hardBudget = 50.625M;

        // Act
        var loot = _factory.GenerateLoot(10, 2, false);

        // Assert
        Assert.AreEqual(2, loot.Count);

        Assert.AreEqual(
            1,
            loot.Count(item => item.Name == "Original Valuable"));

        Assert.AreEqual(
            1,
            loot.Count(item => item.Name == "Affordable Jackpot"));

        Assert.IsFalse(
            loot.Any(item => item.Name == "Unaffordable Jackpot"));

        var totalValuableValue = loot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        Assert.AreEqual(28.95M, totalValuableValue);

        Assert.IsTrue(
            totalValuableValue <= targetBudget);

        // Verify that the rejected candidate would
        // exceed the target but not the hard budget.
        const decimal expensiveReplacementTotal =
            9M + 32.59M;

        Assert.IsTrue(
            expensiveReplacementTotal > targetBudget);

        Assert.IsTrue(
            expensiveReplacementTotal <= hardBudget);

        // Budget roll, two originals,
        // and three replacement candidates.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(6));
    }

    [TestMethod]
    public void LootExactlyAtJackpotThreshold_DoesNotReplaceValuable()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"),
            CreateValuable("Potential Jackpot", 2));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5)
            .Returns(0.999999)
            .Returns(0.5)
            .Returns(0.5);

        // Act
        var loot = _factory.GenerateLoot(5, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.AreEqual(
            "Original Valuable",
            loot[0].Name);

        Assert.AreEqual(11.25M, loot[0].Value);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }

    [TestMethod]
    public void JackpotCandidateExactlyMatchesBudget_AcceptsCandidate()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Original Valuable"),
            CreateValuable("Exact Budget Jackpot", 2));

        const decimal targetBudget = 12.18M;

        var levelTwoBaseValue =
            5M + 4M * (decimal)Math.Pow(2, 1.2);

        var jackpotVariance = (double)(
            (targetBudget / levelTwoBaseValue - 0.75M)
            / 0.50M);

        Assert.IsTrue(
            jackpotVariance is >= 0 and < 1);

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.0) // Original: 6.75 G.
            .Returns(0.0) // Equal-value candidate.
            .Returns(jackpotVariance); // Jackpot: 12.18 G.

        // Act
        var loot = _factory.GenerateLoot(4, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.AreEqual(
            "Exact Budget Jackpot",
            loot[0].Name);

        Assert.AreEqual(
            targetBudget,
            loot[0].Value);
    }
    
    [TestMethod]
    public void JackpotCandidateHasLowerValue_RetainsOriginalValuable()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.999999) // Original: 11.25 G.
            .Returns(0.0); // Replacement: 6.75 G.

        // Act
        var loot = _factory.GenerateLoot(10, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.AreEqual(
            "Test Valuable",
            loot[0].Name);

        Assert.AreEqual(
            11.25M,
            loot[0].Value);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(3));

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }
}