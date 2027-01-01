using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.FloorTests;

[TestClass]
public class GeneralTests
{
    private Mock<IItemFactory> _itemFactoryMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private Merchant _merchant = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemFactoryMock = new Mock<IItemFactory>();
        _merchant = new Merchant(_itemFactoryMock.Object);
        _randomProviderMock = new Mock<IRandomProvider>();
    }

    private Floor CreateFloor(
        int level = 1,
        List<Room>? rooms = null)
    {
        return new Floor(_randomProviderMock.Object, _merchant)
        {
            Level = level,
            Rooms = rooms ?? []
        };
    }

    private static Room CreateRoom(string name)
    {
        return new Room { Name = name };
    }

    // valid params
    [TestMethod]
    public void InstantiateFloor_NullMerchant_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new Floor(_randomProviderMock.Object, null!));
    }

    [TestMethod]
    public void InstantiateFloor_NullRandomProvider_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new Floor(null!, _merchant));
    }

    // Entrance retrieval

    [TestMethod]
    public void GetEntrance_EntranceExists_ReturnsEntranceRoom()
    {
        var entrance = CreateRoom("Entrance");

        var floor = CreateFloor(
            rooms:
            [
                entrance,
                CreateRoom("Hall")
            ]);

        var result = floor.GetEntrance();

        Assert.AreSame(entrance, result);
        Assert.AreEqual("Entrance", result.Name);
    }

    [TestMethod]
    public void GetEntrance_EntranceNotFirst_ReturnsCorrectRoom()
    {
        var entrance = CreateRoom("Entrance");

        var floor = CreateFloor(
            rooms:
            [
                CreateRoom("Hall"),
                CreateRoom("Chamber"),
                entrance
            ]);

        var result = floor.GetEntrance();

        Assert.AreSame(entrance, result);
    }

    [TestMethod]
    public void GetEntrance_NoEntrance_ThrowsInvalidOperationException()
    {
        var floor = CreateFloor(
            rooms:
            [
                CreateRoom("Hall"),
                CreateRoom("Chamber")
            ]);

        Assert.ThrowsException<InvalidOperationException>(
            floor.GetEntrance);
    }

    [TestMethod]
    public void GetEntrance_ReturnsOriginalRoomReference()
    {
        var entrance = CreateRoom("Entrance");

        var floor = CreateFloor(
            rooms:
            [
                entrance,
                CreateRoom("Hall")
            ]);

        var result = floor.GetEntrance();

        Assert.AreSame(entrance, result);
    }

    // Floor initialization

    [TestMethod]
    public void Floor_NewInstance_InitializesEmptyMonsters()
    {
        var floor = CreateFloor();

        Assert.IsNotNull(floor.Monsters);
        Assert.AreEqual(0, floor.Monsters.Count);
    }

    [TestMethod]
    public void Floor_NewInstance_InitializesEmptyRooms()
    {
        var floor = CreateFloor();

        Assert.IsNotNull(floor.Rooms);
        Assert.AreEqual(0, floor.Rooms.Count);
    }

    [TestMethod]
    public void Floor_NewInstance_InitializesEmptyLoot()
    {
        var floor = CreateFloor();

        Assert.IsNotNull(floor.Loot);
        Assert.AreEqual(0, floor.Loot.Count);
    }

    [TestMethod]
    public void Floor_NewInstance_InitializesEmptyMerchantItems()
    {
        var floor = CreateFloor();

        var merchantItems = floor.Merchant.GetMerchantItems();

        Assert.IsNotNull(merchantItems);
        Assert.AreEqual(0, merchantItems.Count);
    }

    [TestMethod]
    public void Floor_NewInstance_HasNotMetMerchant()
    {
        var floor = CreateFloor();

        Assert.IsFalse(floor.Merchant.HasMetMerchant);
    }

    [TestMethod]
    public void Floor_LevelInitializer_StoresSpecifiedLevel()
    {
        const int expectedLevel = 5;

        var floor = CreateFloor(level: expectedLevel);

        Assert.AreEqual(expectedLevel, floor.Level);
    }
    
    [TestMethod]
    public void InstantiateFloor_ValidMerchant_PreservesMerchantReference()
    {
        // Arrange
        var randomProvider = new Mock<IRandomProvider>();
        var itemFactory = new Mock<IItemFactory>();
        var merchant = new Merchant(itemFactory.Object);

        // Act
        var floor = new Floor(randomProvider.Object, merchant)
        {
            Level = 5
        };

        // Assert
        Assert.AreSame(merchant, floor.Merchant);

        randomProvider.VerifyNoOtherCalls();
        itemFactory.VerifyNoOtherCalls();
    }
}