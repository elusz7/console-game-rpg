using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

public partial class AdventureServiceTests
{
    [TestMethod]
    public void Adventure_LivingMonstersInCurrentRoom_HidesNonCombatActions()
    {
        // Arrange
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        var connectedRoom = new Room("Eastern Chamber", "An adjacent chamber.");
        entrance.East = connectedRoom;
        connectedRoom.West = entrance;
        floor.Rooms.Add(connectedRoom);

        var livingMonster = AddMonsterToFloor(floor, entrance, "Living Goblin", 20);
        var defeatedMonster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var session = StartCampaign(floor);

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(o => o.WriteLine(
            "1. Fight Monsters",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "0. Return to Main Menu",
            ConsoleColor.Yellow), Times.Once());

        foreach (var option in new[]
                 {
                     "Rest",
                     "Speak To Merchant",
                     "Manage Equipment",
                     "Craft Runes",
                     "Examine Monsters",
                     "View Map",
                     "Move to Another Room",
                     "Progress To Next Floor",
                     "Complete Campaign"
                 })
        {
            _output.Verify(o => o.WriteLine(
                It.Is<string>(message => message.EndsWith(". " + option, StringComparison.Ordinal)),
                ConsoleColor.Yellow), Times.Never());
        }

        Assert.IsFalse(session.IsFloorCleared);
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        Assert.AreEqual(20, livingMonster.CurrentHealth);
        Assert.AreEqual(0, defeatedMonster.CurrentHealth);

        Assert.IsTrue(entrance.Monsters.Contains(livingMonster));
        Assert.IsTrue(entrance.Monsters.Contains(defeatedMonster));

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Never());

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineTreasureException_DisplaysErrorAndContinues()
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
            Name = "Heavy Sword",
            Weight = 1000M,
            Value = 25M
        };

        monster.SetLoot(treasure);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(monster);

        _lootService
            .Setup(l => l.LootMonster(session, monster, true))
            .Throws(new TreasureException(
                "Will exceed carrying capacity."));

        _input
            .Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(true);

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Will exceed carrying capacity.")),
                ConsoleColor.Red),
            Times.Once);

        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));

        _lootService.Verify(
            l => l.LootMonster(session, monster, true),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        AssertNoProjectedScalingCalls();
    }
}

public partial class AdventureServiceSuccessTests
{
    [TestMethod]
    public void Adventure_ExamineDeadMonster_LootsThenQuits()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var defeated = AddMonsterToFloor(
            floor,
            entrance,
            "Defeated Goblin",
            0);

