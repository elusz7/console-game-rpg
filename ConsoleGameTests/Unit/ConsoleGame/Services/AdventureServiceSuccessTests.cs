using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class AdventureServiceSuccessTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<IFloorFactory> _floorFactory = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IMapManager> _mapManager = null!;
    private Mock<ILootService> _lootService = null!;

    private AdventureService _service = null!;
    private Player? _createdPlayer;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>();
        _archetypeDao = new Mock<IArchetypeDao>();
        _floorFactory = new Mock<IFloorFactory>();
        _itemFactory = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();
        _mapManager = new Mock<IMapManager>();
        _lootService = new Mock<ILootService>();

        var archetype = new Archetype
        {
            Id = 1,
            Name = "Warrior",
            HealthBase = 100,
            ArchetypeType = ArchetypeType.Martial,
            Skills = []
        };

        _archetypeDao.Setup(d => d.GetAllArchetypes())
            .Returns([archetype]);

        _input.Setup(i => i.ReadString(
                It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("Test Hero");

        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns(archetype);

        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(p =>
            {
                p.Id = 1;
                p.Inventory.Id = 1;
                _createdPlayer = p;
            });

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns(10);
        _random.Setup(r => r.NextDouble()).Returns(0.5);
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(new List<Item>());

        var playerHelper = new PlayerHelper(
            _input.Object, _output.Object,
            _playerDao.Object, _archetypeDao.Object);

        var campaign = new CampaignService(playerHelper);
        var progression = new FloorProgressionService(
            _floorFactory.Object, _lootService.Object);

        _service = new AdventureService(
            _output.Object,
            _input.Object,
            playerHelper,
            _mapManager.Object,
            null!, // CombatHelper: no combat action in this suite
            null!, // MerchantHelper: merchant already met
            null!, // EquipmentHelper: equipment menu not selected
            _floorFactory.Object,
            progression,
            new RoomNavigationService(),
            _lootService.Object,
            campaign,
            null!); // CraftMenu: crafting menu not selected

        _input.Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);
    }

    private Floor CreateFloor(int level)
    {
        var floor = new Floor(_itemFactory.Object, _random.Object)
        {
            Level = level,
            HasMetMerchant = true
        };
        floor.Rooms.Add(new Room("Entrance", "A quiet entrance."));
        return floor;
    }

    private static Monster CreateMonster(string name, int health) => new()
    {
        Name = name,
        CurrentHealth = health,
        MaxHealth = Math.Max(1, health)
    };

    private GameSession StartCampaign(Floor firstFloor)
    {
        _floorFactory.Setup(f => f.CreateFloor(1, true, false))
            .Returns(firstFloor);

        Assert.IsTrue(_service.SetUpCampaign(), "Campaign setup must succeed.");
        Assert.IsNotNull(_createdPlayer);

        var sessionField = typeof(AdventureService).GetField(
            "_session", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(sessionField);

        var session = sessionField.GetValue(_service) as GameSession;
        Assert.IsNotNull(session);
        return session;
    }

    private void QueueMenuChoices(params int[] choices)
    {
        var pending = new Queue<int>(choices);
        _input.Setup(i => i.ReadInt(
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns(() =>
            {
                if (pending.Count == 0)
                    throw new AssertFailedException(
                        "AdventureService requested an unexpected menu choice. " +
                        "Check the available options and game-loop state.");
                return pending.Dequeue();
            });
    }

    [TestMethod]
    public void Adventure_MoveNorthThenQuit_UpdatesCurrentRoom()
    {
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();
        var north = new Room("Northern Chamber", "A chamber to the north.");
        entrance.North = north;
        floor.Rooms.Add(north);

        // Keep the floor uncleared without blocking movement at the entrance.
        floor.Monsters.Add(CreateMonster("Distant Goblin", 10));
        var session = StartCampaign(floor);

        // Entrance: Rest, Merchant, Equipment, Craft, Go North, Quit.
        // North chamber: Quit.
        QueueMenuChoices(5, 1);

        _service.Adventure();

        Assert.AreSame(north, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(AdventureStatus.Quit, session.Status);
        _mapManager.Verify(m => m.UpdateCurrentRoom(north), Times.Once);
        _itemFactory.Verify(f => f.CreateMerchantItems(1), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once);
    }

    [TestMethod]
    public void Adventure_ExamineDeadMonster_LootsThenQuits()
    {
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();
        var defeated = CreateMonster("Defeated Goblin", 0);
        entrance.Monsters.Add(defeated);
        floor.Monsters.Add(defeated);
        floor.Monsters.Add(CreateMonster("Distant Goblin", 10));

        var session = StartCampaign(floor);
        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(defeated);

        _lootService.Setup(l => l.LootMonster(session, defeated))
            .Callback(() =>
            {
                defeated.IngredientsLooted = true;
                defeated.TreasureLooted = true;
                entrance.Monsters.Remove(defeated);
                floor.Monsters.Remove(defeated);
            });

        // First: Examine Monsters. After loot: Rest, Merchant, Equipment, Craft, Quit.
        QueueMenuChoices(1, 5);

        _service.Adventure();

        _lootService.Verify(l => l.LootMonster(session, defeated), Times.Once);
        Assert.IsFalse(entrance.Monsters.Contains(defeated));
        Assert.IsFalse(floor.Monsters.Contains(defeated));
        Assert.AreEqual(AdventureStatus.Quit, session.Status);
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once);
    }

    [TestMethod]
    public void Adventure_RestSuccessfully_HealsAndCheckpointsOnce()
    {
        var floor = CreateFloor(1);
        floor.Monsters.Add(CreateMonster("Distant Goblin", 10));
        var session = StartCampaign(floor);
        var player = session.Player;
        player.CurrentHealth = player.MaxHealth - 20;

        var saves = 0;
        var healthAtCheckpoint = -1;
        _playerDao.Setup(d => d.SavePlayerState(player))
            .Callback<Player>(p =>
            {
                saves++;
                if (saves == 1)
                    healthAtCheckpoint = p.CurrentHealth;
            });

        // First: Rest. After resting: Merchant, Equipment, Craft, Quit.
        QueueMenuChoices(1, 4);

        _service.Adventure();

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.MaxHealth, healthAtCheckpoint);
        Assert.AreEqual(2, saves, "Expected one rest checkpoint and one quit save.");
        Assert.AreEqual(AdventureStatus.Quit, session.Status);
    }

    [TestMethod]
    public void Adventure_ClearedFloor_AdvancesThenCanQuit()
    {
        var firstFloor = CreateFloor(1); // no living monsters
        var nextFloor = CreateFloor(2);
        nextFloor.Monsters.Add(CreateMonster("Next-floor Goblin", 10));

        var session = StartCampaign(firstFloor);
        var player = session.Player;
        var originalLevel = player.Level;
        var inventory = player.Inventory;

        _floorFactory.Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        // Floor 1 advances automatically. Floor 2 entrance: Quit is option 5.
        QueueMenuChoices(5);

        _service.Adventure();

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreSame(inventory, player.Inventory);
        Assert.AreEqual(AdventureStatus.Quit, session.Status);
        _floorFactory.Verify(f => f.CreateFloor(2, true, false), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
    }

    [TestMethod]
    public void Adventure_QuitConfirmed_SavesCampaignAndEndsSession()
    {
        var floor = CreateFloor(1);
        floor.Monsters.Add(CreateMonster("Distant Goblin", 10));
        var session = StartCampaign(floor);
        var player = session.Player;
        var originalInventory = player.Inventory;

        // Entrance: Rest, Merchant, Equipment, Craft, Quit.
        QueueMenuChoices(5);

        _service.Adventure();

        Assert.AreEqual(AdventureStatus.Quit, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        _input.Verify(i => i.ConfirmAction("Quit Campaign"), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
    }
}