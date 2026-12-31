using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Items;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.Characters;

[TestClass]
public class MerchantTests
{
    private const int FloorLevel = 5;
    private Mock<IItemFactory> _itemFactoryMock = null!;
    private Merchant _merchant = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemFactoryMock = new Mock<IItemFactory>();
        _merchant = new Merchant(_itemFactoryMock.Object);
    }

    private Item CreateItem(string name)
    {
        return new Valuable
        {
            Name = name,
            Description = "Test item",
            Weight = 1,
            RequiredLevel = 1
        };
    }

    private void SetupMerchantItems(params Item[] items)
    {
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(items.ToList());
    }

    // Merchant identity

    [TestMethod]
    public void GetMerchantName_MerchantNotMet_ReturnsMysteriousStranger()
    {
        var name = _merchant.GetMerchantName();

        Assert.AreEqual("A Mysterious Stranger", name);
    }

    [TestMethod]
    public void GetMerchantName_MerchantMet_ReturnsSenmothis()
    {
        _merchant.HasMetMerchant = true;

        var name = _merchant.GetMerchantName();

        Assert.AreEqual("Senmothis", name);
    }

    [TestMethod]
    public void GetMerchantName_MerchantStatusChanges_UpdatesReturnedName()
    {
        Assert.AreEqual(
            "A Mysterious Stranger",
            _merchant.GetMerchantName());

        _merchant.HasMetMerchant = true;

        Assert.AreEqual(
            "Senmothis",
            _merchant.GetMerchantName());
    }

    // Inventory generation

    [TestMethod]
    public void UpdateMerchantItems_CallsItemFactoryWithFloorLevel()
    {
        _merchant.UpdateMerchantItems(FloorLevel);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(5),
            Times.Once);
    }

    [TestMethod]
    public void UpdateMerchantItems_StoresGeneratedItems()
    {
        var item1 = CreateItem("Sword");
        var item2 = CreateItem("Potion");

        SetupMerchantItems(item1, item2);

        _merchant.UpdateMerchantItems(FloorLevel);

        var merchantItems = _merchant.GetMerchantItems();

        Assert.AreEqual(2, merchantItems.Count);
        CollectionAssert.Contains(merchantItems.ToList(), item1);
        CollectionAssert.Contains(merchantItems.ToList(), item2);
    }

    [TestMethod]
    public void UpdateMerchantItems_NoItemsGenerated_StoresEmptyList()
    {
        SetupMerchantItems();

        _merchant.UpdateMerchantItems(FloorLevel);

        Assert.AreEqual(0, _merchant.GetMerchantItems().Count);
    }

    [TestMethod]
    public void UpdateMerchantItems_CalledAgain_ReplacesExistingStock()
    {
        var originalItem = CreateItem("Old Sword");
        var newItem = CreateItem("New Sword");

        _itemFactoryMock
            .SetupSequence(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns([originalItem])
            .Returns([newItem]);

        _merchant.UpdateMerchantItems(FloorLevel);

        Assert.AreEqual(1, _merchant.GetMerchantItems().Count);
        Assert.AreSame(originalItem, _merchant.GetMerchantItems()[0]);

        _merchant.UpdateMerchantItems(FloorLevel);

        var merchantItems = _merchant.GetMerchantItems();

        Assert.AreEqual(1, merchantItems.Count);
        Assert.AreSame(newItem, merchantItems[0]);
        CollectionAssert.DoesNotContain(
            merchantItems.ToList(),
            originalItem);
    }

    // Inventory retrieval

    [TestMethod]
    public void GetMerchantItems_BeforeUpdate_ReturnsEmptyCollection()
    {
        var merchantItems = _merchant.GetMerchantItems();

        Assert.IsNotNull(merchantItems);
        Assert.AreEqual(0, merchantItems.Count);
    }

    [TestMethod]
    public void GetMerchantItems_AfterUpdate_ReturnsGeneratedItems()
    {
        var items = new List<Item>
        {
            CreateItem("Sword"),
            CreateItem("Shield")
        };

        SetupMerchantItems(items.ToArray());

        _merchant.UpdateMerchantItems(FloorLevel);

        var merchantItems = _merchant.GetMerchantItems();

        CollectionAssert.AreEqual(
            items,
            merchantItems.ToList());
    }

    [TestMethod]
    public void GetMerchantItems_ReturnsReadOnlyListInterface()
    {
        SetupMerchantItems(CreateItem("Sword"));

        _merchant.UpdateMerchantItems(FloorLevel);

        IReadOnlyList<Item> merchantItems = _merchant.GetMerchantItems();

        Assert.IsNotNull(merchantItems);
        Assert.AreEqual(1, merchantItems.Count);
    }

    // Inventory removal

    [TestMethod]
    public void RemoveMerchantItem_ExistingItem_RemovesItem()
    {
        var item = CreateItem("Sword");

        SetupMerchantItems(item);
        _merchant.UpdateMerchantItems(FloorLevel);

        _merchant.RemoveMerchantItem(item);

        Assert.AreEqual(0, _merchant.GetMerchantItems().Count);
    }

    [TestMethod]
    public void RemoveMerchantItem_NonExistingItem_DoesNotModifyInventory()
    {
        var existingItem = CreateItem("Sword");
        var unknownItem = CreateItem("Shield");

        SetupMerchantItems(existingItem);
        _merchant.UpdateMerchantItems(FloorLevel);

        _merchant.RemoveMerchantItem(unknownItem);

        Assert.AreEqual(1, _merchant.GetMerchantItems().Count);
        Assert.AreSame(existingItem, _merchant.GetMerchantItems()[0]);
    }

    [TestMethod]
    public void RemoveMerchantItem_OnlyItem_LeavesEmptyInventory()
    {
        var item = CreateItem("Sword");

        SetupMerchantItems(item);
        _merchant.UpdateMerchantItems(FloorLevel);

        _merchant.RemoveMerchantItem(item);

        Assert.IsNotNull(_merchant.GetMerchantItems());
        Assert.AreEqual(0, _merchant.GetMerchantItems().Count);
    }

    [TestMethod]
    public void RemoveMerchantItem_OneOfMultipleItems_PreservesOtherItems()
    {
        var item1 = CreateItem("Sword");
        var item2 = CreateItem("Shield");
        var item3 = CreateItem("Potion");

        SetupMerchantItems(item1, item2, item3);
        _merchant.UpdateMerchantItems(FloorLevel);

        _merchant.RemoveMerchantItem(item2);

        var merchantItems = _merchant.GetMerchantItems();

        Assert.AreEqual(2, merchantItems.Count);
        CollectionAssert.Contains(merchantItems.ToList(), item1);
        CollectionAssert.Contains(merchantItems.ToList(), item3);
        CollectionAssert.DoesNotContain(merchantItems.ToList(), item2);
    }

    // Merchant gifts

    [TestMethod]
    public void GetMerchantGifts_CallsItemFactoryWithCorrectArchetype()
    {
        _itemFactoryMock
            .Setup(f => f.GetMerchantGifts(
                ArchetypeType.Magical,
                It.IsAny<int>()))
            .Returns([]);

        _merchant.GetMerchantGifts(ArchetypeType.Magical, 5);

        _itemFactoryMock.Verify(
            f => f.GetMerchantGifts(
                ArchetypeType.Magical,
                It.IsAny<int>()),
            Times.Once);
    }

    [TestMethod]
    public void GetMerchantGifts_CallsItemFactoryWithCorrectLevel()
    {
        _itemFactoryMock
            .Setup(f => f.GetMerchantGifts(
                It.IsAny<ArchetypeType>(),
                10))
            .Returns([]);

        _merchant.GetMerchantGifts(ArchetypeType.Martial, 10);

        _itemFactoryMock.Verify(
            f => f.GetMerchantGifts(
                It.IsAny<ArchetypeType>(),
                10),
            Times.Once);
    }

    [TestMethod]
    public void GetMerchantGifts_ReturnsFactoryGeneratedGifts()
    {
        var gifts = new List<Item>
        {
            CreateItem("Gift Sword"),
            CreateItem("Gift Potion")
        };

        _itemFactoryMock
            .Setup(f => f.GetMerchantGifts(
                ArchetypeType.Martial,
                5))
            .Returns(gifts);

        var result = _merchant.GetMerchantGifts(
            ArchetypeType.Martial,
            5);

        Assert.AreSame(gifts, result);
        Assert.AreEqual(2, result.Count);
    }

    [TestMethod]
    public void GetMerchantGifts_NoGiftsAvailable_ReturnsEmptyList()
    {
        _itemFactoryMock
            .Setup(f => f.GetMerchantGifts(
                ArchetypeType.Martial,
                5))
            .Returns([]);

        var gifts = _merchant.GetMerchantGifts(
            ArchetypeType.Martial,
            5);

        Assert.IsNotNull(gifts);
        Assert.AreEqual(0, gifts.Count);
    }

    [TestMethod]
    public void GetMerchantGifts_DoesNotModifyMerchantInventory()
    {
        var merchantItem = CreateItem("Merchant Sword");
        var giftItem = CreateItem("Gift Sword");

        SetupMerchantItems(merchantItem);

        _itemFactoryMock
            .Setup(f => f.GetMerchantGifts(
                ArchetypeType.Martial,
                5))
            .Returns([giftItem]);

        _merchant.UpdateMerchantItems(FloorLevel);

        _merchant.GetMerchantGifts(ArchetypeType.Martial, 5);

        var merchantItems = _merchant.GetMerchantItems();

        Assert.AreEqual(1, merchantItems.Count);
        Assert.AreSame(merchantItem, merchantItems[0]);
    }
    
    [TestMethod]
    public void Constructor_NullItemFactory_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new Merchant(null!));

        Assert.AreEqual("itemFactory", exception.ParamName);
    }
    
    [TestMethod]
    public void Constructor_NewInstance_HasNotMetMerchant()
    {
        // Act
        var merchant = new Merchant(_itemFactoryMock.Object);

        // Assert
        Assert.IsFalse(merchant.HasMetMerchant);

        _itemFactoryMock.VerifyNoOtherCalls();
    }
    [TestMethod]
    public void Constructor_NewInstance_HasNotReceivedStarterPack()
    {
        // Act
        var merchant = new Merchant(_itemFactoryMock.Object);

        // Assert
        Assert.IsFalse(merchant.HasReceivedStarterPack);

        _itemFactoryMock.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void UpdateMerchantItems_FactoryThrows_PreservesExistingStock()
    {
        // Arrange
        var merchant = new Merchant(_itemFactoryMock.Object);

        var originalItem = CreateItem("Original Sword");
        var secondItem = CreateItem("Original Shield");

        _itemFactoryMock.Setup(f => f.CreateMerchantItems(5))
            .Returns([originalItem, secondItem]);

        merchant.UpdateMerchantItems(5);

        var originalStock = merchant.GetMerchantItems().ToList();
        var originalPrice = merchant.StockRefreshPrice(5);

        var expectedException = new InvalidOperationException("Merchant stock generation failed.");

        _itemFactoryMock.Setup(f => f.CreateMerchantItems(5))
            .Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => merchant.UpdateMerchantItems(5));

        // Assert
        Assert.AreSame(expectedException, exception);

        CollectionAssert.AreEqual(originalStock, merchant.GetMerchantItems().ToList());

        Assert.AreEqual(originalPrice, merchant.StockRefreshPrice(5));

        Assert.AreSame(originalItem, merchant.GetMerchantItems()[0]);
        Assert.AreSame(secondItem, merchant.GetMerchantItems()[1]);

        _itemFactoryMock.Verify(f => f.CreateMerchantItems(5), Times.Exactly(2));
        _itemFactoryMock.VerifyNoOtherCalls();
    }
}