using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class BudgetTests : GenerateLootTestBase
{
        [TestMethod]
    public void ExpensiveEquipment_IsGeneratedRegardlessOfValuableBudget()
    {
        // Arrange
        const int level = 20;
        const int numMonsters = 2;

        SetupAvailableItems(
            CreateWeapon("Expensive Weapon", level));

        // Act
        var loot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Weapon>(loot[0]);

        var weapon = (Weapon)loot[0];

        const decimal targetValuableBudget = 132.90M;
        const decimal hardValuableBudget =
            targetValuableBudget * 1.25M;

        Assert.IsTrue(
            weapon.Value > hardValuableBudget,
            $"Weapon value {weapon.Value} should exceed " +
            $"the hard valuable budget {hardValuableBudget}.");

        Assert.AreEqual(level, weapon.RequiredLevel);
    }

    [TestMethod]
    public void ExpensiveConsumable_IsGeneratedRegardlessOfValuableBudget()
    {
        // Arrange
        const int level = 20;
        const int numMonsters = 7;

        SetupAvailableItems(
            CreateConsumable("Expensive Consumable", level));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.0)
            .Returns(0.999999);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => max > min ? max - 1 : min);

        // Act
        var loot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Consumable>(loot[0]);

        var consumable = (Consumable)loot[0];

        const decimal targetValuableBudget = 135.81M;
        const decimal hardValuableBudget =
            targetValuableBudget * 1.25M;

        Assert.IsTrue(
            consumable.Value > hardValuableBudget,
            $"Consumable value {consumable.Value} should exceed " +
            $"the hard valuable budget {hardValuableBudget}.");

        Assert.AreEqual(level, consumable.RequiredLevel);
    }

    [TestMethod]
    public void EquipmentAndConsumables_DoNotReduceValuableBudget()
    {
        // Arrange
        const int level = 20;
        const int numMonsters = 18;

        var valuableTemplate = CreateValuable(
            "Test Valuable");

        SetupAvailableItems(
            CreateWeapon("Lower Level Weapon", 15),
            CreateConsumable("Lower Level Consumable", 15),
            valuableTemplate);

        // Act
        var lowerValueLoot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        SetupAvailableItems(
            CreateWeapon("Higher Level Weapon", 20),
            CreateConsumable("Higher Level Consumable", 20),
            valuableTemplate);

        var higherValueLoot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        // Assert
        var lowerFunctionalValue = lowerValueLoot
            .Where(item => item is Weapon or Armor or Consumable)
            .Sum(item => item.Value);

        var higherFunctionalValue = higherValueLoot
            .Where(item => item is Weapon or Armor or Consumable)
            .Sum(item => item.Value);

        var lowerLootValuables = lowerValueLoot
            .OfType<Valuable>()
            .ToList();

        var higherLootValuables = higherValueLoot
            .OfType<Valuable>()
            .ToList();

        Assert.IsTrue(
            higherFunctionalValue > lowerFunctionalValue);

        Assert.AreEqual(
            3,
            lowerValueLoot.OfType<Weapon>().Count());

        Assert.AreEqual(
            3,
            higherValueLoot.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            lowerValueLoot.OfType<Consumable>().Count());

        Assert.AreEqual(
            1,
            higherValueLoot.OfType<Consumable>().Count());

        Assert.IsTrue(lowerLootValuables.Count > 0);

        Assert.AreEqual(
            lowerLootValuables.Count,
            higherLootValuables.Count);

        Assert.AreEqual(
            lowerLootValuables.Sum(item => item.Value),
            higherLootValuables.Sum(item => item.Value));
    }

    [DataTestMethod]
    [DataRow(1, 2, false, 0.0)]
    [DataRow(1, 2, true, 0.5)]
    [DataRow(3, 5, false, 0.999999)]
    [DataRow(5, 7, true, 0.0)]
    [DataRow(5, 10, false, 0.5)]
    [DataRow(10, 1, true, 0.5)]
    [DataRow(10, 20, false, 0.999999)]
    [DataRow(15, 16, true, 0.5)]
    [DataRow(20, 18, false, 0.0)]
    [DataRow(20, 18, true, 0.5)]
    [DataRow(20, 18, true, 0.999999)]
    [DataRow(20, 50, false, 0.5)]
    [DataRow(20, 100, true, 0.999999)]
    public void ValuableValue_DoesNotExceedHardBudget(
        int level,
        int numMonsters,
        bool campaign,
        double randomValue)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", level),
            CreateArmor("Test Armor", level),
            CreateConsumable("Test Consumable", level),
            CreateValuable("Level One Valuable"),
            CreateValuable("Current Level Valuable", level));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(randomValue);

        var targetBudget = CalculateExpectedValuableBudget(
            level,
            numMonsters,
            campaign,
            randomValue);

        var hardBudget = targetBudget * 1.25M;

        // Act
        var loot = _factory.GenerateLoot(
            level,
            numMonsters,
            campaign);

        // Assert
        var totalValuableValue = loot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        Assert.IsTrue(
            loot.OfType<Valuable>().Any(),
            "The test must generate valuables to exercise the budget.");

        Assert.IsTrue(
            totalValuableValue <= hardBudget,
            $"Generated valuable value {totalValuableValue:F2} " +
            $"exceeded the hard budget {hardBudget:F2}.");

        Assert.IsTrue(
            loot.Count <= numMonsters,
            $"Generated {loot.Count} items for {numMonsters} monsters.");
    }

    [TestMethod]
    public void CampaignMode_IncreasesValuableBudget()
    {
        // Arrange
        const int level = 10;
        const int numMonsters = 20;

        SetupAvailableItems(CreateValuable("Test Valuable"));

        // Act
        var adventureLoot = _factory.GenerateLoot(level, numMonsters, false);
        var campaignLoot = _factory.GenerateLoot(level, numMonsters, true);

        // Assert
        var adventureValuableValue = adventureLoot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        var campaignValuableValue = campaignLoot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        Assert.AreEqual(11, adventureLoot.Count);
        Assert.AreEqual(12, campaignLoot.Count);

        Assert.AreEqual(99M, adventureValuableValue);
        Assert.AreEqual(108M, campaignValuableValue);

        Assert.IsTrue(campaignValuableValue > adventureValuableValue);
    }

    [DataTestMethod]
    [DataRow(0.0, 10, 90)]
    [DataRow(0.5, 11, 99)]
    [DataRow(0.999999, 12, 108)]
    public void UsesInjectedRandomProviderForLootVariance(double budgetVariance, int expectedLootCount,
        int expectedValuableValue)
    {
        // Arrange
        const int level = 10;
        const int numMonsters = 20;

        SetupAvailableItems(CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? budgetVariance
                : 0.5);

        // Act
        var loot = _factory.GenerateLoot(level, numMonsters, false);

        // Assert
        Assert.AreEqual(expectedLootCount, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));
        Assert.IsTrue(loot.All(item => item.Value == 9M), "Individual valuable prices should remain unchanged.");
        Assert.AreEqual(expectedValuableValue, loot.Sum(item => item.Value));
    }
    
    [TestMethod]
    public void GenerateLoot_TotalLootValue_CanExceedHardValuableBudget()
    {
        // Arrange
        const int level = 20;
        const int numMonsters = 18;

        SetupAvailableItems(
            CreateWeapon("Test Weapon", level),
            CreateArmor("Test Armor", level),
            CreateConsumable("Test Consumable", level),
            CreateValuable("Test Valuable"));

        const decimal targetValuableBudget = 190.50M;
        const decimal hardValuableBudget =
            targetValuableBudget * 1.25M;

        // Act
        var loot = _factory.GenerateLoot(
            level,
            numMonsters,
            false);

        // Assert
        var totalLootValue = loot.Sum(item => item.Value);

        var totalValuableValue = loot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        Assert.AreEqual(
            3,
            loot.Count(item => item is Weapon or Armor));

        Assert.AreEqual(
            1,
            loot.OfType<Consumable>().Count());

        Assert.IsTrue(totalValuableValue > 0M);

        Assert.IsTrue(
            totalLootValue > hardValuableBudget,
            $"Total loot value {totalLootValue:F2} should " +
            $"exceed the hard valuable budget {hardValuableBudget:F2}.");

        Assert.IsTrue(
            totalValuableValue <= hardValuableBudget,
            $"Valuable loot value {totalValuableValue:F2} must " +
            $"not exceed the hard valuable budget {hardValuableBudget:F2}.");

        Assert.IsTrue(loot.Count <= numMonsters);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(4, 5)]
    [DataRow(100, 125)]
    public void CalculateMaximumValuableBudget_AppliesHardLimitMultiplier(int budget, int expected)
    {
        Assert.AreEqual((decimal)expected, global::ConsoleGame.Factories.ItemFactory.CalculateMaximumValuableBudget(budget));
    }

    [TestMethod]
    public void CalculateMaximumValuableBudget_PreservesFractionalPrecision()
    {
        Assert.AreEqual(12.5125m, global::ConsoleGame.Factories.ItemFactory.CalculateMaximumValuableBudget(10.01m));
    }

    [TestMethod]
    public void CalculateMaximumValuableBudget_NegativeBudget_Throws()
    {
        Assert.AreEqual("budget", Assert.ThrowsException<ArgumentOutOfRangeException>(() => global::ConsoleGame.Factories.ItemFactory.CalculateMaximumValuableBudget(-0.01m)).ParamName);
    }
}
