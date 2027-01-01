using System.Reflection;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

public partial class AdventureServiceTests
{
    [TestMethod]
    public void Adventure_FloorProgressionThrows_RemainsOnCurrentFloorAndCanQuit()
    {
        // Arrange
        var currentFloor = CreateFloor(level: 1);

        var session = StartCampaign(currentFloor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        _floorFactory
            .Setup(f => f.CreateFloor(
                2,
                true,
                false, _nextFloorProfile))
            .Throws(new InvalidOperationException(
                "Next floor generation failed."));

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        Assert.IsTrue(session.IsFloorCleared);

        // Cleared entrance:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Progress To Next Floor
        // 6. Quit Campaigning
        //
        // First select advancement.
        // Generation fails.
        // Then quit from the same floor.

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert - failed advancement did not modify player state.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        Assert.IsTrue(session.IsFloorCleared);

        // Gameplay continued and the player successfully quit.
        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        // The failure was communicated to the player.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance") &&
                    message.Contains("Next floor generation failed")),
                ConsoleColor.Red),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "You may continue exploring or attempt advancement again.",
                ConsoleColor.Cyan),
            Times.Once);

        // Floor clearance announcement was not repeated
        // following the failed advancement.
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        // Failed advancement must not display a success message.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("You have advanced to Floor")),
                It.IsAny<ConsoleColor>()),
            Times.Never);

        // The advancement continue prompt is not displayed.
        _input.Verify(
            i => i.ReadKey(),
            Times.Never);

        // The player did not re-enter the room.
        _mapManager.Verify(
            m => m.UpdateCurrentRoom(
                currentFloor.GetEntrance()),
            Times.Once);

        // Quit is the only save operation.
        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        AssertProjectedScalingCalls(player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_UncollectedTreasure_DeclinedAdvancement_PreservesState()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var treasure = new Weapon
        {
            Name = "Goblin Sword",
            Weight = 5M,
            Value = 10M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;
        var originalHealth = player.CurrentHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;

        _input
            .Setup(i => i.ConfirmAction(
                AdvanceWithTreasurePrompt))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        Assert.AreSame(treasure, monster.Treasure);
        Assert.AreSame(monster, treasure.Monster);

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsTrue(floor.GetEntrance().Monsters.Contains(monster));

        _input.Verify(
            i => i.ConfirmAction(
                AdvanceWithTreasurePrompt),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _input.Verify(i => i.ReadKey(), Times.Never);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_DeclinedAdvancement_DoesNotResetFloorNotice()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        monster.SetLoot(new Valuable
        {
            Name = "Ruby",
            Value = 25M
        });

        StartCampaign(floor);

        _input
            .Setup(i => i.ConfirmAction(
                AdvanceWithTreasurePrompt))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        _input.Verify(
            i => i.ConfirmAction(
                AdvanceWithTreasurePrompt),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_AdvancementMissingEntrance_RemainsOnCurrentFloor()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalLevel = player.Level;

        var invalidFloor = CreateFloor(
            level: 2,
            hasEntrance: false);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(invalidFloor);

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance")),
                ConsoleColor.Red),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        _input.Verify(i => i.ReadKey(), Times.Never);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        AssertProjectedScalingCalls(player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_AdvancementOverflow_RemainsOnCurrentFloor()
    {
        // Arrange
        var floor = CreateFloor(level: int.MaxValue);
        var session = StartCampaign(floor);

        var player = session.Player;

        player.Level = int.MaxValue;

        // Campaign mode would complete at this level.
        // Use an adventure session to exercise level overflow.
        var adventure = new GameSession(
            player,
            floor,
            false);

        var field = typeof(global::ConsoleGame.Services.AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(_service, adventure);

        QueueFloorMapChoices(1);

        _input
            .Setup(i => i.ConfirmAction(QuitAdventurePrompt))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(int.MaxValue, player.Level);
        Assert.AreSame(floor, adventure.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance")),
                ConsoleColor.Red),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(
            ExplorationStatus.Quit,
            adventure.Status);

        AssertNoProjectedScalingCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Adventure_RewardCollectionThrows_PreservesCurrentFloor(
        bool throwTreasureException)
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var session = StartCampaign(floor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(CreateFloor(2));

        Exception failure = throwTreasureException
            ? new TreasureException("Reward collection failed.")
            : new InvalidOperationException("Reward collection failed.");

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Throws(failure);

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(1, session.Player.Level);

        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsFalse(monster.IngredientsLooted);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance") &&
                    message.Contains("Reward collection failed.")),
                ConsoleColor.Red),
            Times.Once);

        VerifyRemainingRewards(session);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_FailedAdvancement_DoesNotResetRestAvailability()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.Player.CurrentHealth--;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Throws(new InvalidOperationException(
                "Next floor generation failed."));

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Rest",
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        // Rest appears on the initial menu only.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.EndsWith(". Rest")),
                ConsoleColor.Yellow),
            Times.Once);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        Assert.AreEqual(
            session.Player.MaxHealth,
            session.Player.CurrentHealth);

        // One checkpoint and one quit save.
        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [TestMethod]
public void Adventure_PartialRewardFailure_DisplaysSuccessfulRewardMessages()
{
    // Arrange
    var floor = CreateFloor();
    var entrance = floor.GetEntrance();

    var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

    var session = StartCampaign(floor);
    var player = session.Player;

    player.ClearActionItems();

    var originalGold = player.Inventory.Gold;
    var originalInventory = player.Inventory;
    var originalLevel = player.Level;

    const decimal simulatedReward = 25M;
    const string rewardMessage = "Collected 25 gold!";

    var failure = new InvalidOperationException("Ingredient collection failed.");

    _floorFactory.Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
        .Returns(CreateFloor(2));

    _lootService.Setup(l => l.CollectRemainingRewards(session))
        .Callback(() =>
        {
            Assert.AreEqual(ExplorationStatus.Running, session.Status);
            Assert.AreEqual(originalLevel, player.Level);

            Assert.AreSame(floor, session.CurrentFloor);
            Assert.AreSame(entrance, player.CurrentRoom);
            Assert.AreSame(originalInventory, player.Inventory);

            // Simulate a successfully committed reward before collection fails.
            player.Inventory.Gold += simulatedReward;
            player.AddActionItem(rewardMessage);

            throw failure;
        });

    _input.Setup(i => i.ConfirmAction(QuitCampaignPrompt))
        .Returns(() =>
        {
            // Failed advancement must leave the session running.
            Assert.AreEqual(ExplorationStatus.Running, session.Status);

            Assert.AreEqual(originalGold + simulatedReward, player.Inventory.Gold);
            Assert.AreEqual(originalLevel, player.Level);

            Assert.AreSame(floor, session.CurrentFloor);
            Assert.AreSame(entrance, player.CurrentRoom);

            // Successful reward feedback must already have been displayed.
            Assert.AreEqual(0, player.ActionItems.Count);

            _output.Verify(o => o.WriteLine(rewardMessage, ConsoleColor.Magenta), Times.Once());

            _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

            return true;
        });

    _playerDao.Setup(d => d.SavePlayerState(player))
        .Callback<Player>(savedPlayer =>
        {
            Assert.AreEqual(ExplorationStatus.Quit, session.Status);
            Assert.AreEqual(originalGold + simulatedReward, savedPlayer.Inventory.Gold);
            Assert.AreEqual(originalLevel, savedPlayer.Level);
        });

    QueueMenuActions("Progress To Next Floor", ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreEqual(originalGold + simulatedReward, player.Inventory.Gold);
    Assert.AreEqual(originalLevel, player.Level);

    Assert.AreSame(floor, session.CurrentFloor);
    Assert.AreSame(entrance, player.CurrentRoom);
    Assert.AreSame(originalInventory, player.Inventory);

    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    Assert.IsTrue(floor.Monsters.Contains(monster));
    Assert.IsTrue(entrance.Monsters.Contains(monster));

    Assert.IsFalse(monster.IngredientsLooted);
    Assert.IsFalse(monster.TreasureLooted);

    _output.Verify(o => o.WriteLine(rewardMessage, ConsoleColor.Magenta), Times.Once());

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.Contains(failure.Message)),
        ConsoleColor.Red), Times.Once());

    _output.Verify(o => o.WriteLine(
        "You may continue exploring or attempt advancement again.",
        ConsoleColor.Cyan), Times.Once());

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.Contains("You have advanced to Floor")),
        It.IsAny<ConsoleColor>()), Times.Never());

    Assert.AreEqual(0, player.ActionItems.Count);

    VerifyRemainingRewards(session);

    _floorFactory.Verify(f => f.CreateFloor(2, true, false, _nextFloorProfile), Times.Once());

    _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

    _input.Verify(i => i.ReadKey(), Times.Never());

    AssertProjectedScalingCalls(player, 2, Times.Once());
}

    [TestMethod]
    public void Adventure_ScalingProfileCreationThrows_RemainsOnCurrentFloorAndCanQuit()
    {
        var floor = CreateFloor();
        var session = StartCampaign(floor);
        var player = session.Player;
        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;

        _scalingService.Setup(s => s.CreateProfileAtLevel(player, 2)).Throws(new InvalidOperationException("Next floor scaling failed."));
        _input.Setup(i => i.ConfirmAction(QuitCampaignPrompt)).Returns(true);
        QueueMenuActions("Progress To Next Floor", ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.IsTrue(session.IsFloorCleared);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        AssertProjectedScalingCalls(player, 2, Times.Once());
        _scalingService.VerifyNoOtherCalls();
        _floorFactory.Verify(f => f.CreateFloor(2, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()), Times.Never());
        _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Contains("Unable to advance") && message.Contains("Next floor scaling failed.")), ConsoleColor.Red), Times.Once());
        _output.Verify(o => o.WriteLine("You may continue exploring or attempt advancement again.", ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Contains("You have advanced to Floor")), It.IsAny<ConsoleColor>()), Times.Never());
        _input.Verify(i => i.ReadKey(), Times.Never());
        _lootService.VerifyNoOtherCalls();
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
    }

    [TestMethod]
    public void Adventure_AdvancementUnexpectedFailure_PropagatesWithoutSuccessOrSave()
    {
        var floor = CreateFloor();
        var session = StartCampaign(floor);
        var error = new NotSupportedException("Unexpected floor factory failure.");
        _floorFactory.Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile)).Throws(error);
        QueueMenuActions("Progress To Next Floor");

        Assert.AreSame(error, Assert.ThrowsException<NotSupportedException>(() => _service.Adventure()));

        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);
        _output.Verify(o => o.WriteLine(It.Is<string>(m => m.Contains("You have advanced to Floor")), ConsoleColor.Green), Times.Never());
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _lootService.VerifyNoOtherCalls();
        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_AdvancementBecomesUnavailableAfterMenuBuilt_RevalidatesAndRejects()
    {
        // Arrange
        var floor = CreateFloor();
        var session = StartCampaign(floor);

        var otherRoom = new Room("Hall", "Not the entrance");
        floor.Rooms.Add(otherRoom);

        var calls = 0;

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool _) =>
            {
                calls++;

                if (calls == 1)
                {
                    _output.Verify(o => o.WriteLine(
                        $"{maximum}. Progress To Next Floor",
                        ConsoleColor.Yellow), Times.Once());

                    // Simulate the advancement option becoming stale.
                    session.Player.CurrentRoom = otherRoom;

                    return maximum;
                }

                if (calls == 2)
                    return 0;

                throw new AssertFailedException("Unexpected additional room menu.");
            });

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, calls);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(otherRoom, session.Player.CurrentRoom);
        Assert.AreEqual(1, session.Player.Level);

        _output.Verify(o => o.WriteLine(
            "You cannot advance at this time.",
            ConsoleColor.Red), Times.Once());

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _floorFactory.Verify(f => f.CreateFloor(
                2, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }
}

