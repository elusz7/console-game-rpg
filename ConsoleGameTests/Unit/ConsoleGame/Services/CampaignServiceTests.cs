using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class CampaignServiceTests
{
    private readonly Mock<IPlayerDao> _playerDao = new();
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _random = new();
    private PlayerHelper _playerHelper = null!;
    private CampaignService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        // SavePlayer is not virtual; use the real helper with a mocked DAO.
        _playerHelper = new PlayerHelper(new Mock<IInputManager>().Object, new Mock<IOutputManager>().Object, _playerDao.Object, new Mock<IArchetypeDao>().Object, NullLogger<PlayerHelper>.Instance);
        _service = new CampaignService(_playerHelper, NullLogger<CampaignService>.Instance);
    }

    private GameSession CreateSession(bool campaign = true, ExplorationStatus status = ExplorationStatus.Running)
    {
        var player = new Player
        {
            Name = "Campaign Test Hero",
            Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        player.Initialize();
        player.Id = 17;
        player.Level = 5;
        player.Inventory.Gold = 100.75m;
        player.Inventory.AddItem(new Valuable { Id = 21, Name = "Ruby", RequiredLevel = 1, Weight = 1m, Value = 12m });
        player.AddRune(new WeaponRune { Id = 31, Name = "Fire Rune", RuneType = "WeaponRune", Element = ElementType.Fire, Rarity = RarityLevel.Common, Power = 2, Duration = 3 }, 1);
        player.AddIngredient(new Ingredient { Id = 41, Name = "Fire Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common }, 2);

        var merchant = new Merchant(_itemFactory.Object)
        {
            HasMetMerchant = true,
            HasReceivedStarterPack = true
        };
        var floor = new Floor(_random.Object, merchant)
        {
            Level = 5,
            Rooms = [new Room("Entrance", "Test entrance")]
        };
        player.CurrentRoom = floor.GetEntrance();

        var session = new GameSession(player, floor, campaign);
        if (status != ExplorationStatus.Running) session.End(status);
        return session;
    }

    // Check the session and its authoritative in-memory objects, not DAO implementation details.
    private static Action CaptureState(GameSession session)
    {
        var player = session.Player;
        var floor = session.CurrentFloor;
        var room = player.CurrentRoom;
        var inventory = player.Inventory;
        var archetype = player.Archetype;
        var status = session.Status;
        var campaign = session.IsCampaign;
        var id = player.Id;
        var name = player.Name;
        var level = player.Level;
        var health = player.CurrentHealth;
        var maxHealth = player.MaxHealth;
        var gold = inventory.Gold;
        var capacity = inventory.Capacity;
        var items = inventory.Items;
        var runes = inventory.Runes;
        var ingredients = inventory.Ingredients;
        var itemContents = items.ToArray();
        var runeContents = runes.ToArray();
        var ingredientContents = ingredients.ToArray();
        var runeQuantities = runes.Select(r => r.Quantity).ToArray();
        var ingredientQuantities = ingredients.Select(i => i.Quantity).ToArray();
        var hasMetMerchant = floor.Merchant.HasMetMerchant;
        var hasReceivedStarterPack = floor.Merchant.HasReceivedStarterPack;

        return () =>
        {
            Assert.AreSame(player, session.Player);
            Assert.AreSame(floor, session.CurrentFloor);
            Assert.AreSame(room, player.CurrentRoom);
            Assert.AreSame(inventory, player.Inventory);
            Assert.AreSame(archetype, player.Archetype);
            Assert.AreEqual(status, session.Status);
            Assert.AreEqual(campaign, session.IsCampaign);
            Assert.AreEqual(id, player.Id);
            Assert.AreEqual(name, player.Name);
            Assert.AreEqual(level, player.Level);
            Assert.AreEqual(health, player.CurrentHealth);
            Assert.AreEqual(maxHealth, player.MaxHealth);
            Assert.AreEqual(gold, inventory.Gold);
            Assert.AreEqual(capacity, inventory.Capacity);
            Assert.AreSame(items, inventory.Items);
            Assert.AreSame(runes, inventory.Runes);
            Assert.AreSame(ingredients, inventory.Ingredients);
            CollectionAssert.AreEqual(itemContents, inventory.Items.ToArray());
            CollectionAssert.AreEqual(runeContents, inventory.Runes.ToArray());
            CollectionAssert.AreEqual(ingredientContents, inventory.Ingredients.ToArray());
            CollectionAssert.AreEqual(runeQuantities, inventory.Runes.Select(r => r.Quantity).ToArray());
            CollectionAssert.AreEqual(ingredientQuantities, inventory.Ingredients.Select(i => i.Quantity).ToArray());
            Assert.AreEqual(hasMetMerchant, floor.Merchant.HasMetMerchant);
            Assert.AreEqual(hasReceivedStarterPack, floor.Merchant.HasReceivedStarterPack);
        };
    }

    private void VerifySave(GameSession session, int expectedCount)
    {
        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, session.Player))), Times.Exactly(expectedCount));
        _playerDao.VerifyNoOtherCalls();
    }

    private void Execute(GameSession session, bool checkpoint)
    {
        if (checkpoint) _service.Checkpoint(session);
        else _service.SaveIfCampaign(session);
    }

    [TestMethod]
    public void Constructor_NullPlayerHelper_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(null!, NullLogger<CampaignService>.Instance));
        Assert.AreEqual("playerHelper", error.ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(_playerHelper, null!));
        Assert.AreEqual("logger", error.ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveIfCampaign_NullSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => _service.SaveIfCampaign(null!));
        Assert.AreEqual("session", error.ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Checkpoint_NullSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => _service.Checkpoint(null!));
        Assert.AreEqual("session", error.ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Running, 0)]
    [DataRow(false, ExplorationStatus.Quit, 0)]
    [DataRow(false, ExplorationStatus.PlayerDead, 0)]
    [DataRow(false, ExplorationStatus.Completed, 0)]
    [DataRow(true, ExplorationStatus.Running, 0)]
    [DataRow(true, ExplorationStatus.Quit, 1)]
    [DataRow(true, ExplorationStatus.PlayerDead, 1)]
    [DataRow(true, ExplorationStatus.Completed, 1)]
    public void SaveIfCampaign_SessionModeAndStatus_SavesOnlyTerminalCampaigns(bool campaign, ExplorationStatus status, int expectedCount)
    {
        var session = CreateSession(campaign, status);
        var assertUnchanged = CaptureState(session);

        _service.SaveIfCampaign(session);

        VerifySave(session, expectedCount);
        assertUnchanged();
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Running, 0)]
    [DataRow(false, ExplorationStatus.Quit, 0)]
    [DataRow(false, ExplorationStatus.PlayerDead, 0)]
    [DataRow(false, ExplorationStatus.Completed, 0)]
    [DataRow(true, ExplorationStatus.Running, 1)]
    [DataRow(true, ExplorationStatus.Quit, 0)]
    [DataRow(true, ExplorationStatus.PlayerDead, 0)]
    [DataRow(true, ExplorationStatus.Completed, 0)]
    public void Checkpoint_SessionModeAndStatus_SavesOnlyActiveCampaigns(bool campaign, ExplorationStatus status, int expectedCount)
    {
        var session = CreateSession(campaign, status);
        var assertUnchanged = CaptureState(session);

        _service.Checkpoint(session);

        VerifySave(session, expectedCount);
        assertUnchanged();
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Quit)]
    [DataRow(false, ExplorationStatus.PlayerDead)]
    [DataRow(false, ExplorationStatus.Completed)]
    [DataRow(true, ExplorationStatus.Running)]
    public void PersistenceFailure_PropagatesOriginalExceptionWithoutRetryOrStateChange(bool checkpoint, ExplorationStatus status)
    {
        var session = CreateSession(true, status);
        var assertUnchanged = CaptureState(session);
        var error = new InvalidOperationException("Simulated persistence failure.");
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Throws(error);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => Execute(session, checkpoint));

        Assert.AreSame(error, actual);
        VerifySave(session, 1);
        assertUnchanged();
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Quit)]
    [DataRow(false, ExplorationStatus.PlayerDead)]
    [DataRow(false, ExplorationStatus.Completed)]
    [DataRow(true, ExplorationStatus.Running)]
    public void PersistenceFailureThenExplicitRetry_SavesSamePlayerAndPreservesSession(bool checkpoint, ExplorationStatus status)
    {
        var session = CreateSession(true, status);
        var assertUnchanged = CaptureState(session);
        var error = new InvalidOperationException("Transient persistence failure.");
        var attempts = 0;
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() =>
        {
            if (++attempts == 1) throw error;
        });

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => Execute(session, checkpoint)));
        VerifySave(session, 1);
        assertUnchanged();

        Execute(session, checkpoint);

        VerifySave(session, 2);
        Assert.AreEqual(2, attempts);
        assertUnchanged();
    }

    [TestMethod]
    public void SaveIfCampaign_DefeatedPlayer_PersistsActualZeroHealthPlayer()
    {
        var session = CreateSession(true, ExplorationStatus.PlayerDead);
        session.Player.CurrentHealth = 0;
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() =>
        {
            Assert.AreEqual(0, session.Player.CurrentHealth);
            Assert.AreEqual(ExplorationStatus.PlayerDead, session.Status);
        });

        _service.SaveIfCampaign(session);

        VerifySave(session, 1);
        Assert.AreEqual(0, session.Player.CurrentHealth);
    }

    [TestMethod]
    public void Checkpoint_RepeatedCalls_PersistLatestPlayerStateEachTime()
    {
        var session = CreateSession();
        var saved = new List<(int Level, decimal Gold)>();
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback((Player p) => saved.Add((p.Level, p.Inventory.Gold)));

        _service.Checkpoint(session);
        session.Player.Level = 6;
        session.Player.Inventory.Gold = 250.50m;
        _service.Checkpoint(session);

        VerifySave(session, 2);
        CollectionAssert.AreEqual(new[] { (5, 100.75m), (6, 250.50m) }, saved.ToArray());
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void CampaignLifecycle_CheckpointThenEnd_SavesOnlyAtAppropriateStages(ExplorationStatus status)
    {
        var session = CreateSession();
        var savedStatuses = new List<ExplorationStatus>();
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() => savedStatuses.Add(session.Status));

        _service.SaveIfCampaign(session); // Running: skip terminal save.
        _service.Checkpoint(session); // Running: save.
        session.End(status);
        _service.Checkpoint(session); // Terminal: skip checkpoint.
        _service.SaveIfCampaign(session); // Terminal: save.

        VerifySave(session, 2);
        CollectionAssert.AreEqual(new[] { ExplorationStatus.Running, status }, savedStatuses.ToArray());
        Assert.AreEqual(status, session.Status);
    }

    [TestMethod]
    public void Checkpoint_DifferentSessions_PersistEachOwnPlayer()
    {
        var first = CreateSession();
        var second = CreateSession();
        second.Player.Id = 18;
        second.Player.Name = "Other Hero";

        _service.Checkpoint(first);
        _service.Checkpoint(second);

        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, first.Player))), Times.Once());
        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, second.Player))), Times.Once());
        _playerDao.VerifyNoOtherCalls();
    }
}