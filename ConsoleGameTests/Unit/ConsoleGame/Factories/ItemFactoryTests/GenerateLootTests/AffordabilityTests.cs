using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class AffordabilityTests : GenerateLootTestBase
{
    [TestMethod]
    public void NoAffordableValuables_ReturnsEmptyList()
    {
        // Arrange
        SetupAvailableItems(CreateValuable("Expensive Valuable", 5));

        // Act
        var loot = _factory.GenerateLoot(5, 1, false);

        // Assert
        Assert.IsNotNull(loot);
        Assert.AreEqual(0, loot.Count);

        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.Never);

        // Only the budget variance should be calculated.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [TestMethod]
    public void ValuableMinimumValueExceedsBudget_ExcludesTemplate()
    {
        // Arrange
        var expensiveTemplate = CreateValuable("Expensive Valuable", 5);
        var affordableTemplate = CreateValuable("Affordable Valuable");
        SetupAvailableItems(expensiveTemplate, affordableTemplate);

        // Act
        var loot = _factory.GenerateLoot(5, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Valuable>(loot[0]);
        Assert.AreEqual(affordableTemplate.Name, loot[0].Name);
        Assert.AreEqual(9M, loot[0].Value);

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(100)]
    [DataRow(1000)]
    [DataRow(100000)]
    public void ValuableStoredTemplateValue_DoesNotDetermineAffordability(
        int storedValue)
    {
        // Arrange
        var template = CreateValuable("Test Valuable");
        template.Value = storedValue;

        SetupAvailableItems(template);

        // Act
        var loot = _factory.GenerateLoot(1, 1, true);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var valuable = (Valuable)loot[0];

        Assert.AreEqual(9M, valuable.Value);
        Assert.AreEqual(template.Name, valuable.Name);
        Assert.AreNotSame(template, valuable);
        Assert.AreEqual(storedValue, template.Value);
    }

    [TestMethod]
    public void GeneratedValuableExceedsBudget_RejectsCandidate()
    {
        // Arrange
        SetupAvailableItems(CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.999999);

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.AreEqual(0, loot.Count);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(20));
    }

    [TestMethod]
    public void RejectedValuableCandidate_RetriesGeneration()
    {
        // Arrange
        SetupAvailableItems(CreateValuable("Test Valuable"));

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.999999) // First candidate: 11.25 G.
            .Returns(0.5); // Second candidate: 9 G.

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Valuable>(loot[0]);
        Assert.AreEqual(9M, loot[0].Value);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(2));

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(3));
    }

    [TestMethod]
    public void RandomAttemptsFail_UsesLowerLevelFallback()
    {
        // Arrange
        var expensiveTemplate = CreateValuable("Expensive Valuable", 2);

        var affordableTemplate = CreateValuable("Affordable Valuable");

        // The expensive template deliberately appears first.
        SetupAvailableItems(expensiveTemplate, affordableTemplate);

        _randomProviderMock
            .Setup(r => r.Next(2))
            .Returns(0);

        // Act
        var loot = _factory.GenerateLoot(3, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.AreEqual(affordableTemplate.Name, loot[0].Name);

        Assert.AreEqual(9M, loot[0].Value);
        Assert.AreEqual(1, loot[0].RequiredLevel);

        // All twenty random selections should fail.
        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Exactly(20));

        // One budget roll, twenty failed candidates,
        // and one successful fallback candidate.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(22));
    }

    [TestMethod]
    public void NoAffordableGeneratedValuable_StopsGracefully()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("First Valuable"),
            CreateValuable("Second Valuable"),
            CreateValuable("Third Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.999999);

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.IsNotNull(loot);
        Assert.AreEqual(0, loot.Count);

        // Twenty randomized generation attempts.
        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Exactly(20));

        // One budget roll, twenty randomized candidates,
        // and three fallback candidates.
        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(24));
    }
    
    [DataTestMethod]
    [DataRow(0, "First Valuable")]
    [DataRow(1, "Second Valuable")]
    [DataRow(2, "Third Valuable")]
    public void UsesInjectedRandomProviderForItemSelection(int selectedIndex, string expectedName)
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("First Valuable"),
            CreateValuable("Second Valuable"),
            CreateValuable("Third Valuable"));

        _randomProviderMock
            .Setup(r => r.Next(3))
            .Returns(selectedIndex);

        // Act
        var loot = _factory.GenerateLoot(1, 1, true);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsInstanceOfType<Valuable>(loot[0]);

        Assert.AreEqual(expectedName, loot[0].Name);
        Assert.AreEqual(9M, loot[0].Value);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);
    }

    [TestMethod]
    public void ValuableValueExactlyMatchesBudget_AcceptsItem()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.5333333333333333);

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.IsInstanceOfType<Valuable>(loot[0]);

        Assert.AreEqual(9.15M, loot[0].Value);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }

    [TestMethod]
    public void ValuableValueExceedsBudgetByOneCent_RejectsItem()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() => randomCallCount++ == 0
                ? 0.5
                : 0.5355555555555556);

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.AreEqual(0, loot.Count);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(20));

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(22));
    }
}