        var livingMonster = AddDistantMonster(floor);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(defeated);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                defeated,
                true))
            .Callback(() =>
            {
                defeated.IngredientsLooted = true;
                defeated.TreasureLooted = true;

                entrance.Monsters.RemoveAll(m => ReferenceEquals(m, defeated));

                floor.Monsters.RemoveAll(m => ReferenceEquals(m, defeated));
            });

        // First menu:
        // 1. Examine Monsters
        // 2. Rest
        // 3. Speak To Merchant
        // 4. Manage Equipment
        // 5. Craft Runes
        // 6. Quit Campaigning
        //
        // After examination:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Quit Campaigning

        QueueMenuActions("Examine Monsters", ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _lootService.Verify(
            l => l.LootMonster(
                session,
                defeated,
                true),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        Assert.IsTrue(defeated.IngredientsLooted);
        Assert.IsTrue(defeated.TreasureLooted);

        Assert.IsFalse(
            entrance.Monsters.Contains(defeated));

        Assert.IsFalse(
            floor.Monsters.Contains(defeated));

        // Living monsters must not be affected.
        Assert.IsTrue(
            floor.Monsters.Contains(livingMonster));

        Assert.AreEqual(
            10,
            livingMonster.CurrentHealth);

        Assert.IsFalse(session.IsFloorCleared);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, session.Player.CurrentRoom);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineCancelled_DoesNotLootMonster()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var treasure = new Valuable
        {
            Name = "Ruby",
            Value = 25M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((Monster?)null);

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(treasure, monster.Treasure);

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsTrue(entrance.Monsters.Contains(monster));

        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

        _lootService.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(
            "\nMonster inspection cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nNo monster selected.",
            ConsoleColor.Red), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            "Select a monster to examine",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Once());

        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_NoDefeatedMonsters_DoesNotOfferExamination()
    {
        // Arrange
        var floor = CreateFloor(1);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);
        var entrance = floor.GetEntrance();

        Assert.AreEqual(0, entrance.Monsters.Count);

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(
                ". Examine Monsters", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Never());

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineMonsterListBecomesEmpty_DisplaysFeedbackWithoutSelector()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var session = StartCampaign(floor);

        var menuRequests = 0;

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int _, bool _) =>
            {
                menuRequests++;

                if (menuRequests == 1)
                {
                    // Examine Monsters was offered as the first action.
                    _output.Verify(o => o.WriteLine(
                        "1. Examine Monsters",
                        ConsoleColor.Yellow), Times.Once());

                    // Simulate the monster disappearing before examination.
                    entrance.Monsters.Remove(monster);
                    floor.Monsters.Remove(monster);

                    return 1;
                }

                if (menuRequests == 2)
                    return 0;

                throw new AssertFailedException("Unexpected additional room menu.");
            });

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, menuRequests);

        _output.Verify(o => o.WriteLine(
            "\nThere are no monsters to examine.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Never());

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.AreEqual(0, floor.Monsters.Count);

        _lootService.VerifyNoOtherCalls();
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineMonsterRemovedDuringSelection_DoesNotCollectRewards()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var treasure = new Valuable
        {
            Name = "Ruby",
            Value = 25M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(() =>
            {
                entrance.Monsters.Remove(monster);
                floor.Monsters.Remove(monster);

                return monster;
            });

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsFalse(entrance.Monsters.Contains(monster));
        Assert.IsFalse(floor.Monsters.Contains(monster));

        _output.Verify(o => o.WriteLine(
            "\nThe selected monster is no longer available to examine.",
            ConsoleColor.Yellow), Times.Once());

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineMonsterNoLongerDefeated_DoesNotCollectRewards()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var session = StartCampaign(floor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(() =>
            {
                monster.CurrentHealth = 1;

                return monster;
            });

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(1, monster.CurrentHealth);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsTrue(entrance.Monsters.Contains(monster));
        Assert.IsTrue(floor.Monsters.Contains(monster));

        Assert.IsFalse(session.IsFloorCleared);

        _output.Verify(o => o.WriteLine(
            "\nThe selected monster is no longer available to examine.",
            ConsoleColor.Yellow), Times.Once());

        // The next menu must recognize that combat is required.
        _output.Verify(o => o.WriteLine(
            "1. Fight Monsters",
            ConsoleColor.Yellow), Times.Once());

        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineMonsterFromDifferentRoom_DoesNotCollectRewards()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var localMonster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var distantRoom = new Room("Distant Chamber", "Another chamber.");
        floor.Rooms.Add(distantRoom);

        // Intentionally use the same name to verify object identity.
        var distantMonster = AddMonsterToFloor(floor, distantRoom, "Defeated Goblin", 0);

        var localTreasure = new Valuable { Name = "Ruby", Value = 25M };
        var distantTreasure = new Valuable { Name = "Emerald", Value = 50M };

        localMonster.SetLoot(localTreasure);
        distantMonster.SetLoot(distantTreasure);

        var session = StartCampaign(floor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((List<Monster> monsters, Func<Monster, string> _, string _, Func<Monster, ConsoleColor>? _) =>
            {
                Assert.AreEqual(1, monsters.Count);
                Assert.AreSame(localMonster, monsters.Single());

                return distantMonster;
            });

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(localTreasure, localMonster.Treasure);
        Assert.AreSame(distantTreasure, distantMonster.Treasure);

        Assert.IsFalse(localMonster.TreasureLooted);
        Assert.IsFalse(localMonster.IngredientsLooted);
        Assert.IsFalse(distantMonster.TreasureLooted);
        Assert.IsFalse(distantMonster.IngredientsLooted);

        Assert.IsTrue(entrance.Monsters.Contains(localMonster));
        Assert.IsTrue(distantRoom.Monsters.Contains(distantMonster));

        _output.Verify(o => o.WriteLine(
            "\nThe selected monster is no longer available to examine.",
            ConsoleColor.Yellow), Times.Once());

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _lootService.VerifyNoOtherCalls();
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineCancelledThenRetried_CollectsRewardsExactlyOnce()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var monster = AddMonsterToFloor(floor, entrance, "Defeated Goblin", 0);

        var treasure = new Valuable
        {
            Name = "Ruby",
            Value = 25M,
            Weight = 1M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalItemCount = player.Inventory.Items.Count;

        _input.SetupSequence(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((Monster?)null)
            .Returns(monster)
            .Throws(new AssertFailedException("Unexpected additional monster selection."));

        _lootService.Setup(l => l.LootMonster(session, monster, true))
            .Callback(() =>
            {
                Assert.IsFalse(monster.TreasureLooted);
                Assert.IsFalse(monster.IngredientsLooted);

                // Transfer ownership through the existing domain operation.
                player.Loot(monster);

                monster.TreasureLooted = true;
                monster.IngredientsLooted = true;

                entrance.Monsters.Remove(monster);
                floor.Monsters.Remove(monster);
            });

        QueueMenuActions(
            "Examine Monsters",
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(originalItemCount + 1, player.Inventory.Items.Count);

        Assert.AreEqual(1, player.Inventory.Items.Count(item => ReferenceEquals(item, treasure)));

        Assert.IsNull(monster.Treasure);

        Assert.IsNull(treasure.Monster);
        Assert.IsNull(treasure.MonsterId);

        Assert.AreSame(player.Inventory, treasure.Inventory);
        Assert.AreEqual(player.Inventory.Id, treasure.InventoryId);

        Assert.AreEqual(0, player.ActionItems.Count);

        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsTrue(monster.IngredientsLooted);

        Assert.IsFalse(entrance.Monsters.Contains(monster));
        Assert.IsFalse(floor.Monsters.Contains(monster));

        _output.Verify(o => o.WriteLine(
            "\nMonster inspection cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            "Select a monster to examine",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Exactly(2));

        _lootService.Verify(l => l.LootMonster(session, monster, true), Times.Once());
        _lootService.VerifyNoOtherCalls();

        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once());

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineSuccessful_DisplaysAndClearsRewardMessages()
    {
        // Arrange
        var floor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.ClearActionItems();

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(monster);

        _lootService
            .Setup(l => l.LootMonster(session, monster, true))
            .Callback(() =>
            {
                player.AddActionItem(
                    "You found a Ruby on Defeated Goblin!");

                monster.IngredientsLooted = true;
                monster.TreasureLooted = true;

                floor.Monsters.Remove(monster);
                floor.GetEntrance().Monsters.Remove(monster);
            });

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You found a Ruby on Defeated Goblin!",
                ConsoleColor.Magenta),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);

        _lootService.Verify(
            l => l.LootMonster(session, monster, true),
            Times.Once);

        Assert.IsFalse(floor.Monsters.Contains(monster));

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, player.Level);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_ExamineTreasureFailure_DisplaysPreviouslyCollectedRewards()
    {
        // Arrange
        var floor = CreateFloor(1);

        var boss = AddDefeatedBoss(
            floor,
            floor.GetEntrance());

        var treasure = new Weapon
        {
            Name = "Heavy Sword",
            Weight = 1000M,
            Value = 50M
        };

        boss.SetLoot(treasure);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.ClearActionItems();

        var originalGold = player.Inventory.Gold;

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(boss);

        _lootService
            .Setup(l => l.LootMonster(session, boss, true))
            .Callback(() =>
            {
                player.Inventory.Gold += 150M;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;

                player.AddActionItem(
                    "You collected 150 gold from Defeated Boss!");

                throw new TreasureException(
                    "Will exceed carrying capacity.");
            });

        QueueMenuActions(
            "Examine Monsters",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            originalGold + 150M,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsTrue(floor.Monsters.Contains(boss));

        _output.Verify(
            o => o.WriteLine(
                "You collected 150 gold from Defeated Boss!",
                ConsoleColor.Magenta),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Will exceed carrying capacity.")),
                ConsoleColor.Red),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);

        Assert.AreEqual(
            ExplorationStatus.Quit,
            session.Status);

        AssertNoProjectedScalingCalls();
    }

    // Controlled combat outcome; these tests check AdventureService orchestration, not damage math.
    private sealed class OutcomeMonster : Monster
    {
        public bool DefeatPlayer { get; init; }
        public bool CompleteLoot { get; init; }
        public int Attacks { get; private set; }
        public IReadOnlyList<IMonster> Participants { get; private set; } = [];

        public override decimal GetStat(StatType stat) =>
            stat == StatType.Speed ? (DefeatPlayer ? 10000m : 0m) : base.GetStat(stat);

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
        {
            Attacks++;
            Participants = allies.ToArray();
            if (DefeatPlayer) target.CurrentHealth = 0;
            else
            {
                CurrentHealth = 0;
                IngredientsLooted = CompleteLoot;
                TreasureLooted = CompleteLoot;
            }

            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
        }
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Adventure_CombatVictory_FiltersLivingMonstersAndCleansUpOnlyFullyLootedEnemies(bool completeLoot)
    {
        var floor = CreateFloor(1);
        var room = floor.GetEntrance();
        var previouslyDefeated = AddMonsterToFloor(floor, room, "Previously defeated", 0);
        var monster = new OutcomeMonster
        {
            Name = "Living Monster", CurrentHealth = 10, MaxHealth = 10, Room = room,
            DamageType = DamageType.Martial, CompleteLoot = completeLoot
        };
        room.Monsters.Add(monster);
        floor.Monsters.Add(monster);
        var session = StartCampaign(floor);
        session.Player.Archetype.Speed = 100m;
        QueueMenuActions("Fight Monsters", "Skip Turn", ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(1, monster.Attacks);
        Assert.AreEqual(1, monster.Participants.Count);
        Assert.AreSame(monster, monster.Participants.Single());
        Assert.AreEqual(0, monster.CurrentHealth);
        Assert.AreEqual(!completeLoot, room.Monsters.Contains(monster));
        Assert.AreEqual(!completeLoot, floor.Monsters.Contains(monster));
        Assert.IsTrue(room.Monsters.Contains(previouslyDefeated));
        Assert.IsTrue(floor.Monsters.Contains(previouslyDefeated));
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        _output.Verify(o => o.WriteLine("\nYou have defeated all the monsters in the room!", ConsoleColor.Green),
            Times.Once());
        _output.Verify(o => o.WriteLine(
            "\nPress any key to continue...",
            ConsoleColor.DarkCyan), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Once());
        _lootService.VerifyNoOtherCalls();
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());
    }

    [TestMethod]
public void Adventure_CombatVictory_DisplaysResultsBeforeClearingAndReturningToRoom()
{
    // Arrange
    var floor = CreateFloor(1);
    var room = floor.GetEntrance();

    var monster = new OutcomeMonster
    {
        Name = "Living Monster",
        CurrentHealth = 10,
        MaxHealth = 10,
        Room = room,
        DamageType = DamageType.Martial,
        CompleteLoot = false
    };

    room.Monsters.Add(monster);
    floor.Monsters.Add(monster);

    var session = StartCampaign(floor);
    session.Player.Archetype.Speed = 100M;

    QueueMenuActions("Fight Monsters", "Skip Turn", ReturnToMainMenu);

    var pauseObserved = false;

    _input.Setup(i => i.ReadKey())
        .Returns(() =>
        {
            var calls = _output.Invocations.ToList();

            var victoryIndex = calls.FindLastIndex(call =>
                call.Method.Name == nameof(IOutputManager.WriteLine) &&
                call.Arguments.Count > 0 &&
                Equals(call.Arguments[0],
                    "\nYou have defeated all the monsters in the room!"));

            var pauseIndex = calls.FindLastIndex(call =>
                call.Method.Name == nameof(IOutputManager.WriteLine) &&
                call.Arguments.Count > 0 &&
                Equals(call.Arguments[0],
                    "\nPress any key to continue..."));

            var displayIndex = calls.FindLastIndex(call =>
                call.Method.Name == nameof(IOutputManager.Display));

            Assert.IsTrue(victoryIndex >= 0,
                "Victory feedback should be written before pausing.");

            Assert.IsTrue(pauseIndex > victoryIndex,
                "The continuation prompt should follow the victory feedback.");

            Assert.IsTrue(displayIndex > pauseIndex,
                "Pending combat output should be displayed before requesting input.");

            Assert.IsFalse(calls.Skip(victoryIndex + 1).Any(call =>
                call.Method.Name == nameof(IOutputManager.Clear)),
                "Victory feedback must not be cleared before the player acknowledges it.");

            pauseObserved = true;

            return default(ConsoleKeyInfo);
        });

    // Act
    _service.Adventure();

    // Assert
    Assert.IsTrue(pauseObserved);
    Assert.AreEqual(0, monster.CurrentHealth);
    Assert.AreEqual(ExplorationStatus.Quit, session.Status);

    _input.Verify(i => i.ReadKey(), Times.Once());
    _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());
}

    [TestMethod]
    public void Adventure_CombatDefeat_EndsSessionWithoutVictoryOutputOrAnotherMenu()
    {
        var floor = CreateFloor(1);
        var room = floor.GetEntrance();
        var monster = new OutcomeMonster
        {
            Name = "Lethal Monster", CurrentHealth = 10, MaxHealth = 10, Room = room,
            DamageType = DamageType.Martial, DefeatPlayer = true
        };
        room.Monsters.Add(monster);
        floor.Monsters.Add(monster);
        var session = StartCampaign(floor);
        QueueMenuActions("Fight Monsters");

        _service.Adventure();

        Assert.AreEqual(1, monster.Attacks);
        Assert.AreEqual(ExplorationStatus.PlayerDead, session.Status);
        Assert.AreEqual(0, session.Player.CurrentHealth);
        Assert.IsTrue(floor.Monsters.Contains(monster));
        _output.Verify(o => o.WriteLine("\nYou have defeated all the monsters in the room!", ConsoleColor.Green),
            Times.Never());
        _input.Verify(i => i.ReadKey(), Times.Once());
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_ExamineUnexpectedFailure_PropagatesButDisplaysPendingRewards()
    {
        var floor = CreateFloor(1);
        var monster = AddMonsterToFloor(floor, floor.GetEntrance(), "Defeated Monster", 0);
        var session = StartCampaign(floor);
        var error = new NotSupportedException("Unexpected loot failure.");
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
            "Select a monster to examine", It.IsAny<Func<Monster, ConsoleColor>?>())).Returns(monster);
        _lootService.Setup(l => l.LootMonster(session, monster, true)).Callback(() =>
        {
            session.Player.AddActionItem("Reward collected before failure.");
            throw error;
        });
        QueueMenuActions("Examine Monsters");

        Assert.AreSame(error, Assert.ThrowsException<NotSupportedException>(() => _service.Adventure()));

        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        _output.Verify(o => o.WriteLine("Reward collected before failure.", ConsoleColor.Magenta), Times.Once());
        Assert.AreEqual(0, session.Player.ActionItems.Count);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _lootService.Verify(l => l.LootMonster(session, monster, true), Times.Once());
    }
}