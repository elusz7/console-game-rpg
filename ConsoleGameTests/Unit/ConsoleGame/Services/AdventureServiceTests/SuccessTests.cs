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
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

[TestClass]
public partial class AdventureServiceSuccessTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<IFloorFactory> _floorFactory = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IMapManager> _mapManager = null!;
    private Mock<IMonsterScalingProfileService> _scalingService = null!;
    private readonly MonsterScalingProfile _initialProfile = new(10, 50);
    private readonly MonsterScalingProfile _nextFloorProfile = new(15, 65);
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
        _scalingService = new Mock<IMonsterScalingProfileService>();
        _scalingService.Setup(s => s.CreateProfile(It.IsAny<Player>())).Returns(_initialProfile);
        _scalingService.Setup(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()))
            .Returns(_nextFloorProfile);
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

        _input.Setup(i => i.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns("Test Hero");

        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of Test Hero",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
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
        var progression = new FloorProgressionService(_floorFactory.Object, _lootService.Object,
            NullLogger<FloorProgressionService>.Instance, _scalingService.Object);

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
                new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
                NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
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
            _craftMenu,
            _scalingService.Object,
            NullLogger<AdventureService>.Instance);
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
            .Setup(f => f.CreateFloor(1, true, false, _initialProfile))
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

        _scalingService.Verify(s => s.CreateProfile(It.Is<Player>(p => ReferenceEquals(p, session.Player))),
            Times.Once());

        return session;
    }

    private void AssertNoProjectedScalingCalls() =>
        _scalingService.Verify(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

    private void AssertProjectedScalingCalls(Player player, int targetLevel, Times times) =>
        _scalingService.Verify(s => s.CreateProfileAtLevel(player, targetLevel), times);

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
        var player = new Player(_random.Object)
        {
            Id = 42,
            Name = "Test Adventurer",
            ArchetypeId = 1,
            Archetype = new Archetype
            {
                Id = 1,
                Name = "Warrior",
                HealthBase = 100,
                ArchetypeType = ArchetypeType.Martial,
                Skills = []
            }
        };

        player.Initialize();
        player.Level = floor.Level;
        player.Inventory.Id = 2;

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([player]);
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(player);

        _input.Setup(i => i.ReadMenuKey(2)).Returns(1);
        _input.Setup(i => i.ConfirmAction("Quit Adventure")).Returns(true);

        _floorFactory.Setup(f => f.CreateFloor(player.Level, false, false, _initialProfile))
            .Returns(floor);

        Assert.IsTrue(_service.SetUpAdventure());

        var field = typeof(AdventureService).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field);

        var session = field.GetValue(_service) as GameSession;
        Assert.IsNotNull(session);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        Assert.IsFalse(session.IsCampaign);
        Assert.AreEqual(AdventureStatus.Running, session.Status);

        // Runtime initialization.
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);

        // Verify character loading and floor generation.
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(player.Id), Times.AtLeastOnce);
        _scalingService.Verify(s => s.CreateProfile(player), Times.Once);
        _floorFactory.Verify(f => f.CreateFloor(player.Level, false, false, _initialProfile), Times.AtLeastOnce);

        return session;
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
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        AssertNoProjectedScalingCalls();
    }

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

        AssertNoProjectedScalingCalls();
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
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        AssertNoProjectedScalingCalls();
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
            f => f.CreateFloor(It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_CampaignThenAdventure_UsesCorrectPersistenceBehavior()
    {
        // Arrange: start a campaign.
        var campaignFloor = CreateFloor(1);
        AddDistantMonster(campaignFloor);

        var campaignSession = StartCampaign(campaignFloor);
        var campaignPlayer = campaignSession.Player;

        QueueMenuActions("Quit Campaigning");

        // Act: leave the campaign.
        _service.Adventure();

        // Assert: campaign progress is saved.
        Assert.AreEqual(AdventureStatus.Quit, campaignSession.Status);
        Assert.IsTrue(campaignSession.IsCampaign);

        _playerDao.Verify(d => d.SavePlayerState(campaignPlayer), Times.Once);

        // Arrange: start an Adventure session.
        var adventureFloor = CreateFloor(1);
        AddDistantMonster(adventureFloor);

        var adventureSession = StartAdventureSession(adventureFloor);
        var adventurePlayer = adventureSession.Player;

        adventurePlayer.CurrentHealth -= 20;

        QueueMenuActions("Rest", "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert: Adventure uses a different session and does not save.
        Assert.AreNotSame(campaignSession, adventureSession);
        Assert.AreNotSame(campaignPlayer, adventurePlayer);

        Assert.IsTrue(campaignSession.IsCampaign);
        Assert.IsFalse(adventureSession.IsCampaign);

        Assert.AreEqual(AdventureStatus.Quit, campaignSession.Status);
        Assert.AreEqual(AdventureStatus.Quit, adventureSession.Status);

        Assert.AreEqual(adventurePlayer.MaxHealth, adventurePlayer.CurrentHealth);

        Assert.AreSame(campaignFloor, campaignSession.CurrentFloor);
        Assert.AreSame(adventureFloor, adventureSession.CurrentFloor);
        Assert.AreSame(adventureFloor.GetEntrance(), adventurePlayer.CurrentRoom);

        _input.Verify(i => i.ConfirmAction("Quit Campaign"), Times.Once);
        _input.Verify(i => i.ConfirmAction("Quit Adventure"), Times.Once);

        // Only the earlier Campaign session should have been saved.
        _playerDao.Verify(d => d.SavePlayerState(campaignPlayer), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(adventurePlayer), Times.Never);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Once);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);

        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once);
        _floorFactory.Verify(f => f.CreateFloor(1, false, false, _initialProfile), Times.Once);

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_AdventureThenCampaign_RestoresCampaignPersistenceBehavior()
    {
        // Arrange: start an Adventure.
        var adventureFloor = CreateFloor(1);
        AddDistantMonster(adventureFloor);

        var adventureSession = StartAdventureSession(adventureFloor);
        var adventurePlayer = adventureSession.Player;

        QueueMenuActions("Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert: Adventure progress is not saved.
        Assert.AreEqual(AdventureStatus.Quit, adventureSession.Status);
        Assert.IsFalse(adventureSession.IsCampaign);

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);

        // Arrange: start a new Campaign.
        var campaignFloor = CreateFloor(1);
        AddDistantMonster(campaignFloor);

        var campaignSession = StartCampaign(campaignFloor);
        var campaignPlayer = campaignSession.Player;

        campaignPlayer.CurrentHealth -= 20;

        QueueMenuActions("Rest", "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreNotSame(adventureSession, campaignSession);
        Assert.AreNotSame(adventurePlayer, campaignPlayer);

        Assert.IsFalse(adventureSession.IsCampaign);
        Assert.IsTrue(campaignSession.IsCampaign);

        Assert.AreEqual(AdventureStatus.Quit, adventureSession.Status);
        Assert.AreEqual(AdventureStatus.Quit, campaignSession.Status);

        Assert.AreEqual(campaignPlayer.MaxHealth, campaignPlayer.CurrentHealth);
        Assert.AreSame(campaignFloor, campaignSession.CurrentFloor);
        Assert.AreSame(campaignFloor.GetEntrance(), campaignPlayer.CurrentRoom);

        _input.Verify(i => i.ConfirmAction("Quit Adventure"), Times.Once);
        _input.Verify(i => i.ConfirmAction("Quit Campaign"), Times.Once);

        _playerDao.Verify(d => d.AddPlayer(campaignPlayer), Times.Once);

        // Campaign rest checkpoint and confirmed quit.
        _playerDao.Verify(d => d.SavePlayerState(campaignPlayer), Times.Exactly(2));
        _playerDao.Verify(d => d.SavePlayerState(adventurePlayer), Times.Never);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Exactly(2));

        _floorFactory.Verify(f => f.CreateFloor(1, false, false, _initialProfile), Times.Once);
        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once);

        AssertNoProjectedScalingCalls();
    }
}