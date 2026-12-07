using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging.Abstractions;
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
    private RoomNavigationService _navigationService = null!;
    private Mock<ILootService> _lootService = null!;
    private CombatHelper _combatHelper = null!;
    private MerchantHelper _merchantHelper = null!;
    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _itemHelper = null!;
    private CraftMenu _craftMenu = null!;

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
        _navigationService = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        _lootService = new Mock<ILootService>();

        var archetype = new Archetype
        {
            Id = 1,
            Name = "Warrior",
            HealthBase = 100,
            ArchetypeType = ArchetypeType.Martial,
            Skills = []
        };
        _createdPlayer = null;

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

        _random.Setup(r => r.Next(
                It.IsAny<int>(),
                It.IsAny<int>()))
            .Returns((int min, int _) => min);
        _random.Setup(r => r.NextDouble()).Returns(0.5);
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(new List<Item>());

        var playerHelper = new PlayerHelper(
            _input.Object, _output.Object,
            _playerDao.Object, _archetypeDao.Object, NullLogger<PlayerHelper>.Instance);

        var campaign = new CampaignService(playerHelper, NullLogger<CampaignService>.Instance);
        var progression = new FloorProgressionService(_floorFactory.Object, _lootService.Object, NullLogger<FloorProgressionService>.Instance);

        _service = CreateAdventureService(
            playerHelper,
            progression,
            _lootService.Object,
            campaign);

        _input.Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);
    }

    private AdventureService CreateAdventureService(
        PlayerHelper playerHelper,
        FloorProgressionService progressionService,
        ILootService lootService,
        CampaignService campaignService)
    {
        var recipeDao = Mock.Of<IRecipeDao>();
        var ingredientDao = Mock.Of<IIngredientDao>();

        _equipmentHelper = new EquipmentHelper(
            _input.Object,
            _output.Object, NullLogger<EquipmentHelper>.Instance);
        _consumableHelper = new CombatConsumableHelper(_input.Object,
            _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        _itemHelper = new CombatItemHelper(_equipmentHelper, _consumableHelper);

        _combatHelper = new CombatHelper(
            _input.Object,
            _output.Object,
            _itemHelper,
            new CombatRoundCoordinator(
                new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
            new CombatDisplayHelper(
                new CombatActionDisplayHelper(_output.Object),
                new CombatMenuDisplayHelper(_output.Object)),
            new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance),
            NullLogger<CombatHelper>.Instance);

        _merchantHelper = new MerchantHelper(
            _input.Object,
            _output.Object,
            _random.Object,
            recipeDao, NullLogger<MerchantHelper>.Instance);

        var recipeMenu = new RecipeMenu(
            ingredientDao,
            recipeDao,
            _input.Object,
            _output.Object);

        _craftMenu = new CraftMenu(
            _output.Object,
            _input.Object,
            recipeDao,
            Mock.Of<ICraftingService>(),
            recipeMenu);

        return new AdventureService(
            _output.Object,
            _input.Object,
            playerHelper,
            _mapManager.Object,
            _navigationService,
            _combatHelper,
            _merchantHelper,
            _equipmentHelper,
            _floorFactory.Object,
            progressionService,
            lootService,
            campaignService,
            _craftMenu);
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
        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false))
            .Returns(firstFloor);

        Assert.IsTrue(
            _service.SetUpCampaign(),
            "Campaign setup must succeed.");

        Assert.IsNotNull(_createdPlayer);

        var sessionField = typeof(AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(sessionField);

        var session =
            sessionField.GetValue(_service) as GameSession;

        Assert.IsNotNull(session);

        Assert.AreSame(_createdPlayer, session.Player);
        Assert.AreSame(firstFloor, session.CurrentFloor);

        Assert.AreSame(
            firstFloor.GetEntrance(),
            session.Player.CurrentRoom);

        Assert.IsTrue(session.IsCampaign);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        return session;
    }

    private void QueueMenuActions(params string[] actions)
    {
        var pending = new Queue<string>(actions);
        var displayedOptions = new Dictionary<string, int>();

        _output
            .Setup(o => o.WriteLine(
                It.IsAny<string>(),
                ConsoleColor.Yellow))
            .Callback<string, ConsoleColor>((message, _) =>
            {
                var separator = message.IndexOf(". ", StringComparison.Ordinal);

                if (separator <= 0)
                    return;

                if (!int.TryParse(message[..separator], out var index))
                    return;

                if (index == 1)
                    displayedOptions.Clear();

                displayedOptions[message[(separator + 2)..]] = index;
            });

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string prompt, int? maximum, bool _) =>
            {
                if (pending.Count == 0)
                {
                    throw new AssertFailedException(
                        $"Unexpected menu request: {prompt}");
                }

                var action = pending.Dequeue();

                Assert.IsTrue(
                    displayedOptions.TryGetValue(action, out var index),
                    $"Expected menu action '{action}' was unavailable. " +
                    $"Available options: {string.Join(", ", displayedOptions.Keys)}");

                if (maximum.HasValue)
                {
                    Assert.IsTrue(index <= maximum.Value);
                }

                displayedOptions.Clear();

                return index;
            });
    }

    private static Monster AddMonsterToFloor(
        Floor floor,
        Room room,
        string name,
        int health)
    {
        var monster = CreateMonster(name, health);

        monster.Room = room;

        room.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        return monster;
    }

    private static Monster AddDistantMonster(Floor floor)
    {
        var room = new Room(
            "Distant Chamber",
            "A chamber containing an undefeated monster.");

        floor.Rooms.Add(room);

        return AddMonsterToFloor(
            floor,
            room,
            "Distant Goblin",
            10);
    }

    private GameSession StartCampaignAtLevel(
        Floor floor,
        int level)
    {
        Assert.AreEqual(
            level,
            floor.Level,
            "The floor must be created at the requested level.");

        var session = StartCampaign(floor);

        session.Player.Level = level;

        return session;
    }

    private GameSession StartAdventureSession(Floor floor)
    {
        var campaignSession = StartCampaign(floor);

        var player = campaignSession.Player;

        player.Level = floor.Level;
        player.CurrentRoom = floor.GetEntrance();

        var adventureSession = new GameSession(
            player,
            floor,
            false);

        var field = typeof(AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(_service, adventureSession);

        _input
            .Setup(i => i.ConfirmAction("Quit Adventure"))
            .Returns(true);

        return adventureSession;
    }

    private static BossMonster AddDefeatedBoss(
        Floor floor,
        Room room,
        string name = "Defeated Boss")
    {
        var boss = new BossMonster
        {
            Name = name,
            Level = floor.Level,
            CurrentHealth = 0,
            MaxHealth = 100,
            ThreatLevel = ThreatLevel.Boss,
            Room = room
        };

        room.Monsters.Add(boss);
        floor.Monsters.Add(boss);

        return boss;
    }

    [TestMethod]
    public void Adventure_MoveNorthThenQuit_UpdatesCurrentRoom()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var north = new Room(
            "Northern Chamber",
            "A chamber to the north.");

        entrance.North = north;
        floor.Rooms.Add(north);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        Assert.IsFalse(session.IsFloorCleared);

        // Entrance:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Go North
        // 6. Quit Campaigning
        //
        // Northern Chamber:
        // 1. Quit Campaigning

        QueueMenuActions("Go North", "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(north, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreEqual(1, session.Player.Level);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(entrance),
            Times.Once);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(north),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);
    }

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
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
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

        QueueMenuActions("Examine Monsters", "Quit Campaigning");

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
            AdventureStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_RestSuccessfully_HealsAndCheckpointsOnce()
    {
        var floor = CreateFloor(1);
        AddDistantMonster(floor);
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
        QueueMenuActions("Rest", "Quit Campaigning");

        _service.Adventure();

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.MaxHealth, healthAtCheckpoint);
        Assert.AreEqual(2, saves, "Expected one rest checkpoint and one quit save.");
        Assert.AreEqual(AdventureStatus.Quit, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreEqual(1, player.Level);

        Assert.IsFalse(session.IsFloorCleared);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Exactly(2));

        _lootService.VerifyNoOtherCalls();
    }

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
            .Setup(f => f.CreateFloor(
                2,
                true,
                false))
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

        QueueMenuActions("Progress To Next Floor", "Quit Campaigning");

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
            AdventureStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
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

        // There was no outstanding physical treasure,
        // so advancement did not require confirmation.
        _input.Verify(
            i => i.ConfirmAction("Quit Campaign"),
            Times.Once);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Once);

        // Successful advancement includes a continue prompt.
        _input.Verify(
            i => i.ReadKey(),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_QuitConfirmed_SavesCampaignAndEndsSession()
    {
        var floor = CreateFloor(1);
        AddDistantMonster(floor);
        var session = StartCampaign(floor);
        var player = session.Player;
        var originalInventory = player.Inventory;

        // Entrance: Rest, Merchant, Equipment, Craft, Quit.
        QueueMenuActions("Quit Campaigning");

        _service.Adventure();

        Assert.AreEqual(AdventureStatus.Quit, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        _input.Verify(i => i.ConfirmAction("Quit Campaign"), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);

        Assert.AreEqual(1, player.Level);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }


    #region Manual Floor Clearance

    [TestMethod]
    public void Adventure_ClearedFloor_DoesNotAutomaticallyAdvance()
    {
        // Arrange
        var floor = CreateFloor(1);

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;
        var originalInventory = player.Inventory;

        Assert.IsTrue(session.IsFloorCleared);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_ClearedFloorAtEntrance_DisplaysAdvancementOption()
    {
        // Arrange
        var floor = CreateFloor(1);

        var session = StartCampaign(floor);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.EndsWith(". Progress To Next Floor")),
                ConsoleColor.Yellow),
            Times.Once);

        Assert.IsTrue(session.IsFloorCleared);
        Assert.AreSame(floor, session.CurrentFloor);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);
    }

    [TestMethod]
    public void Adventure_ClearedFloor_CanContinueExploring()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var north = new Room(
            "Northern Chamber",
            "An empty chamber.");

        entrance.North = north;
        north.South = entrance;

        floor.Rooms.Add(north);

        var session = StartCampaign(floor);

        QueueMenuActions(
            "Go North",
            "Go South",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, session.Player.CurrentRoom);

        Assert.AreEqual(1, session.Player.Level);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(north),
            Times.Once);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(entrance),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
    }

    [TestMethod]
    public void Adventure_ClearedFloor_AnnouncesClearanceOnlyOnce()
    {
        // Arrange
        var floor = CreateFloor(1);
        var entrance = floor.GetEntrance();

        var north = new Room(
            "Northern Chamber",
            "A cleared chamber.");

        entrance.North = north;
        north.South = entrance;

        floor.Rooms.Add(north);

        var session = StartCampaign(floor);

        QueueMenuActions(
            "Go North",
            "Go South",
            "Rest",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "Please return to the entrance when you're ready to move to the next level!",
                ConsoleColor.Cyan),
            Times.Once);

        Assert.AreSame(floor, session.CurrentFloor);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Exactly(2));
    }

    [TestMethod]
    public void Adventure_UnclearedFloor_DoesNotAnnounceClearance()
    {
        // Arrange
        var floor = CreateFloor(1);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        QueueMenuActions(
            "Rest",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Never);

        Assert.IsFalse(session.IsFloorCleared);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);
    }

    #endregion

    #region Successful Floor Advancement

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
            .Setup(f => f.CreateFloor(2, true, false))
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

        QueueMenuActions(
            "Go South",
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            session.Player.CurrentRoom);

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
            f => f.CreateFloor(2, true, false),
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
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        var savedLevels = new List<int>();

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Callback<Player>(p => { savedLevels.Add(p.Level); });

        QueueMenuActions(
            "Rest",
            "Progress To Next Floor",
            "Rest",
            "Quit Campaigning");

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
            f => f.CreateFloor(2, true, false),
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
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(secondFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Rest",
            "Quit Campaigning");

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
            f => f.CreateFloor(3, true, false),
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
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(floorTwo);

        _floorFactory
            .Setup(f => f.CreateFloor(3, true, false))
            .Returns(floorThree);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            "Quit Campaigning");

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

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false),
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
            .SetupSequence(f => f.CreateFloor(
                2,
                true,
                false))
            .Throws(new InvalidOperationException(
                "First generation attempt failed."))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreSame(originalInventory, player.Inventory);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false),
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
    }

    [TestMethod]
    public void Adventure_SuccessfulAdvancement_PreservesMerchantAndStarterPackFlags()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        firstFloor.HasMetMerchant = true;
        firstFloor.HasReceivedStarterPack = true;

        var nextFloor = CreateFloor(2);

        nextFloor.HasMetMerchant = false;
        nextFloor.HasReceivedStarterPack = false;

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.IsTrue(nextFloor.HasMetMerchant);
        Assert.IsTrue(nextFloor.HasReceivedStarterPack);

        Assert.IsTrue(firstFloor.HasMetMerchant);
        Assert.IsTrue(firstFloor.HasReceivedStarterPack);

        Assert.AreEqual(2, session.Player.Level);
    }

    #endregion

    #region Reward Collection and Confirmation

    [TestMethod]
    public void Adventure_NoPhysicalTreasure_AdvancesWithoutConfirmation()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            firstFloor,
            firstFloor.GetEntrance(),
            "Defeated Goblin",
            0);

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Once);

        _input.Verify(
            i => i.ConfirmAction("Quit Campaign"),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreEqual(2, session.Player.Level);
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
                "Leave the remaining treasure behind and advance to the next floor?"))
            .Returns(true);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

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

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                true),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _input.Verify(
            i => i.ConfirmAction(
                "Leave the remaining treasure behind and advance to the next floor?"),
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
                "Leave the remaining treasure behind and advance to the next floor?"))
            .Returns(true);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "\nUncollected treasures: 2",
                ConsoleColor.Yellow),
            Times.Once);

        foreach (var monster in new[]
                 {
                     firstMonster,
                     secondMonster,
                     thirdMonster
                 })
        {
            _lootService.Verify(
                l => l.LootMonster(session, monster, false),
                Times.Once);
        }

        _lootService.VerifyNoOtherCalls();

        Assert.AreSame(nextFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void Adventure_AlreadyLootedTreasure_DoesNotRequireConfirmation()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            firstFloor,
            firstFloor.GetEntrance(),
            "Previously Looted Goblin",
            0);

        // Deliberately retain the item reference to verify
        // that the completion flag is respected.
        monster.SetLoot(new Valuable
        {
            Name = "Previously Collected Ruby",
            Value = 25M
        });

        monster.TreasureLooted = true;

        var nextFloor = CreateFloor(2);

        AddDistantMonster(nextFloor);

        var session = StartCampaign(firstFloor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Once);

        _input.Verify(
            i => i.ConfirmAction("Quit Campaign"),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Uncollected treasures:")),
                ConsoleColor.Yellow),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        Assert.AreSame(nextFloor, session.CurrentFloor);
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

        _lootService
            .Setup(l => l.LootMonster(session, boss, false))
            .Callback(() =>
            {
                player.AddActionItem(
                    "You collected 150 gold from Defeated Boss!");

                player.AddActionItem(
                    "You collected a Fire Core!");

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;
            });

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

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

        _lootService.Verify(
            l => l.LootMonster(session, boss, false),
            Times.Once);
    }

    #endregion

    #region Campaign Completion

    [TestMethod]
    public void Adventure_CampaignFloor19_AdvancesTo20WithoutCompleting()
    {
        // Arrange
        var firstFloor = CreateFloor(19);
        var finalFloor = CreateFloor(20);

        AddDistantMonster(finalFloor);

        var session = StartCampaignAtLevel(firstFloor, 19);

        _floorFactory
            .Setup(f => f.CreateFloor(20, true, false))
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
            f => f.CreateFloor(20, true, false),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false),
            Times.Never);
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
            f => f.CreateFloor(21, true, false),
            Times.Never);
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
            f => f.CreateFloor(21, true, false),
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
            f => f.CreateFloor(21, true, false),
            Times.Never);

        _output.Verify(
            o => o.WriteLine(
                "You collected 500 gold from Final Boss!",
                ConsoleColor.Magenta),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);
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
            f => f.CreateFloor(21, true, false),
            Times.Never);

        _input.Verify(i => i.ReadKey(), Times.Once);
    }

    #endregion

    #region Adventure Mode Progression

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

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(mapChoice);

        _floorFactory
            .Setup(f => f.CreateFloor(
                2,
                false,
                generateRandomMap))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert
        Assert.IsFalse(session.IsCampaign);

        Assert.AreEqual(2, session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                2,
                false,
                generateRandomMap),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                2,
                false,
                !generateRandomMap),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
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

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(1);

        _floorFactory
            .Setup(f => f.CreateFloor(
                startingLevel + 1,
                false,
                false))
            .Returns(nextFloor);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            startingLevel + 1,
            session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(
                startingLevel + 1,
                false,
                false),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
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
                "Leave the remaining treasure behind and advance to the next floor?"))
            .Returns(false);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                It.IsAny<bool>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    #endregion

    #region Monster Examination

    [TestMethod]
    public void Adventure_ExamineCancelled_DoesNotLootMonster()
    {
        // Arrange
        var floor = CreateFloor(1);

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var treasure = new Valuable
        {
            Name = "Ruby",
            Value = 25M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        QueueMenuActions(
            "Examine Monsters",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(treasure, monster.Treasure);

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));

        _lootService.VerifyNoOtherCalls();

        _output.Verify(
            o => o.WriteLine(
                "\nNo monster selected.",
                ConsoleColor.Red),
            Times.Once);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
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
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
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
            "Quit Campaigning");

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
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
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
            "Quit Campaigning");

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
            AdventureStatus.Quit,
            session.Status);
    }

    #endregion

    #region Session Resets and Persistence

    [TestMethod]
    public void Adventure_NewSession_ResetsRestAndFloorNotice()
    {
        // Arrange
        var firstFloor = CreateFloor(1);

        var firstSession = StartCampaign(firstFloor);

        QueueMenuActions(
            "Rest",
            "Quit Campaigning");

        _service.Adventure();

        Assert.AreEqual(
            AdventureStatus.Quit,
            firstSession.Status);

        var secondFloor = CreateFloor(1);

        var secondSession = StartCampaign(secondFloor);

        QueueMenuActions(
            "Rest",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreNotSame(firstSession, secondSession);

        Assert.AreEqual(
            AdventureStatus.Quit,
            secondSession.Status);

        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Exactly(2));

        _output.Verify(
            o => o.WriteLine(
                "You wake up feeling refreshed and ready to take on the world!",
                ConsoleColor.Green),
            Times.Exactly(2));

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Exactly(4));
    }

    [TestMethod]
    public void Adventure_QuitCancelled_CanContinuePlaying()
    {
        // Arrange
        var floor = CreateFloor(1);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        _input
            .SetupSequence(i => i.ConfirmAction("Quit Campaign"))
            .Returns(false)
            .Returns(true);

        QueueMenuActions(
            "Quit Campaigning",
            "Rest",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ConfirmAction("Quit Campaign"),
            Times.Exactly(2));

        // One rest checkpoint and one confirmed quit.
        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);
    }

    [TestMethod]
    public void Adventure_TemporaryAdventureRestAndQuit_DoesNotSavePlayer()
    {
        // Arrange
        var floor = CreateFloor(1);

        AddDistantMonster(floor);

        var session = StartAdventureSession(floor);

        session.Player.CurrentHealth -= 20;

        QueueMenuActions(
            "Rest",
            "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            session.Player.MaxHealth,
            session.Player.CurrentHealth);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.IsFalse(session.IsCampaign);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                It.IsAny<bool>()),
            Times.Never);
    }

    #endregion
}