using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class RuneInventoryTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private int SeedPlayer()
    {
        var archetype = CreateArchetype("Rune Inventory Warrior", ArchetypeType.Martial);
        var player = new Player { Name = "Rune Inventory Test Player", Archetype = archetype };
        player.Initialize();

        _playerDao.SavePlayerState(player);
        var playerId = player.Id;
        _context.ChangeTracker.Clear();
        return playerId;
    }

    private int SeedRune(bool armor, ElementType element)
    {
        Rune rune = armor
            ? new ArmorRune()
            : new WeaponRune { Duration = 3 };

        rune.Name = $"{element} {(armor ? "Armor" : "Weapon")} Rune";
        rune.RuneType = armor ? "ArmorRune" : "WeaponRune";
        rune.Element = element;
        rune.Rarity = RarityLevel.Common;
        rune.Power = 2;

        _context.Runes.Add(rune);
        _context.SaveChanges();
        var runeId = rune.Id;
        _context.ChangeTracker.Clear();
        return runeId;
    }

    private Player Reload(int playerId)
    {
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.EquippedRunes)
            .Single(p => p.Id == playerId);
    }

    private Player SaveAndReload(Player player)
    {
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return Reload(player.Id);
    }

    private InventoryRune AddStack(Player player, int runeId, int tier, int quantity)
    {
        // Detached definition: SavePlayerState must resolve it against its own context.
        var definition = _context.Runes.AsNoTracking().Single(r => r.Id == runeId);
        var stack = new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            RuneId = runeId,
            Rune = definition,
            Tier = tier,
            Quantity = quantity
        };

        player.Inventory.Runes.Add(stack);
        return stack;
    }

    [TestMethod]
    public void SavePlayerState_NewRuneStack_PersistsAfterReload()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        AddStack(player, runeId, tier: 1, quantity: 3);

        var saved = SaveAndReload(player);
        var stack = saved.Inventory.Runes.Single();

        Assert.AreEqual(runeId, stack.RuneId);
        Assert.AreEqual(1, stack.Tier);
        Assert.AreEqual(3, stack.Quantity);
        Assert.IsInstanceOfType<WeaponRune>(stack.Rune);
        Assert.AreEqual(ElementType.Fire, stack.Rune.Element);
        Assert.AreEqual(1, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_ExistingRuneStack_UpdatesQuantity()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        AddStack(player, runeId, tier: 1, quantity: 5);
        player = SaveAndReload(player);

        player.Inventory.Runes.Single().Quantity = 2;
        var saved = SaveAndReload(player);

        Assert.AreEqual(2, saved.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(1, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == saved.Inventory.Id && r.RuneId == runeId));
    }

    [TestMethod]
    public void SavePlayerState_RuneStackReducedToZero_RemovesOwnershipRecord()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        AddStack(player, runeId, tier: 1, quantity: 1);
        player = SaveAndReload(player);

        // Gameplay inventory currently retains stacks with zero quantity.
        player.Inventory.Runes.Single().Quantity = 0;
        var saved = SaveAndReload(player);

        Assert.IsFalse(saved.Inventory.Runes.Any(r => r.RuneId == runeId));
        Assert.AreEqual(0, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == saved.Inventory.Id && r.RuneId == runeId));
        // Definition must survive removal of player ownership.
        Assert.IsTrue(_context.Runes.AsNoTracking().Any(r => r.Id == runeId));
    }

    [TestMethod]
    public void SavePlayerState_MultipleRuneTiers_PreservesSeparateStacks()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        AddStack(player, runeId, tier: 1, quantity: 4);
        AddStack(player, runeId, tier: 2, quantity: 2);
        AddStack(player, runeId, tier: 3, quantity: 1);

        var saved = SaveAndReload(player);
        var stacks = saved.Inventory.Runes.Where(r => r.RuneId == runeId).ToList();

        Assert.AreEqual(3, stacks.Count);
        Assert.AreEqual(4, stacks.Single(r => r.Tier == 1).Quantity);
        Assert.AreEqual(2, stacks.Single(r => r.Tier == 2).Quantity);
        Assert.AreEqual(1, stacks.Single(r => r.Tier == 3).Quantity);
        Assert.AreEqual(3, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == saved.Inventory.Id && r.RuneId == runeId));
    }

    [TestMethod]
    public void SavePlayerState_MultipleRuneTypes_PreservesAllStacks()
    {
        var playerId = SeedPlayer();
        var weaponRuneId = SeedRune(armor: false, ElementType.Fire);
        var armorRuneId = SeedRune(armor: true, ElementType.Ice);
        var player = Reload(playerId);
        AddStack(player, weaponRuneId, tier: 1, quantity: 2);
        AddStack(player, armorRuneId, tier: 1, quantity: 4);

        var saved = SaveAndReload(player);
        var weaponStack = saved.Inventory.Runes.Single(r => r.RuneId == weaponRuneId);
        var armorStack = saved.Inventory.Runes.Single(r => r.RuneId == armorRuneId);

        Assert.AreEqual(2, saved.Inventory.Runes.Count);
        Assert.IsInstanceOfType<WeaponRune>(weaponStack.Rune);
        Assert.IsInstanceOfType<ArmorRune>(armorStack.Rune);
        Assert.AreEqual(2, weaponStack.Quantity);
        Assert.AreEqual(4, armorStack.Quantity);
        Assert.AreEqual(0, weaponStack.EquippedRunes.Count);
        Assert.AreEqual(0, armorStack.EquippedRunes.Count);
    }

    [TestMethod]
    public void SavePlayerState_RepeatedSave_DoesNotDuplicateRuneStacks()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        AddStack(player, runeId, tier: 1, quantity: 3);

        player = SaveAndReload(player);
        player = SaveAndReload(player);
        player = SaveAndReload(player);

        var stacks = _context.InventoryRunes.AsNoTracking()
            .Where(r => r.InventoryId == player.Inventory.Id && r.RuneId == runeId && r.Tier == 1)
            .ToList();

        Assert.AreEqual(1, stacks.Count);
        Assert.AreEqual(3, stacks.Single().Quantity);
        Assert.AreEqual(1, player.Inventory.Runes.Count);
    }
}
