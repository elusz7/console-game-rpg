using ConsoleGame.Models;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

public partial class AdventureServiceTests
{
    [TestMethod]
    public void Adventure_RestCheckpointThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        AddDistantMonster(floor);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = player.MaxHealth - 10;

        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;

        // Rest is the first menu option at the entrance.
        QueueMenuActions("Rest");

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Checkpoint failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Checkpoint failed");

        // Rest heals before saving.
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(AdventureStatus.Running, session.Status);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_QuitSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        AddDistantMonster(floor);

        var session = StartCampaign(floor);
        var player = session.Player;
        var originalInventory = player.Inventory;

        // Entrance options:
        // 1 Rest
        // 2 Merchant
        // 3 Equipment
        // 4 Craft
        // 5 Quit
        QueueMenuActions("Quit Campaigning");

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Campaign save failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Campaign save failed");

        Assert.AreEqual(AdventureStatus.Quit, session.Status);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_PlayerDeathSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = 0;

        var originalInventory = player.Inventory;
        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;

        var expectedException = new InvalidOperationException(
            "Death save failed.");

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(expectedException);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        // Assert
        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(
            AdventureStatus.PlayerDead,
            session.Status);

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        // A defeated player cannot interact with the menu.
        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        // Saving failed before the continue prompt was read.
        _input.Verify(
            i => i.ReadKey(),
            Times.Never);

        AssertNoProjectedScalingCalls();
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void Adventure_PlayerAlreadyDead_DoesNotDisplayGameplayMenu(
        int currentHealth)
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.Player.CurrentHealth = currentHealth;

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.PlayerDead,
            session.Status);

        Assert.AreEqual(
            currentHealth,
            session.Player.CurrentHealth);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [DataTestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.Completed)]
    [DataRow(AdventureStatus.PlayerDead)]
    public void Adventure_EndedSession_DoesNotRestartGameplay(
        AdventureStatus status)
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.End(status);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(status, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        AssertNoProjectedScalingCalls();
    }
}