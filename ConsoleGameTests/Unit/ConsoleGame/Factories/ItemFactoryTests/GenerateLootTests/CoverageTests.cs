using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class CoverageTests : GenerateLootTestBase
{
        [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(18)]
    public void ReturnsLootWithinMonsterLimit(
        int numMonsters)
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(20, numMonsters, false);

        // Assert
        Assert.AreEqual(numMonsters, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));
    }
    
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneMonster_ReturnsAtMostOneItem(
        bool campaign)
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("First Valuable"),
            CreateValuable("Second Valuable"),
            CreateValuable("Third Valuable"));

        // Act
        var loot = _factory.GenerateLoot(20, 1, campaign);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Valuable>(loot[0]);
    }

    [DataTestMethod]
    [DataRow(5, 7, 5)]
    [DataRow(10, 10, 6)]
    [DataRow(15, 16, 10)]
    [DataRow(20, 18, 11)]
    public void SufficientBudget_ReachesMinimumLootCount(int level, int numMonsters,
        int expectedMinimumCount)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", level),
            CreateArmor("Test Armor", level),
            CreateConsumable("Test Consumable", level),
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        // Assert
        Assert.IsTrue(
            loot.Count >= expectedMinimumCount,
            $"Expected at least {expectedMinimumCount} items, " +
            $"but generated {loot.Count}.");

        Assert.IsTrue(
            loot.Count <= numMonsters);

        Assert.IsTrue(
            loot.OfType<Valuable>().Any());
    }

    [TestMethod]
    public void InsufficientBudget_ReturnsPartialLoot()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(1, 7, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));
        Assert.AreEqual(18M, loot.Sum(item => item.Value));
        Assert.IsTrue(loot.Sum(item => item.Value) <= 19.05M);
        Assert.IsTrue(loot.Count < 5);
    }

    [TestMethod]
    public void ValuableBudgetReachedBeforeMinimumCount_ContinuesGeneration()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        const decimal targetBudget = 92.40M;
        const decimal hardBudget = 115.50M;

        // Act
        var loot = _factory.GenerateLoot(11, 20, false);

        // Assert
        Assert.AreEqual(12, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));

        var totalValue = loot.Sum(item => item.Value);

        Assert.AreEqual(108M, totalValue);
        Assert.IsTrue(totalValue - loot[11].Value >= targetBudget);
        Assert.IsTrue(totalValue <= hardBudget);
    }

    [TestMethod]
    public void MinimumCountReachedBeforeBudget_GeneratesAdditionalValuables()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        const int minimumLootCount = 6;
        const decimal targetBudget = 59.70M;

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.AreEqual(7, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));

        var minimumAllocationValue = loot.Take(minimumLootCount).Sum(item => item.Value);

        Assert.AreEqual(54M, minimumAllocationValue);
        Assert.IsTrue(minimumAllocationValue < targetBudget);
        Assert.AreEqual(63M, loot.Sum(item => item.Value));
        Assert.IsTrue(loot.Sum(item => item.Value) >= targetBudget);
    }

    [TestMethod]
    public void MinimumCountAndBudgetReached_StopsGeneration()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        const int numMonsters = 10;
        const int minimumLootCount = 6;

        const decimal targetBudget = 59.70M;
        const decimal hardBudget = 74.625M;
        const decimal individualValue = 9M;

        // Act
        var loot = _factory.GenerateLoot(10, numMonsters, false);

        // Assert
        Assert.AreEqual(7, loot.Count);

        var totalValue = loot.Sum(item => item.Value);

        Assert.AreEqual(63M, totalValue);
        Assert.IsTrue(loot.Count >= minimumLootCount);
        Assert.IsTrue(totalValue >= targetBudget);

        // Additional monster slots still exist.
        Assert.IsTrue(loot.Count < numMonsters);

        // Another valuable would still be affordable.
        Assert.IsTrue(totalValue + individualValue <= hardBudget);

        // No unnecessary additional generation.
        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(7));

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(8));
    }

    [TestMethod]
    public void AdditionalLoot_ContainsOnlyValuables()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10),
            CreateArmor("Test Armor", 10),
            CreateConsumable("Test Consumable", 10),
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.AreEqual(10, loot.Count);
        Assert.AreEqual(2, loot.Count(item => item is Weapon or Armor));
        Assert.AreEqual(1, loot.OfType<Consumable>().Count());
        Assert.AreEqual(7, loot.OfType<Valuable>().Count());
        Assert.AreEqual(63M, loot.OfType<Valuable>().Sum(item => item.Value));
    }

    [TestMethod]
    public void ValuableGeneration_ReservesBudgetForRemainingSlots()
    {
        // Arrange
        var expensiveTemplate = CreateValuable("Expensive Valuable", 4);

        var affordableTemplate = CreateValuable("Affordable Valuable");

        // Expensive template deliberately appears first.
        SetupAvailableItems(expensiveTemplate, affordableTemplate);

        const decimal hardBudget = 30.225M;
        const decimal minimumValuableValue = 6.75M;

        var firstSlotBudget = hardBudget - 2 * minimumValuableValue;
        var expensiveMinimumValue = Valuable.CalculateMinimumValue(4);

        // Verify the test scenario.
        Assert.IsTrue(expensiveMinimumValue <= hardBudget);
        Assert.IsTrue(expensiveMinimumValue > firstSlotBudget);

        // Act
        var loot = _factory.GenerateLoot(6, 4, false);

        // Assert
        Assert.AreEqual(3, loot.Count);
        Assert.IsTrue(loot.All(item => item.Name == affordableTemplate.Name));
        Assert.AreEqual(27M, loot.Sum(item => item.Value));

        // The expensive template should never enter
        // the random selection pool.
        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(3));
    }

    [TestMethod]
    public void ReservedBudgetPreventsGeneration_RelaxesReservation()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        const decimal hardBudget = 14.10M;

        var minimumValuableValue = Valuable.CalculateMinimumValue(1);
        var reservedBudget = 2 * minimumValuableValue;
        var firstSlotBudget = hardBudget - reservedBudget;

        // Verify the test scenario.
        Assert.IsTrue(firstSlotBudget < minimumValuableValue);
        Assert.IsTrue(hardBudget >= minimumValuableValue);

        // Act
        var loot = _factory.GenerateLoot(1, 4, false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Valuable>(loot[0]);
        Assert.AreEqual(9M, loot[0].Value);
        Assert.IsTrue(loot.Sum(item => item.Value) <= hardBudget);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }
    
    [TestMethod]
    public void MissingEquipmentAllocation_TransfersSlotsToValuables()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Test Consumable", 9),
            CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.4);

        // Act
        var loot = _factory.GenerateLoot(9, 18, false);

        // Assert
        Assert.AreEqual(0, loot.Count(item => item is Weapon or Armor));
        Assert.AreEqual(1, loot.OfType<Consumable>().Count());

        var valuables = loot.OfType<Valuable>().ToList();

        Assert.AreEqual(10, valuables.Count);
        Assert.AreEqual(85.50M, valuables.Sum(item => item.Value));

        // The monetary target was already satisfied
        // before generating the final valuable.
        Assert.IsTrue(valuables.Take(9).Sum(item => item.Value) >= 71.04M);
        Assert.AreEqual(11, loot.Count);
        Assert.IsTrue(valuables.Sum(item => item.Value) <= 88.80M);
    }

    [TestMethod]
    public void MissingConsumableAllocation_TransfersSlotsToValuables()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 7),
            CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.4);

        // Act
        var loot = _factory.GenerateLoot(7, 18, false);

        // Assert
        Assert.AreEqual(3, loot.OfType<Weapon>().Count());
        Assert.AreEqual(0, loot.OfType<Consumable>().Count());

        var valuables = loot.OfType<Valuable>().ToList();

        Assert.AreEqual(8, valuables.Count);
        Assert.AreEqual(68.40M, valuables.Sum(item => item.Value));

        // The monetary target was already satisfied
        // before filling the transferred slot.
        Assert.IsTrue(valuables.Take(7).Sum(item => item.Value) >= 57.12M);
        Assert.AreEqual(11, loot.Count);
        Assert.IsTrue(valuables.Sum(item => item.Value) <= 71.40M);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 2)]
    [DataRow(5, 3)]
    [DataRow(10, 6)]
    [DataRow(18, 11)]
    [DataRow(int.MaxValue, 1288490189)]
    public void CalculateMinimumLootCount_RoundsCoverageUp(int count, int expected)
    {
        Assert.AreEqual(expected, global::ConsoleGame.Factories.ItemFactory.CalculateMinimumLootCount(count));
    }

    [TestMethod]
    public void CalculateMinimumLootCount_NegativeCount_Throws()
    {
        Assert.AreEqual("monsterCount", Assert.ThrowsException<ArgumentOutOfRangeException>(() => global::ConsoleGame.Factories.ItemFactory.CalculateMinimumLootCount(-1)).ParamName);
    }
}
