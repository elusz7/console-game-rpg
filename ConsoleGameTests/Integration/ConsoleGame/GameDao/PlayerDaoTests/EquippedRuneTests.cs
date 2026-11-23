using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class EquippedRuneTests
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

    private Player Reload(int id)
    {
        // Identity resolution is essential: EquippedRune.InventoryRune must be the
        // same in-memory InventoryRune instance as the one in Inventory.Runes.
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Inventory).ThenInclude(i => i.Items)
            .Include(p => p.Inventory).ThenInclude(i => i.Runes)
            .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory).ThenInclude(i => i.Runes)
            .ThenInclude(ir => ir.EquippedRunes)
            .ThenInclude(er => er.Weapon)
            .Include(p => p.Inventory).ThenInclude(i => i.Runes)
            .ThenInclude(ir => ir.EquippedRunes)
            .ThenInclude(er => er.Armor)
            .Single(p => p.Id == id);
    }

    private (int fireId, int iceId) SeedRuneDefinitions()
    {
        var fire = new WeaponRune
        {
            Name = "Fire Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        var ice = new WeaponRune
        {
            Name = "Ice Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Ice,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };

        _context.Runes.AddRange(fire, ice);
        _context.SaveChanges();
        return (fire.Id, ice.Id);
    }
    
    private int SeedRune(bool armor, ElementType element)
    {
        Rune definition = armor
            ? new ArmorRune()
            : new WeaponRune { Duration = 3 };
        definition.Name = $"{element} {(armor ? "Armor" : "Weapon")} Rune";
        definition.RuneType = armor ? "ArmorRune" : "WeaponRune";
        definition.Element = element;
        definition.Rarity = RarityLevel.Common;
        definition.Power = 2;
        _context.Runes.Add(definition);
        _context.SaveChanges();
        var id = definition.Id;
        _context.ChangeTracker.Clear();
        return id;
    }
    
    private static Weapon NewWeapon(string name) => new()
    {
        Name = name,
        Description = $"Test weapon: {name}",
        AttackPower = 10,
        DamageType = DamageType.Martial,
        Durability = 10,
        RequiredLevel = 1
    };

    private static Armor NewArmor(string name) => new()
    {
        Name = name,
        Description = $"Test armor: {name}",
        Durability = 10,
        RequiredLevel = 1
    };
    
    private InventoryRune AddStack(Player player, int runeId, int quantity, int tier = 1)
    {
        // Use a detached definition; the DAO must resolve it against its own context.
        var definition = _context.Runes.AsNoTracking().Single(r => r.Id == runeId);
        var owned = new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            RuneId = runeId,
            Rune = definition,
            Tier = tier,
            Quantity = quantity
        };
        player.Inventory.Runes.Add(owned);
        return owned;
    }

    private Player SaveAndReload(Player player)
    {
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return Reload(player.Id);
    }
    
    private int SeedPlayer(params Item[] items)
    {
        var archetype = CreateArchetype("Equipped Rune Test Warrior", ArchetypeType.Martial);
        var player = new Player { Name = "Equipped Rune Test Player", Archetype = archetype };
        player.Initialize();
        foreach (var item in items)
        {
            item.Inventory = player.Inventory;
            player.Inventory.Items.Add(item);
        }

        _playerDao.SavePlayerState(player);
        var id = player.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    [TestMethod]
    public void SavePlayerState_WeaponRuneReplaced_RemovesOldRuneAndPersistsReplacement()
    {
        // Arrange: persist a player and a weapon without any equipped rune.
        var archetype = CreateArchetype("Rune Test Warrior", ArchetypeType.Martial);
        var player = new Player { Name = "Rune Save Test Player", Archetype = archetype };
        player.Initialize();

        var weapon = new Weapon
        {
            Name = "Rune Test Sword",
            Description = "A basic sword used to test rune persistence.",
            AttackPower = 10,
            DamageType = DamageType.Martial,
            Durability = 10,
            RequiredLevel = 1,
            Inventory = player.Inventory
        };
        player.Inventory.Items.Add(weapon);

        _playerDao.SavePlayerState(player);
        int playerId = player.Id;
        _context.ChangeTracker.Clear();

        var (fireId, iceId) = SeedRuneDefinitions();
        _context.ChangeTracker.Clear();

        // Simulate a fresh gameplay session with detached inventory state.
        var runtimePlayer = Reload(playerId);
        var runtimeWeapon = runtimePlayer.Inventory.Items.OfType<Weapon>().Single();

        var fireDefinition = _context.Runes.AsNoTracking()
            .OfType<WeaponRune>().Single(r => r.Id == fireId);
        var iceDefinition = _context.Runes.AsNoTracking()
            .OfType<WeaponRune>().Single(r => r.Id == iceId);

        var fireStack = new InventoryRune
        {
            Inventory = runtimePlayer.Inventory,
            InventoryId = runtimePlayer.Inventory.Id,
            RuneId = fireId,
            Rune = fireDefinition,
            Tier = 1,
            Quantity = 1
        };
        var iceStack = new InventoryRune
        {
            Inventory = runtimePlayer.Inventory,
            InventoryId = runtimePlayer.Inventory.Id,
            RuneId = iceId,
            Rune = iceDefinition,
            Tier = 1,
            Quantity = 1
        };
        runtimePlayer.Inventory.Runes.Add(fireStack);
        runtimePlayer.Inventory.Runes.Add(iceStack);

        // Act 1: equip Fire, save, and verify the actual database rows.
        runtimePlayer.EquipRune(runtimeWeapon, fireStack);
        _playerDao.SavePlayerState(runtimePlayer);
        _context.ChangeTracker.Clear();

        var firstSavedRune = _context.EquippedRunes.AsNoTracking().SingleOrDefault();
        Assert.IsNotNull(firstSavedRune, "The first equipped rune must be saved.");
        Assert.AreEqual(fireId, firstSavedRune.RuneId);
        Assert.AreEqual(1, firstSavedRune.Tier);
        Assert.AreEqual(runtimeWeapon.Id, firstSavedRune.WeaponId);
        Assert.IsNull(firstSavedRune.ArmorId);

        int oldEquippedRuneId = firstSavedRune.Id;

        // Act 2: reload the player and replace Fire with Ice in memory.
        var reloadedPlayer = Reload(playerId);
        var reloadedWeapon = reloadedPlayer.Inventory.Items.OfType<Weapon>().Single();
        var reloadedFire = reloadedPlayer.Inventory.Runes.Single(r => r.RuneId == fireId);
        var reloadedIce = reloadedPlayer.Inventory.Runes.Single(r => r.RuneId == iceId);

        Assert.IsNotNull(reloadedWeapon.EquippedRune,
            "The saved Fire rune should be restored on the weapon.");
        Assert.AreEqual(fireId, reloadedWeapon.EquippedRune.RuneId);
        Assert.AreEqual(0, reloadedFire.GetNumberOfUnequippedCopies());

        reloadedPlayer.EquipRune(reloadedWeapon, reloadedIce);
        Assert.AreEqual(0, reloadedFire.Quantity,
            "Replacing Fire should destroy its final copy.");

        _playerDao.SavePlayerState(reloadedPlayer);
        _context.ChangeTracker.Clear();

        // Assert: query SQLite again, not the mutated runtime objects.
        var equippedRows = _context.EquippedRunes.AsNoTracking().ToList();
        Assert.AreEqual(1, equippedRows.Count,
            "Replacement should leave exactly one equipped rune row.");
        Assert.AreEqual(iceId, equippedRows[0].RuneId);
        Assert.AreEqual(1, equippedRows[0].Tier);
        Assert.AreEqual(reloadedWeapon.Id, equippedRows[0].WeaponId);
        Assert.IsFalse(equippedRows.Any(r => r.Id == oldEquippedRuneId),
            "The replaced Fire equipped-rune row should be deleted.");

        var finalPlayer = Reload(playerId);
        var finalWeapon = finalPlayer.Inventory.Items.OfType<Weapon>().Single();
        Assert.IsNotNull(finalWeapon.EquippedRune);
        Assert.AreEqual(iceId, finalWeapon.EquippedRune.RuneId);

        Assert.IsFalse(finalPlayer.Inventory.Runes.Any(r => r.RuneId == fireId),
            "The destroyed Fire stack should not remain in the saved inventory.");
        var savedIce = finalPlayer.Inventory.Runes.Single(r => r.RuneId == iceId);
        Assert.AreEqual(1, savedIce.Quantity);
        Assert.AreEqual(1, savedIce.EquippedRunes.Count);
        Assert.AreEqual(0, savedIce.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void SavePlayerState_ArmorRuneEquipped_PersistsAfterReload()
    {
        var playerId = SeedPlayer(NewArmor("Iron Armor"));
        var runeId = SeedRune(armor: true, ElementType.Fire);
        var player = Reload(playerId);
        var armor = player.Inventory.Items.OfType<Armor>().Single();
        var stack = AddStack(player, runeId, quantity: 1);

        player.EquipRune(armor, stack);
        var saved = SaveAndReload(player);

        var savedArmor = saved.Inventory.Items.OfType<Armor>().Single();
        var savedStack = saved.Inventory.Runes.Single(r => r.RuneId == runeId);
        Assert.IsNotNull(savedArmor.EquippedRune);
        Assert.AreEqual(runeId, savedArmor.EquippedRune.RuneId);
        Assert.AreEqual(savedArmor.Id, savedArmor.EquippedRune.ArmorId);
        Assert.AreEqual(1, savedStack.Quantity);
        Assert.AreEqual(1, savedStack.EquippedRunes.Count);
        Assert.AreEqual(0, savedStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_ArmorRuneReplaced_RemovesOldRuneAndPersistsReplacement()
    {
        var playerId = SeedPlayer(NewArmor("Iron Armor"));
        var fireId = SeedRune(armor: true, ElementType.Fire);
        var iceId = SeedRune(armor: true, ElementType.Ice);
        var player = Reload(playerId);
        var armor = player.Inventory.Items.OfType<Armor>().Single();
        var fire = AddStack(player, fireId, 1);
        AddStack(player, iceId, 1);
        player.EquipRune(armor, fire);
        player = SaveAndReload(player);

        var oldRowId = _context.EquippedRunes.AsNoTracking().Single().Id;
        armor = player.Inventory.Items.OfType<Armor>().Single();
        var ice = player.Inventory.Runes.Single(r => r.RuneId == iceId);
        player.EquipRune(armor, ice);
        Assert.AreEqual(0, player.Inventory.Runes.Single(r => r.RuneId == fireId).Quantity);

        var saved = SaveAndReload(player);
        var rows = _context.EquippedRunes.AsNoTracking().ToList();
        Assert.AreEqual(1, rows.Count);
        Assert.AreEqual(iceId, rows[0].RuneId);
        Assert.AreEqual(armor.Id, rows[0].ArmorId);
        Assert.IsFalse(rows.Any(r => r.Id == oldRowId));
        Assert.IsFalse(saved.Inventory.Runes.Any(r => r.RuneId == fireId));
        Assert.AreEqual(iceId, saved.Inventory.Items.OfType<Armor>().Single().EquippedRune?.RuneId);
    }

    [TestMethod]
    public void SavePlayerState_TwoWeaponsWithSameRune_PersistsBothEquippedCopies()
    {
        var playerId = SeedPlayer(NewWeapon("Sword One"), NewWeapon("Sword Two"));
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        var weapons = player.Inventory.Items.OfType<Weapon>().OrderBy(w => w.Name).ToList();
        var stack = AddStack(player, runeId, quantity: 2);
        player.EquipRune(weapons[0], stack);
        player.EquipRune(weapons[1], stack);

        var saved = SaveAndReload(player);
        var savedWeapons = saved.Inventory.Items.OfType<Weapon>().ToList();
        var savedStack = saved.Inventory.Runes.Single(r => r.RuneId == runeId);
        var rows = _context.EquippedRunes.AsNoTracking().ToList();
        Assert.AreEqual(2, rows.Count);
        Assert.AreEqual(2, rows.Select(r => r.WeaponId).Distinct().Count());
        Assert.IsTrue(rows.All(r => r.RuneId == runeId && r.Tier == 1));
        Assert.IsTrue(savedWeapons.All(w => w.EquippedRune?.RuneId == runeId));
        Assert.AreEqual(2, savedStack.Quantity);
        Assert.AreEqual(2, savedStack.EquippedRunes.Count);
        Assert.AreEqual(0, savedStack.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void SavePlayerState_EquippedRuneRemoved_DeletesEquippedRuneRecord()
    {
        var playerId = SeedPlayer(NewWeapon("Test Sword"));
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        player.EquipRune(weapon, AddStack(player, runeId, quantity: 1));
        player = SaveAndReload(player);

        weapon = player.Inventory.Items.OfType<Weapon>().Single();
        var owned = player.Inventory.Runes.Single(r => r.RuneId == runeId);
        var removed = weapon.RemoveRune();
        Assert.IsNotNull(removed);
        // Removal in this test destroys the socketed copy, matching the
        // existing InventoryRune.RemoveEquippedRune() quantity semantics.
        owned.RemoveEquippedRune(removed);
        var saved = SaveAndReload(player);

        Assert.IsNull(saved.Inventory.Items.OfType<Weapon>().Single().EquippedRune);
        Assert.IsFalse(saved.Inventory.Runes.Any(r => r.RuneId == runeId));
        Assert.AreEqual(0, _context.EquippedRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_UnchangedEquippedRune_DoesNotDuplicateRecord()
    {
        var playerId = SeedPlayer(NewWeapon("Test Sword"));
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        player.EquipRune(player.Inventory.Items.OfType<Weapon>().Single(),
            AddStack(player, runeId, quantity: 1));
        player = SaveAndReload(player);
        var originalRowId = _context.EquippedRunes.AsNoTracking().Single().Id;

        player = SaveAndReload(player);
        player = SaveAndReload(player);

        var rows = _context.EquippedRunes.AsNoTracking().ToList();
        Assert.AreEqual(1, rows.Count);
        Assert.AreEqual(originalRowId, rows.Single().Id,
            "An unchanged socket should retain its original database identity.");
        Assert.AreEqual(runeId, player.Inventory.Items.OfType<Weapon>().Single().EquippedRune?.RuneId);
    }

    [TestMethod]
    public void SavePlayerState_EquippedRuneWithUnequippedCopies_PreservesCorrectQuantity()
    {
        var playerId = SeedPlayer(NewWeapon("Test Sword"));
        var runeId = SeedRune(armor: false, ElementType.Fire);
        var player = Reload(playerId);
        var stack = AddStack(player, runeId, quantity: 4);
        player.EquipRune(player.Inventory.Items.OfType<Weapon>().Single(), stack);

        var saved = SaveAndReload(player);
        var savedStack = saved.Inventory.Runes.Single(r => r.RuneId == runeId);
        Assert.AreEqual(4, savedStack.Quantity);
        Assert.AreEqual(1, savedStack.EquippedRunes.Count);
        Assert.AreEqual(3, savedStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_WeaponAndArmorRunes_PersistSimultaneously()
    {
        var playerId = SeedPlayer(NewWeapon("Test Sword"), NewArmor("Test Armor"));
        var weaponRuneId = SeedRune(armor: false, ElementType.Fire);
        var armorRuneId = SeedRune(armor: true, ElementType.Ice);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        var armor = player.Inventory.Items.OfType<Armor>().Single();
        player.EquipRune(weapon, AddStack(player, weaponRuneId, 1));
        player.EquipRune(armor, AddStack(player, armorRuneId, 1));

        var saved = SaveAndReload(player);
        var savedWeapon = saved.Inventory.Items.OfType<Weapon>().Single();
        var savedArmor = saved.Inventory.Items.OfType<Armor>().Single();
        Assert.AreEqual(weaponRuneId, savedWeapon.EquippedRune?.RuneId);
        Assert.AreEqual(armorRuneId, savedArmor.EquippedRune?.RuneId);
        Assert.AreEqual(2, _context.EquippedRunes.AsNoTracking().Count());
        Assert.AreEqual(1, saved.Inventory.Runes.Single(r => r.RuneId == weaponRuneId).EquippedRunes.Count);
        Assert.AreEqual(1, saved.Inventory.Runes.Single(r => r.RuneId == armorRuneId).EquippedRunes.Count);
    }

}
