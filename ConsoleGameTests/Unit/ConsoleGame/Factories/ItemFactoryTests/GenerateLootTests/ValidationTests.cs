using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class ValidationTests : GenerateLootTestBase
{
    [TestMethod]
    public void ZeroLevel_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(0, 1, false));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(0, exception.ActualValue);
    }

    [TestMethod]
    public void NegativeLevel_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(-1, 1, false));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(-1, exception.ActualValue);
    }

    [TestMethod]
    public void NegativeMonsterCount_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(1, -1, false));

        // Assert
        Assert.AreEqual("numMonsters", exception.ParamName);
        Assert.AreEqual(-1, exception.ActualValue);
    }

    [TestMethod]
    public void ZeroMonsters_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(1, 0, false));

        // Assert
        Assert.AreEqual("numMonsters", exception.ParamName);
        Assert.AreEqual(0, exception.ActualValue);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NoAvailableItems_ReturnsEmptyList(bool campaign)
    {
        // Arrange
        SetupAvailableItems();

        // Act
        var loot = _factory.GenerateLoot(5, 10, campaign);

        // Assert
        Assert.IsNotNull(loot);
        Assert.AreEqual(0, loot.Count);

        _itemDaoMock.Verify(d => d.GetItemsAvailableAtLevel(5), Times.Once);
    }
    
    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(5, false)]
    [DataRow(10, false)]
    [DataRow(20, false)]
    [DataRow(1, true)]
    [DataRow(5, true)]
    [DataRow(10, true)]
    [DataRow(20, true)]
    public void RequestsItemsAvailableAtRequestedLevel(
        int level,
        bool campaign)
    {
        // Arrange
        SetupAvailableItems(CreateValuable("Test Valuable"));

        // Act
        _factory.GenerateLoot(level, 10, campaign);

        // Assert
        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Once);
    }
    
    [DataTestMethod]
    [DataRow(0, 1, false)]
    [DataRow(-1, 1, false)]
    [DataRow(1, 0, false)]
    [DataRow(1, -1, false)]
    [DataRow(0, 1, true)]
    [DataRow(-1, 1, true)]
    [DataRow(1, 0, true)]
    [DataRow(1, -1, true)]
    public void InvalidArguments_DoesNotQueryDao(int level, int numMonsters, bool campaign)
    {
        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(
            level,
            numMonsters,
            campaign));

        // Assert
        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void DaoFailure_PropagatesOriginalExceptionWithoutItemGeneration()
    {
        var error = new InvalidOperationException("Loot lookup failed.");
        _itemDaoMock.Setup(d => d.GetItemsAvailableAtLevel(5)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateLoot(5, 10, false)));

        _randomProviderMock.Verify(r => r.NextDouble(), Times.Once);
        _randomProviderMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
        _randomProviderMock.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }
}
