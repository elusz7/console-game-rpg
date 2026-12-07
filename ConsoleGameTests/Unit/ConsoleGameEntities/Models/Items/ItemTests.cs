using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Items;

[TestClass]
public class ItemTests
{
    [TestMethod]
    public void Use_DecrementsDurability()
    {
        var item = new Item
        {
            Name = "Test Sword",
            Durability = 5
        };

        item.Use();

        Assert.AreEqual(4, item.Durability);
    }

    [TestMethod]
    public void Use_Throws_When_Durability_Zero()
    {
        var item = new Item
        {
            Name = "Broken Sword",
            Durability = 0
        };

        Assert.ThrowsException<ItemDurabilityException>(item.Use);
    }
    
    [TestMethod]
    public void Use_LastDurabilityPoint_ThrowsAndSetsDurabilityToZero()
    {
        var item = new Item { Durability = 1 };

        Assert.ThrowsException<ItemDurabilityException>(
            item.Use);

        Assert.AreEqual(0, item.Durability);
    }

    [TestMethod]
    public void Use_BrokenItem_DoesNotDecreaseDurability()
    {
        var item = new Item { Durability = 0 };

        Assert.ThrowsException<ItemDurabilityException>(
            item.Use);

        Assert.AreEqual(0, item.Durability);
    }

    [TestMethod]
    public void RecoverDurability_NegativePower_ThrowsWithoutChangingDurability()
    {
        var item = new Item { Durability = 50 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => item.RecoverDurability(-5));

        Assert.AreEqual(50, item.Durability);
    }


    [TestMethod]
    public void CalculateValue_ProducesExpectedRange()
    {
        var item = new Item
        {
            RequiredLevel = 5,
            Durability = 10
        };

        item.CalculateValue();

        // Base value ≈ 9.54, durability value = 15.
        // Variance is between 0.9 and 1.1.
        Assert.IsTrue(
            item.Value is >= 22M and <= 27M,
            $"Unexpected item value: {item.Value}");
    }

    [TestMethod]
    public void GetBuyPrice_ReturnsItemValue()
    {
        var item = new Item { Value = 125.50M };

        Assert.AreEqual(125.50M, item.GetBuyPrice());
    }

    [TestMethod]
    public void GetSellPrice_Returns60PercentRounded()
    {
        var item = new Item { Value = 13.35M };

        Assert.AreEqual(8.01M, item.GetSellPrice());
    }

    [TestMethod]
    public void RecoverDurability_AboveMaximum_ClampsTo50()
    {
        var item = new Item { Durability = 48 };

        item.RecoverDurability(6);

        Assert.AreEqual(50, item.Durability);
    }

    [TestMethod]
    public void RecoverDurability_IntMaxValue_ClampsTo50()
    {
        var item = new Item { Durability = 25 };

        item.RecoverDurability(int.MaxValue);

        Assert.AreEqual(50, item.Durability);
    }

    [TestMethod]
    public void CalculateStatsByLevel_InitializesDurabilityTo50()
    {
        var item = new Item { RequiredLevel = 5 };

        item.CalculateStatsByLevel();

        Assert.AreEqual(50, item.Durability);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void RecoverDurability_BrokenItem_ThrowsWithoutChangingDurability(int durability)
    {
        var item = new Item { Durability = durability };

        Assert.ThrowsException<ItemDurabilityException>(() => item.RecoverDurability(10));

        Assert.AreEqual(durability, item.Durability);
    }

    [DataTestMethod]
    [DataRow(1, 5, 6)]
    [DataRow(25, 10, 35)]
    [DataRow(49, 1, 50)]
    [DataRow(49, 10, 50)]
    [DataRow(50, 10, 50)]
    [DataRow(25, 0, 25)]
    public void RecoverDurability_RepairableItem_RestoresExpectedDurability(int durability, int power, int expectedDurability)
    {
        var item = new Item { Durability = durability };

        item.RecoverDurability(power);

        Assert.AreEqual(expectedDurability, item.Durability);
    }

    [TestMethod]
    public void Use_ItemBreaks_CannotBeRepaired()
    {
        var item = new Item { Durability = 1 };

        Assert.ThrowsException<ItemDurabilityException>(item.Use);
        Assert.AreEqual(0, item.Durability);

        Assert.ThrowsException<ItemDurabilityException>(() => item.RecoverDurability(50));
        Assert.AreEqual(0, item.Durability);

        Assert.ThrowsException<ItemDurabilityException>(item.Use);
        Assert.AreEqual(0, item.Durability);
    }
}