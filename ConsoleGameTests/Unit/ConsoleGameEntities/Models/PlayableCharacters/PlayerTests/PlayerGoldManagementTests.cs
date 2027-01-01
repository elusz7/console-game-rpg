using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Exceptions.Inventory;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.PlayerTests;

[TestClass]
public class PlayerGoldManagementTests
{
    private static Player CreatePlayer(decimal gold) => new() { Inventory = new Inventory { Gold = gold } };

    [TestMethod]
    public void AvailableGold_ReturnsCurrentInventoryBalance()
    {
        var player = CreatePlayer(15.25M);
        Assert.AreEqual(15.25M, player.AvailableGold());
        player.Inventory.Gold = 4.75M;
        Assert.AreEqual(4.75M, player.AvailableGold());
    }

    [DataTestMethod]
    [DataRow(1234, 877)]
    [DataRow(1235, 876)]
    [DataRow(5, 999)]
    [DataRow(10000, 0)]
    public void ConsumeGold_RoundsChargeBeforeDeduction(int valueThousandths, int expectedCents)
    {
        var player = CreatePlayer(10M);
        player.ConsumeGold(valueThousandths / 1000M);
        Assert.AreEqual(expectedCents / 100M, player.AvailableGold());
    }

    [TestMethod]
    public void ConsumeGold_ExactRoundedBalance_Succeeds()
    {
        var player = CreatePlayer(1.24M);
        player.ConsumeGold(1.235M);
        Assert.AreEqual(0M, player.AvailableGold());
    }

    [TestMethod]
    public void ConsumeGold_RoundedChargeExceedsBalance_PreservesGold()
    {
        var player = CreatePlayer(1.23M);
        Assert.ThrowsException<InventoryException>(() => player.ConsumeGold(1.235M));
        Assert.AreEqual(1.23M, player.AvailableGold());
    }

    [DataTestMethod]
    [DataRow(-1000)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void ConsumeGold_InvalidOrRoundedZero_LeavesBalanceUnchanged(int valueThousandths)
    {
        var player = CreatePlayer(10M);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => player.ConsumeGold(valueThousandths / 1000M));
        Assert.AreEqual(10M, player.AvailableGold());
    }

    [DataTestMethod]
    [DataRow(1234, 1123)]
    [DataRow(1235, 1124)]
    [DataRow(5, 1001)]
    public void RefundGold_RoundsRefundBeforeAdding(int valueThousandths, int expectedCents)
    {
        var player = CreatePlayer(10M);
        player.RefundGold(valueThousandths / 1000M);
        Assert.AreEqual(expectedCents / 100M, player.AvailableGold());
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void RefundGold_InvalidOrRoundedZero_LeavesBalanceUnchanged(int valueThousandths)
    {
        var player = CreatePlayer(10M);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => player.RefundGold(valueThousandths / 1000M));
        Assert.AreEqual(10M, player.AvailableGold());
    }

    [TestMethod]
    public void RefundGold_Overflow_PreservesExistingBalance()
    {
        var player = CreatePlayer(decimal.MaxValue);
        Assert.ThrowsException<OverflowException>(() => player.RefundGold(1M));
        Assert.AreEqual(decimal.MaxValue, player.AvailableGold());
    }

    [TestMethod]
    public void ConsumeAndRefund_SameRoundedAmount_RestoresOriginalBalance()
    {
        var player = CreatePlayer(10.59M);
        player.ConsumeGold(2.345M);
        Assert.AreEqual(8.24M, player.AvailableGold());
        player.RefundGold(2.345M);
        Assert.AreEqual(10.59M, player.AvailableGold());
    }
}
