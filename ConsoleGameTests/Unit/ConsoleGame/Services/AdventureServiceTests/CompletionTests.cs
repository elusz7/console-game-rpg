using ConsoleGame.Models;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

public partial class AdventureServiceTests
{
    [TestMethod]
    public void Adventure_FinalCampaignTreasure_DeclinedCompletion_PreservesState()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var boss = new BossMonster
        {
            Name = "Final Boss",
            Level = 20,
            CurrentHealth = 0,
            Room = floor.GetEntrance()
        };

        floor.Monsters.Add(boss);
        floor.GetEntrance().Monsters.Add(boss);

        var treasure = new Valuable
        {
            Name = "Final Boss Ruby",
            Value = 500M
        };

        boss.SetLoot(treasure);

        var originalGold = session.Player.Inventory.Gold;

        _input
            .Setup(i => i.ConfirmAction(
                "Leave the remaining treasure behind and complete the campaign?"))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreEqual(20, session.Player.Level);

        Assert.AreEqual(
            originalGold,
            session.Player.Inventory.Gold);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        _lootService.VerifyNoOtherCalls();

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(
                "Leave the remaining treasure behind and complete the campaign?"),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignRewardFailure_DoesNotCompleteCampaign()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Final Defeated Monster",
            0);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Throws(new InvalidOperationException(
                "Final reward collection failed."));

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Callback(() =>
            {
                Assert.AreEqual(
                    AdventureStatus.Running,
                    session.Status);
            })
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(20, session.Player.Level);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("has successfully completed the campaign")),
                ConsoleColor.Magenta),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_CompletedCampaignSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var expectedException = new InvalidOperationException(
            "Final campaign save failed.");

        _playerDao
            .Setup(d => d.SavePlayerState(session.Player))
            .Throws(expectedException);

        QueueMenuActions("Complete Campaign");

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.Adventure());

        // Assert
        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(
            AdventureStatus.Completed,
            session.Status);

        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(floor, session.CurrentFloor);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Never);

        AssertNoProjectedScalingCalls();
    }
}

public partial class AdventureServiceSuccessTests
{
    [TestMethod]
    public void Adventure_CampaignFloor19_AdvancesTo20WithoutCompleting()
    {
        // Arrange
        var firstFloor = CreateFloor(19);
        var finalFloor = CreateFloor(20);

        AddDistantMonster(finalFloor);

        var session = StartCampaignAtLevel(firstFloor, 19);

        _floorFactory
            .Setup(f => f.CreateFloor(20, true, false, _nextFloorProfile))
            .Returns(finalFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(finalFloor, session.CurrentFloor);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("has successfully completed the campaign")),
                ConsoleColor.Magenta),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(20, true, false, _nextFloorProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        AssertProjectedScalingCalls(session.Player, 20, Times.Once());
        AssertProjectedScalingCalls(session.Player, 21, Times.Never());
    }

    [TestMethod]
    public void Adventure_FinalCampaignFloor_DisplaysCompletionOption()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.EndsWith(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Progress To Next Floor")),
                ConsoleColor.Yellow),
            Times.Never);

        _output.Verify(
            o => o.WriteLine(
                "Please return to the entrance when you're ready to complete the campaign!",
                ConsoleColor.Cyan),
            Times.Once);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignFloor_CompletesAndSavesWithoutLeveling()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(_ =>
            {
                Assert.AreEqual(
                    AdventureStatus.Completed,
                    session.Status);
            });

        QueueMenuActions("Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Completed,
            session.Status);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            player.CurrentRoom);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Never);

        _input.Verify(i => i.ReadKey(), Times.Once);

        _lootService.VerifyNoOtherCalls();

        _output.Verify(
            o => o.WriteLine(
                $"{player.Name} has successfully completed the campaign!",
                ConsoleColor.Magenta),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignCompletion_SavesCollectedRewards()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        var boss = AddDefeatedBoss(
            floor,
            floor.GetEntrance(),
            "Final Boss");

        var treasure = new Valuable
        {
            Name = "Final Boss Ruby",
            Value = 500M
        };

        boss.SetLoot(treasure);

        var originalGold = player.Inventory.Gold;

        const decimal simulatedReward = 500M;

        _input
            .Setup(i => i.ConfirmAction(
                "Leave the remaining treasure behind and complete the campaign?"))
            .Returns(true);

        _lootService
            .Setup(l => l.LootMonster(session, boss, false))
            .Callback(() =>
            {
                Assert.AreEqual(
                    AdventureStatus.Running,
                    session.Status);

                player.Inventory.Gold += simulatedReward;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;

                player.AddActionItem(
                    "You collected 500 gold from Final Boss!");
            });

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(savedPlayer =>
            {
                Assert.AreEqual(
                    AdventureStatus.Completed,
                    session.Status);

                Assert.AreEqual(
                    originalGold + simulatedReward,
                    savedPlayer.Inventory.Gold);

                Assert.IsTrue(boss.GoldLooted);
                Assert.IsTrue(boss.IngredientsLooted);

                Assert.IsFalse(
                    savedPlayer.Inventory.Items.Contains(treasure));
            });

        QueueMenuActions("Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Completed,
            session.Status);

        Assert.AreEqual(20, player.Level);

        Assert.AreEqual(
            originalGold + simulatedReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        Assert.IsFalse(boss.TreasureLooted);
        Assert.AreSame(treasure, boss.Treasure);

        _lootService.Verify(
            l => l.LootMonster(session, boss, false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _output.Verify(
            o => o.WriteLine(
                "You collected 500 gold from Final Boss!",
                ConsoleColor.Magenta),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignRewardFailureThenRetry_CompletesAndSavesOnce()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        var boss = AddDefeatedBoss(
            floor,
            floor.GetEntrance(),
            "Final Boss");

        var originalGold = player.Inventory.Gold;

        var attempts = 0;

        _lootService
            .Setup(l => l.LootMonster(session, boss, false))
            .Callback(() =>
            {
                attempts++;

                Assert.AreEqual(
                    AdventureStatus.Running,
                    session.Status);

                if (!boss.GoldLooted)
                {
                    player.Inventory.Gold += 500M;
                    boss.GoldLooted = true;
                }

                if (attempts == 1)
                {
                    throw new InvalidOperationException(
                        "Ingredient collection failed.");
                }

                boss.IngredientsLooted = true;
                boss.TreasureLooted = true;
            });

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(savedPlayer =>
            {
                Assert.AreEqual(
                    AdventureStatus.Completed,
                    session.Status);

                Assert.AreEqual(
                    originalGold + 500M,
                    savedPlayer.Inventory.Gold);

                Assert.IsTrue(boss.IngredientsLooted);
            });

        QueueMenuActions(
            "Complete Campaign",
            "Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, attempts);

        Assert.AreEqual(
            AdventureStatus.Completed,
            session.Status);

        Assert.AreEqual(20, player.Level);

        Assert.AreEqual(
            originalGold + 500M,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        _lootService.Verify(
            l => l.LootMonster(session, boss, false),
            Times.Exactly(2));

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Ingredient collection failed.")),
                ConsoleColor.Red),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _input.Verify(i => i.ReadKey(), Times.Once);

        AssertNoProjectedScalingCalls();
    }
}