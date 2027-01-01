using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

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
                CompleteWithTreasurePrompt))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            ExplorationStatus.Quit,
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

        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("has successfully completed the campaign")),
            ConsoleColor.Magenta), Times.Never());

        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        Assert.IsTrue(floor.Monsters.Contains(boss));
        Assert.IsTrue(floor.GetEntrance().Monsters.Contains(boss));

        _input.Verify(i => i.ReadKey(), Times.Never());

        _lootService.VerifyNoOtherCalls();

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(
                CompleteWithTreasurePrompt),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }
    
    private void VerifyRemainingRewards(GameSession session, int count = 1)
    {
        _lootService.Verify(l => l.CollectRemainingRewards(session), Times.Exactly(count));
        _lootService.VerifyNoOtherCalls();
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

        var expectedException = new InvalidOperationException("Final reward collection failed.");

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, session.Player.Level);
                Assert.AreSame(floor, session.CurrentFloor);
                Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

                throw expectedException;
            });

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Callback(() =>
            {
                Assert.AreEqual(
                    ExplorationStatus.Running,
                    session.Status);
            })
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(20, session.Player.Level);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "You may continue exploring or attempt advancement again.",
            ConsoleColor.Cyan), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Never());

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("has successfully completed the campaign")),
                ConsoleColor.Magenta),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        VerifyRemainingRewards(session);
        
        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsTrue(floor.GetEntrance().Monsters.Contains(monster));
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        _output.Verify(o => o.WriteLine(
            $"\nUnable to advance: {expectedException.Message}",
            ConsoleColor.Red), Times.Once());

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
        var player = session.Player;

        player.Level = 20;

        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;

        var expectedException = new InvalidOperationException(
            "Final campaign save failed.");

        _playerDao.Setup(d => d.SavePlayerState(player))
            .Callback(() =>
            {
                Assert.AreEqual(ExplorationStatus.Completed, session.Status);

                throw expectedException;
            });

        QueueMenuActions("Complete Campaign");

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        // Assert
        Assert.AreSame(expectedException, exception);
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(20, player.Level);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _floorFactory.Verify(f => f.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

        // Persistence failed before reading the final continue prompt.
        _input.Verify(i => i.ReadKey(), Times.Never());

        AssertNoProjectedScalingCalls();
        VerifyRemainingRewards(session);

        var inputCalls = _input.Invocations.Count;
        var outputCalls = _output.Invocations.Count;

        // An already-completed session must not restart after a failed save.
        _service.Adventure();
        
        VerifyRemainingRewards(session);

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(inputCalls, _input.Invocations.Count);
        Assert.AreEqual(outputCalls, _output.Invocations.Count);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());
    }
}

