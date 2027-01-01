using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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
    private CraftingHelper _craftingHelper = null!;

    private AdventureService _service = null!;
    private Player? _createdPlayer;

    private const string QuitCampaignPrompt = "ending the campaign and saving your character's progress";
    private const string QuitAdventurePrompt = "ending the adventure and discarding this session's progress";

    private const string ReturnToMainMenu = "Return to Main Menu";

    private const string AdvanceFloorPrompt = "advancing to the next floor";
    private const string CompleteCampaignPrompt = "completing the campaign";

    private const string AdvanceWithTreasurePrompt = "leaving the remaining treasure behind and advancing to the next floor";
    private const string CompleteWithTreasurePrompt = "leaving the remaining treasure behind and completing the campaign";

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

        _floorMapChoices.Clear();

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

        _input.Setup(i => i.ConfirmAction(QuitCampaignPrompt)).Returns(true);
        _input.Setup(i => i.ConfirmAction(QuitAdventurePrompt)).Returns(true);

        _input.Setup(i => i.ConfirmAction(AdvanceFloorPrompt)).Returns(true);
        _input.Setup(i => i.ConfirmAction(CompleteCampaignPrompt)).Returns(true);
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

        _craftingHelper = new CraftingHelper(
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
            _craftingHelper,
            _scalingService.Object,
            NullLogger<AdventureService>.Instance);
    }

    private Floor CreateFloor(int level)
    {
        var merchant = new Merchant(_itemFactory.Object)
        {
            HasMetMerchant = true
        };
        var floor = new Floor(_random.Object, merchant)
        {
            Level = level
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
            ExplorationStatus.Running,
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
    var selectingFloorMap = false;

    // Detect the next-floor map selection menu.
    _output.Setup(o => o.WriteLine("\n=== Next Floor Map ===", ConsoleColor.Cyan))
        .Callback(() =>
        {
            selectingFloorMap = true;
            displayedOptions.Clear();
        });

    // Capture numbered adventure and combat menu options.
    _output.Setup(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Yellow))
        .Callback<string, ConsoleColor>((message, _) =>
        {
            if (selectingFloorMap)
                return;

            var separator = message.IndexOf(". ", StringComparison.Ordinal);

            if (separator <= 0)
                return;

            if (!int.TryParse(message[..separator], out var index))
                return;

            if (index < 0)
                return;

            if (index == 1)
                displayedOptions.Clear();

            displayedOptions[message[(separator + 2)..]] = index;
        });

    _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
        .Returns((int maximum, bool allowBack) =>
        {
            // Floor map selection uses its own independent input queue.
            if (selectingFloorMap)
            {
                Assert.AreEqual(2, maximum, "Expected two map options.");
                Assert.IsTrue(allowBack, "Map selection must allow cancellation.");

                if (_floorMapChoices.Count == 0)
                {
                    throw new AssertFailedException(
                        "Unexpected next-floor map selection request.");
                }

                var mapChoice = _floorMapChoices.Dequeue();

                Assert.IsTrue(mapChoice >= 0 && mapChoice <= maximum);

                selectingFloorMap = false;
                displayedOptions.Clear();

                return mapChoice;
            }

            // Normal adventure or combat menu selection.
            if (pending.Count == 0)
            {
                throw new AssertFailedException(
                    $"Unexpected menu request. Maximum: {maximum}, Allow back: {allowBack}. " +
                    $"Displayed options: {string.Join(", ", displayedOptions.Keys)}");
            }

            var action = pending.Peek();

            Assert.IsTrue(
                displayedOptions.TryGetValue(action, out var index),
                $"Expected menu action '{action}' was unavailable. " +
                $"Available options: {string.Join(", ", displayedOptions.Keys)}");

            Assert.IsTrue(index >= (allowBack ? 0 : 1));
            Assert.IsTrue(index <= maximum);

            pending.Dequeue();
            displayedOptions.Clear();

            return index;
        });
}

    private readonly Queue<int> _floorMapChoices = new();

    private void QueueFloorMapChoices(params int[] choices)
    {
        foreach (var choice in choices)
        {
            Assert.IsTrue(choice is >= 0 and <= 2, $"Invalid map choice: {choice}");

            _floorMapChoices.Enqueue(choice);
        }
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

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(1);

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
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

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
        QueueMenuActions(ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once);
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
            ReturnToMainMenu);

        _service.Adventure();

        Assert.AreEqual(
            ExplorationStatus.Quit,
            firstSession.Status);

        var secondFloor = CreateFloor(1);

        var secondSession = StartCampaign(secondFloor);

        QueueMenuActions(
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreNotSame(firstSession, secondSession);

        Assert.AreEqual(
            ExplorationStatus.Quit,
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
        var player = session.Player;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        player.CurrentHealth -= 10;

        var confirmationCount = 0;

        _input.Setup(i => i.ConfirmAction(QuitCampaignPrompt))
            .Returns(() =>
            {
                confirmationCount++;

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreSame(originalRoom, player.CurrentRoom);
                Assert.AreSame(originalInventory, player.Inventory);

                switch (confirmationCount)
                {
                    case 1:
                        // Cancelling the initial exit must not save anything.
                        _playerDao.Verify(
                            d => d.SavePlayerState(It.IsAny<Player>()),
                            Times.Never());

                        return false;

                    case 2:
                        // Only the intervening rest checkpoint has been saved.
                        _playerDao.Verify(
                            d => d.SavePlayerState(player),
                            Times.Once());

                        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

                        return true;

                    default:
                        throw new AssertFailedException("Unexpected additional exit confirmation.");
                }
            });

        QueueMenuActions(
            ReturnToMainMenu,
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(2, confirmationCount);

        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Never());

        _output.Verify(o => o.WriteLine(
            "Exit cancelled. You may continue exploring.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nThanks for playing!\n",
            ConsoleColor.Yellow), Times.Once());

        // One rest checkpoint and one confirmed exit.
        _playerDao.Verify(d => d.SavePlayerState(player), Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_TemporaryAdventureQuitCancelled_CanContinueWithoutSaving()
    {
        // Arrange
        var floor = CreateFloor(1);
        AddDistantMonster(floor);

        var session = StartAdventureSession(floor);
        var player = session.Player;

        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        player.CurrentHealth -= 20;
        player.Inventory.Gold += 75m;

        var expectedGold = player.Inventory.Gold;
        var confirmationCount = 0;

        _input.Setup(i => i.ConfirmAction(QuitAdventurePrompt))
            .Returns(() =>
            {
                confirmationCount++;

                Assert.IsFalse(session.IsCampaign);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreSame(originalRoom, player.CurrentRoom);
                Assert.AreSame(originalInventory, player.Inventory);
                Assert.AreEqual(expectedGold, player.Inventory.Gold);

                _playerDao.Verify(
                    d => d.SavePlayerState(It.IsAny<Player>()),
                    Times.Never());

                return confirmationCount switch
                {
                    1 => false,
                    2 => true,
                    _ => throw new AssertFailedException("Unexpected additional exit confirmation.")
                };
            });

        QueueMenuActions(
            ReturnToMainMenu,
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.IsFalse(session.IsCampaign);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(expectedGold, player.Inventory.Gold);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(2, confirmationCount);

        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Never());

        _output.Verify(o => o.WriteLine(
            "Exit cancelled. You may continue exploring.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nThanks for playing!\n",
            ConsoleColor.Yellow), Times.Once());

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Adventure_ReturnToMainMenu_UsesSessionSpecificConfirmation(bool isCampaign)
    {
        // Arrange
        var floor = CreateFloor(1);
        AddDistantMonster(floor);

        var session = isCampaign
            ? StartCampaign(floor)
            : StartAdventureSession(floor);

        var expectedPrompt = isCampaign
            ? QuitCampaignPrompt
            : QuitAdventurePrompt;

        var unexpectedPrompt = isCampaign
            ? QuitAdventurePrompt
            : QuitCampaignPrompt;

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreEqual(isCampaign, session.IsCampaign);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        _output.Verify(o => o.WriteLine(
                "0. Return to Main Menu", ConsoleColor.Yellow),
            Times.Exactly(isCampaign ? 1 : 2));

        _input.Verify(i => i.ConfirmAction(expectedPrompt), Times.Once());
        _input.Verify(i => i.ConfirmAction(unexpectedPrompt), Times.Never());
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            isCampaign ? Times.Once() : Times.Never());

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            isCampaign ? Times.Once() : Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Adventure_ReturnToMainMenuCancelled_PreservesRestAndRoomState(bool isCampaign)
    {
        // Arrange
        var floor = CreateFloor(1);
        AddDistantMonster(floor);

        var session = isCampaign
            ? StartCampaign(floor)
            : StartAdventureSession(floor);

        var player = session.Player;
        var entrance = floor.GetEntrance();

        player.CurrentHealth -= 20;

        var prompt = isCampaign
            ? QuitCampaignPrompt
            : QuitAdventurePrompt;

        _input.SetupSequence(i => i.ConfirmAction(prompt))
            .Returns(false)
            .Returns(true)
            .Throws(new AssertFailedException("Unexpected additional exit confirmation."));

        QueueMenuActions(
            "Rest",
            ReturnToMainMenu,
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

        // Rest must not become available again after cancelling an exit.
        _output.Verify(o => o.WriteLine(
            "1. Rest", ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You wake up feeling refreshed and ready to take on the world!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            "Exit cancelled. You may continue exploring.",
            ConsoleColor.Yellow), Times.Once());

        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Once());

        _input.Verify(i => i.ConfirmAction(prompt), Times.Exactly(2));

        // Campaign: rest checkpoint and confirmed exit.
        // Adventure: neither action persists the character.
        _playerDao.Verify(
            d => d.SavePlayerState(player),
            isCampaign ? Times.Exactly(2) : Times.Never());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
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
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            session.Player.MaxHealth,
            session.Player.CurrentHealth);

        Assert.AreEqual(
            ExplorationStatus.Quit,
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

        QueueMenuActions(ReturnToMainMenu);

        // Act: leave the campaign.
        _service.Adventure();

        // Assert: campaign progress is saved.
        Assert.AreEqual(ExplorationStatus.Quit, campaignSession.Status);
        Assert.IsTrue(campaignSession.IsCampaign);

        _playerDao.Verify(d => d.SavePlayerState(campaignPlayer), Times.Once);

        // Arrange: start an Adventure session.
        var adventureFloor = CreateFloor(1);
        AddDistantMonster(adventureFloor);

        var adventureSession = StartAdventureSession(adventureFloor);
        var adventurePlayer = adventureSession.Player;

        adventurePlayer.CurrentHealth -= 20;

        QueueMenuActions("Rest", ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert: Adventure uses a different session and does not save.
        Assert.AreNotSame(campaignSession, adventureSession);
        Assert.AreNotSame(campaignPlayer, adventurePlayer);

        Assert.IsTrue(campaignSession.IsCampaign);
        Assert.IsFalse(adventureSession.IsCampaign);

        Assert.AreEqual(ExplorationStatus.Quit, campaignSession.Status);
        Assert.AreEqual(ExplorationStatus.Quit, adventureSession.Status);

        Assert.AreEqual(adventurePlayer.MaxHealth, adventurePlayer.CurrentHealth);

        Assert.AreSame(campaignFloor, campaignSession.CurrentFloor);
        Assert.AreSame(adventureFloor, adventureSession.CurrentFloor);
        Assert.AreSame(adventureFloor.GetEntrance(), adventurePlayer.CurrentRoom);

        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once);
        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Once);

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

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert: Adventure progress is not saved.
        Assert.AreEqual(ExplorationStatus.Quit, adventureSession.Status);
        Assert.IsFalse(adventureSession.IsCampaign);

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);

        // Arrange: start a new Campaign.
        var campaignFloor = CreateFloor(1);
        AddDistantMonster(campaignFloor);

        var campaignSession = StartCampaign(campaignFloor);
        var campaignPlayer = campaignSession.Player;

        campaignPlayer.CurrentHealth -= 20;

        QueueMenuActions("Rest", ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreNotSame(adventureSession, campaignSession);
        Assert.AreNotSame(adventurePlayer, campaignPlayer);

        Assert.IsFalse(adventureSession.IsCampaign);
        Assert.IsTrue(campaignSession.IsCampaign);

        Assert.AreEqual(ExplorationStatus.Quit, adventureSession.Status);
        Assert.AreEqual(ExplorationStatus.Quit, campaignSession.Status);

        Assert.AreEqual(campaignPlayer.MaxHealth, campaignPlayer.CurrentHealth);
        Assert.AreSame(campaignFloor, campaignSession.CurrentFloor);
        Assert.AreSame(campaignFloor.GetEntrance(), campaignPlayer.CurrentRoom);

        _input.Verify(i => i.ConfirmAction(QuitAdventurePrompt), Times.Once);
        _input.Verify(i => i.ConfirmAction(QuitCampaignPrompt), Times.Once);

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