public partial class AdventureServiceSuccessTests
{
    [TestMethod]
    public void Adventure_ClearedFloor_SelectsAdvancementThenCanQuit()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var nextFloor = CreateFloor(2);
        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        var player = session.Player;
        var originalLevel = player.Level;
        var originalInventory = player.Inventory;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Callback(() =>
            {
                // The transition must not have been committed yet.
                Assert.AreSame(
                    firstFloor,
                    session.CurrentFloor);

                Assert.AreEqual(
                    originalLevel,
                    player.Level);

                Assert.AreSame(
                    firstFloor.GetEntrance(),
                    player.CurrentRoom);
            })
            .Returns(nextFloor);

        Assert.IsTrue(session.IsFloorCleared);

        // Cleared floor 1 entrance:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Progress To Next Floor
        // 6. Quit Campaigning
        //
        // Uncleared floor 2 entrance:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Quit Campaigning

        QueueMenuActions("Progress To Next Floor", ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(
            nextFloor,
            session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreEqual(
            originalLevel + 1,
            player.Level);

        Assert.AreEqual(
            2,
            session.CurrentFloor.Level);

        Assert.AreSame(
            originalInventory,
            player.Inventory);

        Assert.IsFalse(session.IsFloorCleared);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false, _initialProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);

        _floorFactory.VerifyNoOtherCalls();

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(
                firstFloor.GetEntrance()),
            Times.Once);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(
                nextFloor.GetEntrance()),
            Times.Once);

        // Ordinary advancement and exiting the campaign each require confirmation.
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        VerifyRemainingRewards(session);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        AssertProjectedScalingCalls(player, 2, Times.Once());
        _scalingService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_ReturnsToEntrance_ThenAdvancesSuccessfully()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var north = new Room(
            "Northern Chamber",
            "The final cleared chamber.");

        entrance.North = north;
        north.South = entrance;

        floor.Rooms.Add(north);

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(floor);

        session.Player.CurrentRoom = north;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Callback(() =>
            {
                Assert.AreSame(
                    entrance,
                    session.Player.CurrentRoom);

                Assert.AreSame(
                    floor,
                    session.CurrentFloor);
            })
            .Returns(nextFloor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> directions, Func<string, string> display, string _, Func<string, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEqual(new[] { "South" }, directions.ToArray());

                Assert.AreEqual("South - Entrance", display("South"));

                return "South";
            });

        QueueMenuActions(
            "Move to Another Room",
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            session.Player.CurrentRoom);

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            "Select a direction to move",
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Once());

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());

        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        AssertProjectedScalingCalls(session.Player, 2, Times.Once());

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(north),
            Times.Once);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(entrance),
            Times.Once);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(nextFloor.GetEntrance()),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_SuccessfulAdvancement_ResetsRestAvailability()
    {
        // Arrange
        var floor = CreateFloor(1);
        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth -= 10;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        var savedLevels = new List<int>();

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(p => { savedLevels.Add(p.Level); });

        QueueMenuActions(
            "Rest",
            "Progress To Next Floor",
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreEqual(2, player.Level);

        Assert.AreEqual(
            player.MaxHealth,
            player.CurrentHealth);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 2 },
            savedLevels);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Exactly(3));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_SuccessfulAdvancement_ResetsFloorClearanceNotice()
    {
        // Arrange
        var firstFloor = CreateFloor(1);
        var secondFloor = CreateFloor(2);

        var session = StartCampaign(firstFloor);

        // Both floors are already cleared.
        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(secondFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Exactly(2));

        Assert.AreSame(
            secondFloor,
            session.CurrentFloor);

        Assert.AreEqual(2, session.Player.Level);

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);
    }

    [TestMethod]
    public void Adventure_MultipleManualAdvancements_ProgressesExactlyOncePerSelection()
    {
        // Arrange
        var floorOne = CreateFloor(1);
        var floorTwo = CreateFloor(2);
        var floorThree = CreateFloor(3);

        AddDistantMonster(floorThree);

        var session = StartCampaign(floorOne);

        var inventory = session.Player.Inventory;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(floorTwo);

        _floorFactory
            .Setup(f => f.CreateFloor(3, true, false, _nextFloorProfile))
            .Returns(floorThree);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(3, session.Player.Level);

        Assert.AreSame(floorThree, session.CurrentFloor);

        Assert.AreSame(
            floorThree.GetEntrance(),
            session.Player.CurrentRoom);

        Assert.AreSame(
            inventory,
            session.Player.Inventory);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(3));

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false, _initialProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false, _nextFloorProfile),
            Times.Once);

        _floorFactory.VerifyNoOtherCalls();

        _input.Verify(
            i => i.ReadKey(),
            Times.Exactly(2));

        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Exactly(2));

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
        AssertProjectedScalingCalls(session.Player, 3, Times.Once());
        _scalingService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_AdvancementFailureThenRetry_AdvancesSuccessfully()
    {
        // Arrange
        var firstFloor = CreateFloor(1);
        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);
        var player = session.Player;

        var originalInventory = player.Inventory;

        _floorFactory
            .SetupSequence(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Throws(new InvalidOperationException(
                "First generation attempt failed."))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreSame(originalInventory, player.Inventory);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, _nextFloorProfile),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("First generation attempt failed.")),
                ConsoleColor.Red),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "You have advanced to Floor 2!",
                ConsoleColor.Green),
            Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        AssertProjectedScalingCalls(player, 2, Times.Exactly(2));
        AssertProjectedScalingCalls(player, 3, Times.Never());
    }

    [TestMethod]
    public void Adventure_SuccessfulAdvancement_PreservesMerchantAndStarterPackFlags()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        firstFloor.Merchant.HasMetMerchant = true;
        firstFloor.Merchant.HasReceivedStarterPack = true;

        var nextFloor = CreateFloor(2);

        nextFloor.Merchant.HasMetMerchant = false;
        nextFloor.Merchant.HasReceivedStarterPack = false;

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.IsTrue(nextFloor.Merchant.HasMetMerchant);
        Assert.IsTrue(nextFloor.Merchant.HasReceivedStarterPack);

        Assert.IsTrue(firstFloor.Merchant.HasMetMerchant);
        Assert.IsTrue(firstFloor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(2, session.Player.Level);
    }

    [TestMethod]
    public void Adventure_NoPhysicalTreasure_UsesStandardAdvancementConfirmation()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        AddMonsterToFloor(
            firstFloor, firstFloor.GetEntrance(), "Defeated Goblin", 0);

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory.Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("Uncollected treasures:")),
            ConsoleColor.Yellow), Times.Never());

        VerifyRemainingRewards(session);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), session.Player.CurrentRoom);
        Assert.AreEqual(2, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_ConfirmedTreasureAbandonment_AdvancesWithoutCollectingItem()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            firstFloor,
            firstFloor.GetEntrance(),
            "Defeated Goblin",
            0);

        var treasure = new Weapon
        {
            Name = "Uncollected Sword",
            Weight = 5M,
            Value = 50M
        };

        monster.SetLoot(treasure);

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        var originalItemCount =
            session.Player.Inventory.Items.Count;

        _input
            .Setup(i => i.ConfirmAction(
                AdvanceWithTreasurePrompt))
            .Returns(true);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            originalItemCount,
            session.Player.Inventory.Items.Count);

        Assert.IsFalse(
            session.Player.Inventory.Items.Contains(treasure));

        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsFalse(monster.TreasureLooted);

        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        VerifyRemainingRewards(session);

        _input.Verify(
            i => i.ConfirmAction(
                AdvanceWithTreasurePrompt),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_TreasureInOtherRooms_IsIncludedInConfirmationCount()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var room = new Room(
            "Treasure Chamber",
            "Contains defeated monsters.");

        firstFloor.Rooms.Add(room);

        var firstMonster = AddMonsterToFloor(
            firstFloor,
            firstFloor.GetEntrance(),
            "First Goblin",
            0);

        var secondMonster = AddMonsterToFloor(
            firstFloor,
            room,
            "Second Goblin",
            0);

        var thirdMonster = AddMonsterToFloor(
            firstFloor,
            room,
            "Third Goblin",
            0);

        firstMonster.SetLoot(new Valuable
        {
            Name = "Ruby",
            Value = 25M
        });

        secondMonster.SetLoot(new Valuable
        {
            Name = "Sapphire",
            Value = 30M
        });

        // Third monster has no physical treasure.

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _input
            .Setup(i => i.ConfirmAction(
                AdvanceWithTreasurePrompt))
            .Returns(true);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);
        
        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreSame(firstFloor, session.CurrentFloor);
                Assert.AreSame(firstFloor.GetEntrance(), session.Player.CurrentRoom);

                CollectionAssert.AreEquivalent(
                    new[] { firstMonster, secondMonster, thirdMonster },
                    session.CurrentFloor.Monsters.ToArray());

                Assert.AreEqual(1, session.Player.Level);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
            });

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "\nUncollected treasures: 2",
                ConsoleColor.Yellow),
            Times.Once);

        VerifyRemainingRewards(session);

        Assert.AreSame(nextFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void Adventure_AlreadyLootedTreasure_UsesStandardAdvancementConfirmation()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            firstFloor, firstFloor.GetEntrance(), "Previously Looted Goblin", 0);

        // Retain the item reference to verify that TreasureLooted is respected.
        monster.SetLoot(new Valuable
        {
            Name = "Previously Collected Ruby",
            Value = 25M
        });

        monster.TreasureLooted = true;

        var nextFloor = CreateFloor(2);
        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory.Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("Uncollected treasures:")),
            ConsoleColor.Yellow), Times.Never());

        VerifyRemainingRewards(session);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), session.Player.CurrentRoom);

        Assert.AreEqual(2, session.Player.Level);
        Assert.IsTrue(monster.TreasureLooted);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [TestMethod]
    public void Adventure_Advancement_DisplaysAndClearsRewardMessages()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var boss = AddDefeatedBoss(
            firstFloor,
            firstFloor.GetEntrance());

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        var player = session.Player;

        player.ClearActionItems();

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreSame(firstFloor, session.CurrentFloor);
                Assert.AreSame(firstFloor.GetEntrance(), player.CurrentRoom);
                Assert.AreEqual(1, player.Level);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                player.AddActionItem("You collected 150 gold from Defeated Boss!");
                player.AddActionItem("You collected a Fire Core!");

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;
                boss.TreasureLooted = true;

                firstFloor.Monsters.Remove(boss);
                firstFloor.GetEntrance().Monsters.Remove(boss);
            });

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You collected 150 gold from Defeated Boss!",
                ConsoleColor.Magenta),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "You collected a Fire Core!",
                ConsoleColor.Magenta),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        VerifyRemainingRewards(session);
        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        Assert.IsFalse(firstFloor.Monsters.Contains(boss));
        Assert.IsFalse(firstFloor.GetEntrance().Monsters.Contains(boss));

        Assert.AreEqual(2, player.Level);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void Adventure_ManualAdvancement_ForwardsMapPreference(
        int mapChoice,
        bool generateRandomMap)
    {
        // Arrange
        var firstFloor = CreateFloor(1);
        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartAdventureSession(firstFloor);

        QueueFloorMapChoices(mapChoice);

        _floorFactory
            .Setup(f => f.CreateFloor(2, false, generateRandomMap, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.IsFalse(session.IsCampaign);

        Assert.AreEqual(2, session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _output.Verify(o => o.WriteLine(
            "\n=== Adventure Map ===",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Once());

        Assert.AreEqual(0, _floorMapChoices.Count);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Once());

        _floorFactory.Verify(
            f => f.CreateFloor(2, false, generateRandomMap, _nextFloorProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, false, !generateRandomMap, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        AssertProjectedScalingCalls(session.Player, 2, Times.Once());
    }

    [DataTestMethod]
    [DataRow(20)]
    [DataRow(21)]
    [DataRow(50)]
    public void Adventure_BeyondCampaignLimit_ContinuesNormalProgression(
        int startingLevel)
    {
        // Arrange
        var firstFloor = CreateFloor(startingLevel);

        var nextFloor = CreateFloor(startingLevel + 1);

        AddDistantMonster(nextFloor);

        var session = StartAdventureSession(firstFloor);

        QueueFloorMapChoices(1);

        _floorFactory
            .Setup(f => f.CreateFloor(startingLevel + 1, false, false, _nextFloorProfile))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            startingLevel + 1,
            session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());

        Assert.AreEqual(0, _floorMapChoices.Count);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(startingLevel + 1, false, false, _nextFloorProfile),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        AssertProjectedScalingCalls(session.Player, startingLevel + 1, Times.Once());
    }

    [TestMethod]
    public void Adventure_DeclinedTreasureAbandonment_DoesNotRequestMapSelection()
    {
        // Arrange
        var floor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        monster.SetLoot(new Valuable
        {
            Name = "Ruby",
            Value = 25M
        });

        var session = StartAdventureSession(floor);

        _input
            .Setup(i => i.ConfirmAction(
                AdvanceWithTreasurePrompt))
            .Returns(false);

        QueueMenuActions(
            "Progress To Next Floor",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _output.Verify(o => o.WriteLine(
            "\n=== Adventure Map ===",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Never());

        _floorFactory.Verify(
            f => f.CreateFloor(It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ScalingProfileFailureThenRetry_AdvancesSuccessfully()
    {
        var firstFloor = CreateFloor(1);
        var nextFloor = CreateFloor(2);
        AddDistantMonster(nextFloor);
        var session = StartCampaign(firstFloor);
        var player = session.Player;
        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;
        var originalLevel = player.Level;

        _scalingService.SetupSequence(s => s.CreateProfileAtLevel(player, 2))
            .Throws(new InvalidOperationException("Scaling profile creation failed."))
            .Returns(_nextFloorProfile);

        _floorFactory.Setup(f => f.CreateFloor(2, true, false, _nextFloorProfile)).Callback(() =>
        {
            Assert.AreEqual(originalLevel, player.Level);
            Assert.AreSame(originalInventory, player.Inventory);
            Assert.AreSame(originalRoom, player.CurrentRoom);
            Assert.AreSame(firstFloor, session.CurrentFloor);
        }).Returns(nextFloor);

        QueueMenuActions("Progress To Next Floor", "Progress To Next Floor", ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(2, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _scalingService.Verify(s => s.CreateProfile(player), Times.Once());
        AssertProjectedScalingCalls(player, 2, Times.Exactly(2));
        _scalingService.VerifyNoOtherCalls();

        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once());
        _floorFactory.Verify(f => f.CreateFloor(2, true, false, _nextFloorProfile), Times.Once());
        _floorFactory.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Contains("Scaling profile creation failed.")), ConsoleColor.Red), Times.Once());
        _output.Verify(o => o.WriteLine("You have advanced to Floor 2!", ConsoleColor.Green), Times.Once());
        _input.Verify(i => i.ReadKey(), Times.Once());
        VerifyRemainingRewards(session);
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());
    }

    [TestMethod]
    public void Adventure_MultipleAdvancements_ForwardsCorrectScalingProfileForEachLevel()
    {
        var firstFloor = CreateFloor(1);
        var secondFloor = CreateFloor(2);
        var thirdFloor = CreateFloor(3);
        AddDistantMonster(thirdFloor);
        var session = StartCampaign(firstFloor);
        var player = session.Player;

        var levelTwoProfile = new MonsterScalingProfile(20, 70);
        var levelThreeProfile = new MonsterScalingProfile(30, 90);

        _scalingService.Setup(s => s.CreateProfileAtLevel(player, 2)).Returns(levelTwoProfile);
        _scalingService.Setup(s => s.CreateProfileAtLevel(player, 3)).Returns(levelThreeProfile);

        _floorFactory.Setup(f => f.CreateFloor(2, true, false, levelTwoProfile)).Callback(() =>
        {
            Assert.AreEqual(1, player.Level);
            Assert.AreSame(firstFloor, session.CurrentFloor);
        }).Returns(secondFloor);

        _floorFactory.Setup(f => f.CreateFloor(3, true, false, levelThreeProfile)).Callback(() =>
        {
            Assert.AreEqual(2, player.Level);
            Assert.AreSame(secondFloor, session.CurrentFloor);
        }).Returns(thirdFloor);

        QueueMenuActions("Progress To Next Floor", "Progress To Next Floor", ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(3, player.Level);
        Assert.AreSame(thirdFloor, session.CurrentFloor);
        Assert.AreSame(thirdFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _scalingService.Verify(s => s.CreateProfile(player), Times.Once());
        AssertProjectedScalingCalls(player, 2, Times.Once());
        AssertProjectedScalingCalls(player, 3, Times.Once());
        _scalingService.VerifyNoOtherCalls();

        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once());
        _floorFactory.Verify(f => f.CreateFloor(2, true, false, levelTwoProfile), Times.Once());
        _floorFactory.Verify(f => f.CreateFloor(3, true, false, levelThreeProfile), Times.Once());
        _floorFactory.VerifyNoOtherCalls();
        _input.Verify(i => i.ReadKey(), Times.Exactly(2));
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());
    }

    [DataTestMethod]
[DataRow(true)]
[DataRow(false)]
public void Adventure_StandardAdvancementDeclined_PreservesCurrentFloorAndPlayerState(bool isCampaign)
{
    // Arrange
    var floor = CreateFloor(1);
    var entrance = floor.GetEntrance();

    var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

    var session = isCampaign
        ? StartCampaign(floor)
        : StartAdventureSession(floor);

    var player = session.Player;

    var originalLevel = player.Level;
    var originalHealth = player.CurrentHealth;
    var originalMaxHealth = player.MaxHealth;
    var originalGold = player.Inventory.Gold;
    var originalCapacity = player.Inventory.Capacity;
    var originalInventory = player.Inventory;

    var originalAttack = player.Archetype.AttackBonus;
    var originalResource = player.Archetype.MaxResource;

    _input.Setup(i => i.ConfirmAction(AdvanceFloorPrompt)).Returns(false);

    QueueMenuActions(
        "Progress To Next Floor",
        ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreEqual(originalLevel, player.Level);
    Assert.AreEqual(originalHealth, player.CurrentHealth);
    Assert.AreEqual(originalMaxHealth, player.MaxHealth);

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

    Assert.AreEqual(originalAttack, player.Archetype.AttackBonus);
    Assert.AreEqual(originalResource, player.Archetype.MaxResource);

    Assert.AreSame(originalInventory, player.Inventory);
    Assert.AreSame(floor, session.CurrentFloor);
    Assert.AreSame(entrance, player.CurrentRoom);

    Assert.IsTrue(floor.Monsters.Contains(monster));
    Assert.IsTrue(entrance.Monsters.Contains(monster));

    Assert.IsFalse(monster.IngredientsLooted);

    Assert.IsTrue(session.IsFloorCleared);
    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
    _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Never());

    _output.Verify(o => o.WriteLine(
        "You may continue exploring the current floor.",
        ConsoleColor.Cyan), Times.Once());

    _output.Verify(o => o.WriteLine(
        "\n=== Next Floor Map ===",
        ConsoleColor.Cyan), Times.Never());

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.Contains("You have advanced to Floor")),
        It.IsAny<ConsoleColor>()), Times.Never());

    _floorFactory.Verify(f => f.CreateFloor(
        2, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    _input.Verify(i => i.ReadKey(), Times.Never());

    _playerDao.Verify(
        d => d.SavePlayerState(player),
        isCampaign ? Times.Once() : Times.Never());

    AssertNoProjectedScalingCalls();
    _lootService.VerifyNoOtherCalls();
}

[DataTestMethod]
[DataRow(true)]
[DataRow(false)]
public void Adventure_StandardAdvancementDeclined_DoesNotResetFloorSpecificState(bool isCampaign)
{
    // Arrange
    var floor = CreateFloor(1);

    var session = isCampaign
        ? StartCampaign(floor)
        : StartAdventureSession(floor);

    var player = session.Player;

    player.CurrentHealth -= 10;

    _input.Setup(i => i.ConfirmAction(AdvanceFloorPrompt)).Returns(false);

    QueueMenuActions(
        "Rest",
        "Progress To Next Floor",
        "Progress To Next Floor",
        ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreSame(floor, session.CurrentFloor);
    Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

    Assert.AreEqual(1, player.Level);
    Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Exactly(2));

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.EndsWith(". Rest", StringComparison.Ordinal)),
        ConsoleColor.Yellow), Times.Once());

    _output.Verify(o => o.WriteLine(
        "You have cleared the floor of monsters. Congratulations!",
        ConsoleColor.Green), Times.Once());

    _output.Verify(o => o.WriteLine(
        "You may continue exploring the current floor.",
        ConsoleColor.Cyan), Times.Exactly(2));

    _output.Verify(o => o.WriteLine(
        "\n=== Next Floor Map ===",
        ConsoleColor.Cyan), Times.Never());

    _mapManager.Verify(m => m.UpdateCurrentRoom(floor.GetEntrance()), Times.Once());

    _floorFactory.Verify(f => f.CreateFloor(
        2, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    // Campaign persists the rest checkpoint and confirmed exit.
    // Adventure persists neither operation.
    _playerDao.Verify(
        d => d.SavePlayerState(player),
        isCampaign ? Times.Exactly(2) : Times.Never());

    AssertNoProjectedScalingCalls();
    _lootService.VerifyNoOtherCalls();
}

[DataTestMethod]
[DataRow(false)]
[DataRow(true)]
public void Adventure_NextFloorMapSelectionCancelled_PreservesCurrentFloorAndRewards(
    bool hasPhysicalTreasure)
{
    // Arrange
    var floor = CreateFloor(1);
    var entrance = floor.GetEntrance();

    var boss = AddDefeatedBoss(floor, entrance);

    if (hasPhysicalTreasure)
    {
        boss.SetLoot(new Valuable
        {
            Name = "Ruby",
            Value = 50M
        });
    }

    var originalTreasure = boss.Treasure;

    var session = StartAdventureSession(floor);
    var player = session.Player;

    var originalLevel = player.Level;
    var originalHealth = player.CurrentHealth;
    var originalMaxHealth = player.MaxHealth;
    var originalGold = player.Inventory.Gold;
    var originalCapacity = player.Inventory.Capacity;
    var originalInventory = player.Inventory;
    var originalItemCount = player.Inventory.Items.Count;

    var originalAttack = player.Archetype.AttackBonus;
    var originalResource = player.Archetype.MaxResource;

    var expectedPrompt = hasPhysicalTreasure
        ? AdvanceWithTreasurePrompt
        : AdvanceFloorPrompt;

    var unexpectedPrompt = hasPhysicalTreasure
        ? AdvanceFloorPrompt
        : AdvanceWithTreasurePrompt;

    _input.Setup(i => i.ConfirmAction(expectedPrompt)).Returns(true);

    QueueFloorMapChoices(0);

    QueueMenuActions(
        "Progress To Next Floor",
        ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreSame(floor, session.CurrentFloor);
    Assert.AreSame(entrance, player.CurrentRoom);
    Assert.AreSame(originalInventory, player.Inventory);

    Assert.AreEqual(originalLevel, player.Level);
    Assert.AreEqual(originalHealth, player.CurrentHealth);
    Assert.AreEqual(originalMaxHealth, player.MaxHealth);

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
    Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

    Assert.AreEqual(originalAttack, player.Archetype.AttackBonus);
    Assert.AreEqual(originalResource, player.Archetype.MaxResource);

    Assert.AreSame(originalTreasure, boss.Treasure);

    Assert.IsFalse(boss.GoldLooted);
    Assert.IsFalse(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.IsTrue(floor.Monsters.Contains(boss));
    Assert.IsTrue(entrance.Monsters.Contains(boss));

    Assert.AreEqual(ExplorationStatus.Quit, session.Status);
    Assert.IsFalse(session.IsCampaign);

    _input.Verify(i => i.ConfirmAction(expectedPrompt), Times.Once());
    _input.Verify(i => i.ConfirmAction(unexpectedPrompt), Times.Never());

    _output.Verify(o => o.WriteLine(
        "\n=== Next Floor Map ===",
        ConsoleColor.Cyan), Times.Once());

    _output.Verify(o => o.WriteLine(
        "Map selection cancelled. You remain on the current floor.",
        ConsoleColor.Yellow), Times.Once());

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.Contains("You have advanced to Floor")),
        It.IsAny<ConsoleColor>()), Times.Never());

    Assert.AreEqual(0, _floorMapChoices.Count);

    _floorFactory.Verify(f => f.CreateFloor(
        2, false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    _input.Verify(i => i.ReadKey(), Times.Never());

    _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

    AssertNoProjectedScalingCalls();
    _lootService.VerifyNoOtherCalls();
}

[TestMethod]
public void Adventure_NextFloorMapSelectionCancelled_DoesNotResetRestOrFloorNotice()
{
    // Arrange
    var floor = CreateFloor(1);

    var session = StartAdventureSession(floor);
    var player = session.Player;

    player.CurrentHealth -= 20;

    QueueFloorMapChoices(0, 0);

    QueueMenuActions(
        "Rest",
        "Progress To Next Floor",
        "Progress To Next Floor",
        ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreSame(floor, session.CurrentFloor);
    Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

    Assert.AreEqual(1, player.Level);
    Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    _output.Verify(o => o.WriteLine(
        It.Is<string>(message => message.EndsWith(". Rest", StringComparison.Ordinal)),
        ConsoleColor.Yellow), Times.Once());

    _output.Verify(o => o.WriteLine(
        "You have cleared the floor of monsters. Congratulations!",
        ConsoleColor.Green), Times.Once());

    _output.Verify(o => o.WriteLine(
        "\n=== Next Floor Map ===",
        ConsoleColor.Cyan), Times.Exactly(2));

    _output.Verify(o => o.WriteLine(
        "Map selection cancelled. You remain on the current floor.",
        ConsoleColor.Yellow), Times.Exactly(2));

    _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Exactly(2));

    _mapManager.Verify(m => m.UpdateCurrentRoom(floor.GetEntrance()), Times.Once());

    _floorFactory.Verify(f => f.CreateFloor(
            2, false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

    Assert.AreEqual(0, _floorMapChoices.Count);

    AssertNoProjectedScalingCalls();
    _lootService.VerifyNoOtherCalls();
}

[DataTestMethod]
[DataRow(1, false)]
[DataRow(2, true)]
public void Adventure_NextFloorMapSelectionCancelledThenRetried_AdvancesExactlyOnce(
    int mapChoice,
    bool generateRandomMap)
{
    // Arrange
    var firstFloor = CreateFloor(1);
    var entrance = firstFloor.GetEntrance();

    var boss = AddDefeatedBoss(firstFloor, entrance);

    var treasure = new Valuable
    {
        Name = "Uncollected Ruby",
        Value = 50M
    };

    boss.SetLoot(treasure);

    var nextFloor = CreateFloor(2);
    AddDistantMonster(nextFloor);

    var session = StartAdventureSession(firstFloor);
    var player = session.Player;

    var originalInventory = player.Inventory;
    var originalGold = player.Inventory.Gold;
    var originalItemCount = player.Inventory.Items.Count;

    var confirmationCount = 0;

    _input.Setup(i => i.ConfirmAction(AdvanceWithTreasurePrompt))
        .Returns(() =>
        {
            confirmationCount++;

            // State must still be unchanged on both attempts.
            Assert.AreEqual(1, player.Level);
            Assert.AreSame(firstFloor, session.CurrentFloor);
            Assert.AreSame(entrance, player.CurrentRoom);

            Assert.AreSame(originalInventory, player.Inventory);
            Assert.AreEqual(originalGold, player.Inventory.Gold);

            Assert.IsFalse(boss.GoldLooted);
            Assert.IsFalse(boss.IngredientsLooted);
            Assert.IsFalse(boss.TreasureLooted);

            _floorFactory.Verify(f => f.CreateFloor(
                2, false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
                Times.Never());

            AssertNoProjectedScalingCalls();
            _lootService.VerifyNoOtherCalls();

            return true;
        });

    _floorFactory.Setup(f => f.CreateFloor(
            2, false, generateRandomMap, _nextFloorProfile))
        .Returns(nextFloor);

    _lootService.Setup(l => l.CollectRemainingRewards(session))
        .Callback(() =>
        {
            Assert.AreEqual(2, confirmationCount);

            Assert.AreEqual(1, player.Level);
            Assert.AreEqual(originalGold, player.Inventory.Gold);

            Assert.AreSame(firstFloor, session.CurrentFloor);
            Assert.AreSame(entrance, player.CurrentRoom);
            Assert.AreSame(originalInventory, player.Inventory);

            Assert.AreEqual(ExplorationStatus.Running, session.Status);

            Assert.IsFalse(boss.GoldLooted);
            Assert.IsFalse(boss.IngredientsLooted);
            Assert.IsFalse(boss.TreasureLooted);

            player.Inventory.Gold += 150M;

            boss.GoldLooted = true;
            boss.IngredientsLooted = true;
        });

    QueueFloorMapChoices(0, mapChoice);

    QueueMenuActions(
        "Progress To Next Floor",
        "Progress To Next Floor",
        ReturnToMainMenu);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreEqual(2, confirmationCount);
    Assert.AreEqual(2, player.Level);

    Assert.AreSame(nextFloor, session.CurrentFloor);
    Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
    Assert.AreSame(originalInventory, player.Inventory);

    const decimal bossGoldReward = 150M;
    const decimal levelUpGoldReward = 2 * 8M;

    Assert.AreEqual(
        originalGold + bossGoldReward + levelUpGoldReward,
        player.Inventory.Gold);
    Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.IsFalse(player.Inventory.Items.Contains(treasure));

    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    _input.Verify(i => i.ConfirmAction(AdvanceWithTreasurePrompt), Times.Exactly(2));
    _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Never());

    _output.Verify(o => o.WriteLine(
        "Map selection cancelled. You remain on the current floor.",
        ConsoleColor.Yellow), Times.Once());

    _output.Verify(o => o.WriteLine(
        "\n=== Next Floor Map ===",
        ConsoleColor.Cyan), Times.Exactly(2));

    _output.Verify(o => o.WriteLine(
        "You have advanced to Floor 2!",
        ConsoleColor.Green), Times.Once());

    _floorFactory.Verify(f => f.CreateFloor(
        2, false, generateRandomMap, _nextFloorProfile),
        Times.Once());

    _floorFactory.Verify(f => f.CreateFloor(
        2, false, !generateRandomMap, It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    VerifyRemainingRewards(session);

    AssertProjectedScalingCalls(player, 2, Times.Once());

    _input.Verify(i => i.ReadKey(), Times.Once());

    _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

    Assert.AreEqual(0, _floorMapChoices.Count);
}


}