public partial class AdventureServiceSuccessTests
{
    [TestMethod]
    public void Adventure_FinalCampaignNoPhysicalTreasure_DeclinedCompletion_PreservesState()
    {
        // Arrange
        var floor = CreateFloor(20);
        var entrance = floor.GetEntrance();

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        var boss = AddDefeatedBoss(floor, entrance, "Final Boss");

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;
        var originalAttack = player.Archetype.AttackBonus;
        var originalResource = player.Archetype.MaxResource;

        _input.Setup(i => i.ConfirmAction(CompleteCampaignPrompt))
            .Returns(false);

        QueueMenuActions(
            "Complete Campaign",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreEqual(originalAttack, player.Archetype.AttackBonus);
        Assert.AreEqual(originalResource, player.Archetype.MaxResource);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);

        Assert.IsTrue(floor.Monsters.Contains(boss));
        Assert.IsTrue(entrance.Monsters.Contains(boss));

        Assert.IsTrue(session.IsFloorCleared);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("has successfully completed the campaign")),
            ConsoleColor.Magenta), Times.Never());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _floorFactory.Verify(f => f.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        // Only the subsequent confirmed exit saves the Campaign.
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignCompletionDeclined_DoesNotResetRestOrFloorNotice()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        player.CurrentHealth -= 10;

        _input.Setup(i => i.ConfirmAction(CompleteCampaignPrompt))
            .Returns(false);

        QueueMenuActions(
            "Rest",
            "Complete Campaign",
            "Complete Campaign",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(". Rest", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You have cleared the floor of monsters. Congratulations!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            "Return to the entrance when you are ready to complete the campaign.",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("has successfully completed the campaign")),
            ConsoleColor.Magenta), Times.Never());

        _mapManager.Verify(m => m.UpdateCurrentRoom(floor.GetEntrance()), Times.Once());

        // One rest checkpoint and one confirmed exit.
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Exactly(2));

        _floorFactory.Verify(f => f.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }
    
    private void VerifyRemainingRewards(GameSession session, int count = 1)
    {
        _lootService.Verify(l => l.CollectRemainingRewards(session), Times.Exactly(count));
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Adventure_FinalCampaignCompletionDeclinedThenConfirmed_CompletesAndSavesOnce(
        bool hasPhysicalTreasure)
    {
        // Arrange
        var floor = CreateFloor(20);
        var entrance = floor.GetEntrance();

        var session = StartCampaignAtLevel(floor, 20);
        var player = session.Player;

        var boss = AddDefeatedBoss(floor, entrance, "Final Boss");

        if (hasPhysicalTreasure)
        {
            boss.SetLoot(new Valuable
            {
                Name = "Final Boss Ruby",
                Value = 500M
            });
        }

        var originalTreasure = boss.Treasure;
        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalInventory = player.Inventory;

        var expectedPrompt = hasPhysicalTreasure
            ? CompleteWithTreasurePrompt
            : CompleteCampaignPrompt;

        var unexpectedPrompt = hasPhysicalTreasure
            ? CompleteCampaignPrompt
            : CompleteWithTreasurePrompt;

        var confirmationCount = 0;

        _input.Setup(i => i.ConfirmAction(expectedPrompt))
            .Returns(() =>
            {
                confirmationCount++;

                // Both prompts must occur before the completion transaction.
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, player.Level);

                Assert.AreSame(floor, session.CurrentFloor);
                Assert.AreSame(entrance, player.CurrentRoom);
                Assert.AreSame(originalInventory, player.Inventory);

                Assert.AreEqual(originalGold, player.Inventory.Gold);

                Assert.IsFalse(boss.GoldLooted);
                Assert.IsFalse(boss.IngredientsLooted);
                Assert.IsFalse(boss.TreasureLooted);

                _lootService.VerifyNoOtherCalls();

                _playerDao.Verify(
                    d => d.SavePlayerState(It.IsAny<Player>()),
                    Times.Never());

                return confirmationCount switch
                {
                    1 => false,
                    2 => true,
                    _ => throw new AssertFailedException("Unexpected additional completion confirmation.")
                };
            });

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, player.Level);
                Assert.AreEqual(2, confirmationCount);

                Assert.AreSame(floor, session.CurrentFloor);
                Assert.AreSame(entrance, player.CurrentRoom);

                player.Inventory.Gold += 500M;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;

                if (!hasPhysicalTreasure)
                {
                    boss.TreasureLooted = true;

                    floor.Monsters.Remove(boss);
                    entrance.Monsters.Remove(boss);
                }
            });

        _playerDao.Setup(d => d.SavePlayerState(player))
            .Callback<Player>(savedPlayer =>
            {
                Assert.AreEqual(ExplorationStatus.Completed, session.Status);
                Assert.AreEqual(20, savedPlayer.Level);
                Assert.AreEqual(originalGold + 500M, savedPlayer.Inventory.Gold);

                Assert.IsTrue(boss.GoldLooted);
                Assert.IsTrue(boss.IngredientsLooted);
            });

        QueueMenuActions(
            "Complete Campaign",
            "Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, confirmationCount);
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);

        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(originalGold + 500M, player.Inventory.Gold);
        Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.AreEqual(!hasPhysicalTreasure, boss.TreasureLooted);

        Assert.AreEqual(hasPhysicalTreasure, floor.Monsters.Contains(boss));
        Assert.AreEqual(hasPhysicalTreasure, entrance.Monsters.Contains(boss));

        Assert.AreSame(originalTreasure, boss.Treasure);

        _input.Verify(i => i.ConfirmAction(expectedPrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(unexpectedPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        VerifyRemainingRewards(session);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"{player.Name} has successfully completed the campaign!",
            ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _floorFactory.Verify(f => f.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _input.Verify(i => i.ReadKey(), Times.Once());

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignFloorAwayFromEntrance_DoesNotOfferCompletion()
    {
        // Arrange
        var floor = CreateFloor(20);
        var entrance = floor.GetEntrance();

        var chamber = new Room("Final Chamber", "The defeated boss's chamber.");

        entrance.North = chamber;
        chamber.South = entrance;

        floor.Rooms.Add(chamber);

        var session = StartCampaignAtLevel(floor, 20);

        session.Player.CurrentRoom = chamber;

        Assert.IsTrue(session.IsFloorCleared);

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(20, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(". Complete Campaign", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(". Move to Another Room", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "Return to the entrance when you are ready to complete the campaign.",
            ConsoleColor.Cyan), Times.Once());

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_FinalCampaignFloor_ReturnsToEntranceThenCompletesSuccessfully()
    {
        // Arrange
        var floor = CreateFloor(20);
        var entrance = floor.GetEntrance();

        var chamber = new Room("Final Chamber", "The defeated boss's chamber.");

        entrance.North = chamber;
        chamber.South = entrance;

        floor.Rooms.Add(chamber);

        var session = StartCampaignAtLevel(floor, 20);

        session.Player.CurrentRoom = chamber;

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns("South");

        _input.Setup(i => i.ConfirmAction(CompleteCampaignPrompt))
            .Returns(() =>
            {
                Assert.AreSame(entrance, session.Player.CurrentRoom);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                return true;
            });

        QueueMenuActions(
            "Move to Another Room",
            "Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, session.Player.CurrentRoom);

        _mapManager.Verify(m => m.UpdateCurrentRoom(chamber), Times.Once());
        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Once());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(". Complete Campaign", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _floorFactory.Verify(f => f.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Once());

        AssertNoProjectedScalingCalls();
        VerifyRemainingRewards(session);
    }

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
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(finalFloor, session.CurrentFloor);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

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
        
        VerifyRemainingRewards(session);
    }

    [TestMethod]
    public void Adventure_FinalCampaignFloor_DisplaysCompletionOption()
    {
        // Arrange
        var floor = CreateFloor(20);

        var session = StartCampaignAtLevel(floor, 20);

        QueueMenuActions(ReturnToMainMenu);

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
                "Return to the entrance when you are ready to complete the campaign.",
                ConsoleColor.Cyan),
            Times.Once);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once());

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
                    ExplorationStatus.Completed,
                    session.Status);
            });

        QueueMenuActions("Complete Campaign");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            ExplorationStatus.Completed,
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

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Once());

        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyRemainingRewards(session);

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
                CompleteWithTreasurePrompt))
            .Returns(true);

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, player.Level);
                Assert.AreSame(floor, session.CurrentFloor);
                Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

                player.Inventory.Gold += simulatedReward;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;

                player.AddActionItem("You collected 500 gold from Final Boss!");
            });

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(savedPlayer =>
            {
                Assert.AreEqual(
                    ExplorationStatus.Completed,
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
            ExplorationStatus.Completed,
            session.Status);

        Assert.AreEqual(20, player.Level);

        Assert.AreEqual(
            originalGold + simulatedReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        Assert.IsFalse(boss.TreasureLooted);
        Assert.AreSame(treasure, boss.Treasure);

        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nUncollected treasures: 1",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Once());

        VerifyRemainingRewards(session);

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

        var expectedException = new InvalidOperationException("Ingredient collection failed.");

        _lootService.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                attempts++;

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, player.Level);
                Assert.AreSame(floor, session.CurrentFloor);
                Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

                _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

                if (!boss.GoldLooted)
                {
                    player.Inventory.Gold += 500M;
                    boss.GoldLooted = true;
                }

                if (attempts == 1)
                {
                    Assert.IsFalse(boss.IngredientsLooted);

                    throw expectedException;
                }

                // Previously collected gold must survive the failed attempt.
                Assert.AreEqual(originalGold + 500M, player.Inventory.Gold);
                Assert.IsTrue(boss.GoldLooted);

                boss.IngredientsLooted = true;
                boss.TreasureLooted = true;

                floor.Monsters.Remove(boss);
                floor.GetEntrance().Monsters.Remove(boss);
            });

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(savedPlayer =>
            {
                Assert.AreEqual(
                    ExplorationStatus.Completed,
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
            ExplorationStatus.Completed,
            session.Status);

        Assert.AreEqual(20, player.Level);

        Assert.AreEqual(
            originalGold + 500M,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        _input.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Exactly(2));

        _input.Verify(i => i.ConfirmAction(CompleteWithTreasurePrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            $"{player.Name} has successfully completed the campaign!",
            ConsoleColor.Magenta), Times.Once());

        VerifyRemainingRewards(session, 2);
        
        Assert.IsTrue(boss.TreasureLooted);

        Assert.IsFalse(floor.Monsters.Contains(boss));
        Assert.IsFalse(floor.GetEntrance().Monsters.Contains(boss));

        Assert.AreEqual(0, player.ActionItems.Count);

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