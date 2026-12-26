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
        var weapons = player.Inventory.Items.OfType<Weapon>().OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase).ToList();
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

    
    [TestMethod]
    public void SavePlayerState_SoldWeaponWithRune_DeletesItemAndEquippedRune()
    {
        // Arrange
        var playerId = SeedPlayer(NewWeapon("Fire Sword"));
        var runeId = SeedRune(armor: false, ElementType.Fire);

        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();

        player.EquipRune(weapon, AddStack(player, runeId, 1));
        player = SaveAndReload(player);

        weapon = player.Inventory.Items.OfType<Weapon>().Single();

        var weaponId = weapon.Id;
        var equippedRuneId = weapon.EquippedRune!.Id;
        var expectedGold = player.Inventory.Gold + weapon.GetSellPrice();

        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());

        // Act
        player.Sell(weapon);
        var saved = SaveAndReload(player);

        // Assert
        Assert.IsFalse(
            saved.Inventory.Items.Any(i => i.Id == weaponId),
            "The sold weapon should not remain in the player's inventory.");

        Assert.IsFalse(
            _context.Items.AsNoTracking().Any(i => i.Id == weaponId),
            "The sold weapon should be deleted from the Items table.");

        Assert.IsFalse(
            _context.EquippedRunes.AsNoTracking()
                .Any(r => r.Id == equippedRuneId),
            "The equipped rune record should be deleted.");

        Assert.IsFalse(
            saved.Inventory.Runes.Any(r => r.RuneId == runeId),
            "The player's final rune copy should be consumed.");

        Assert.AreEqual(expectedGold, saved.Inventory.Gold);
    }

    
    [TestMethod]
    public void SavePlayerState_SoldArmorWithRune_DeletesItemAndEquippedRune()
    {
        // Arrange
        var playerId = SeedPlayer(NewArmor("Runed Iron Armor"));
        var runeId = SeedRune(armor: true, ElementType.Ice);

        var player = Reload(playerId);
        var armor = player.Inventory.Items.OfType<Armor>().Single();

        player.EquipRune(armor, AddStack(player, runeId, 1));
        player = SaveAndReload(player);

        armor = player.Inventory.Items.OfType<Armor>().Single();

        var armorId = armor.Id;
        var equippedRuneId = armor.EquippedRune!.Id;
        var expectedGold = player.Inventory.Gold + armor.GetSellPrice();

        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());

        // Act
        player.Sell(armor);
        var saved = SaveAndReload(player);

        // Assert
        Assert.IsFalse(
            saved.Inventory.Items.Any(i => i.Id == armorId),
            "The sold armor should not remain in the inventory.");

        Assert.IsFalse(
            _context.Items.AsNoTracking().Any(i => i.Id == armorId),
            "The sold armor should be deleted from the database.");

        Assert.IsFalse(
            _context.EquippedRunes.AsNoTracking()
                .Any(r => r.Id == equippedRuneId),
            "The armor's equipped rune record should be deleted.");

        Assert.IsFalse(
            saved.Inventory.Runes.Any(r => r.RuneId == runeId),
            "Selling armor should consume its final rune copy.");

        Assert.AreEqual(expectedGold, saved.Inventory.Gold);
    }


[TestMethod]
public void SavePlayerState_SoldRunedEquipment_PreservesOtherRuneCopies()
{
    // Arrange
    var playerId = SeedPlayer(
        NewWeapon("Fire Sword"),
        NewWeapon("Backup Sword"));

    var runeId = SeedRune(armor: false, ElementType.Fire);

    var player = Reload(playerId);
    var weapons = player.Inventory.Items
        .OfType<Weapon>()
        .OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    var stack = AddStack(player, runeId, quantity: 3);

    player.EquipRune(weapons[0], stack);
    player.EquipRune(weapons[1], stack);

    player = SaveAndReload(player);

    var weaponToSell = player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Backup Sword");

    var weaponToKeep = player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Fire Sword");

    var soldWeaponId = weaponToSell.Id;
    var keptWeaponId = weaponToKeep.Id;
    var soldRuneId = weaponToSell.EquippedRune!.Id;
    var keptRuneId = weaponToKeep.EquippedRune!.Id;

    // Verify the starting inventory.
    var originalStack = player.Inventory.Runes
        .Single(r => r.RuneId == runeId);

    Assert.AreEqual(3, originalStack.Quantity);
    Assert.AreEqual(2, originalStack.EquippedRunes.Count);
    Assert.AreEqual(1, originalStack.GetNumberOfUnequippedCopies());

    // Act
    player.Sell(weaponToSell);
    var saved = SaveAndReload(player);

    // Assert: sold equipment and rune are gone.
    Assert.IsFalse(
        _context.Items.AsNoTracking()
            .Any(i => i.Id == soldWeaponId));

    Assert.IsFalse(
        _context.EquippedRunes.AsNoTracking()
            .Any(r => r.Id == soldRuneId));

    // The other weapon still exists.
    var remainingWeapon = saved.Inventory.Items
        .OfType<Weapon>()
        .Single();

    Assert.AreEqual(keptWeaponId, remainingWeapon.Id);

    // Its equipped rune remains intact.
    Assert.IsNotNull(remainingWeapon.EquippedRune);
    Assert.AreEqual(keptRuneId, remainingWeapon.EquippedRune.Id);
    Assert.AreEqual(runeId, remainingWeapon.EquippedRune.RuneId);

    // The rune inventory contains the correct quantities.
    var remainingStack = saved.Inventory.Runes
        .Single(r => r.RuneId == runeId);

    Assert.AreEqual(2, remainingStack.Quantity);
    Assert.AreEqual(1, remainingStack.EquippedRunes.Count);
    Assert.AreEqual(
        1,
        remainingStack.GetNumberOfUnequippedCopies());

    // Only the retained weapon's equipped rune row exists.
    var equippedRows = _context.EquippedRunes
        .AsNoTracking()
        .ToList();

    Assert.AreEqual(1, equippedRows.Count);
    Assert.AreEqual(keptRuneId, equippedRows.Single().Id);
    Assert.AreEqual(keptWeaponId, equippedRows.Single().WeaponId);
}


[TestMethod]
public void SavePlayerState_SoldItem_ReloadPreservesGoldAndInventory()
{
    // Arrange
    var playerId = SeedPlayer(
        NewWeapon("Sword To Sell"),
        NewWeapon("Sword To Keep"),
        NewArmor("Armor To Keep"));

    var runeId = SeedRune(armor: false, ElementType.Fire);

    var player = Reload(playerId);

    var weaponToSell = player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Sword To Sell");

    player.EquipRune(
        weaponToSell,
        AddStack(player, runeId, quantity: 1));

    player = SaveAndReload(player);

    weaponToSell = player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Sword To Sell");

    var startingGold = player.Inventory.Gold;
    var salePrice = weaponToSell.GetSellPrice();
    var expectedGold = startingGold + salePrice;

    var soldItemId = weaponToSell.Id;

    var remainingItemIds = player.Inventory.Items
        .Where(i => i.Id != soldItemId)
        .Select(i => i.Id)
        .OrderBy(id => id)
        .ToList();

    Assert.AreEqual(2, remainingItemIds.Count);

    // Act
    player.Sell(weaponToSell);

    _playerDao.SavePlayerState(player);
    _context.ChangeTracker.Clear();

    // Reload separately from the database.
    var saved = Reload(playerId);

    // Assert: correct gold balance.
    Assert.AreEqual(
        expectedGold,
        saved.Inventory.Gold,
        "The rune-enhanced sale proceeds should persist.");

    // The sold item is gone.
    Assert.IsFalse(
        saved.Inventory.Items.Any(i => i.Id == soldItemId));

    Assert.IsFalse(
        _context.Items.AsNoTracking().Any(i => i.Id == soldItemId));

    // All unrelated items remain.
    var actualRemainingIds = saved.Inventory.Items
        .Select(i => i.Id)
        .OrderBy(id => id)
        .ToList();

    CollectionAssert.AreEqual(
        remainingItemIds,
        actualRemainingIds,
        "Selling one item must not remove unrelated equipment.");

    Assert.AreEqual(
        1,
        saved.Inventory.Items.OfType<Weapon>().Count());

    Assert.AreEqual(
        1,
        saved.Inventory.Items.OfType<Armor>().Count());

    // The sold rune must not remain in inventory.
    Assert.IsFalse(
        saved.Inventory.Runes.Any(r => r.RuneId == runeId));

    Assert.AreEqual(
        0,
        _context.EquippedRunes.AsNoTracking().Count());
}

    [TestMethod]
    public void SavePlayerState_NewEquippedRune_RepeatedSaveWithoutReload_PreservesIdentity()
    {
        var playerId = SeedPlayer(NewWeapon("Checkpoint Sword"));
        var runeId = SeedRune(false, ElementType.Fire);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        player.EquipRune(weapon, AddStack(player, runeId, 2));

        _playerDao.SavePlayerState(player);
        var rowId = _context.EquippedRunes.AsNoTracking().Single().Id;

        _playerDao.SavePlayerState(player);
        _playerDao.SavePlayerState(player);

        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(rowId, row.Id, "An unchanged equipped rune should not be deleted and recreated.");
        Assert.AreEqual(runeId, row.RuneId);
        Assert.AreEqual(weapon.Id, row.WeaponId);
        Assert.AreEqual(2, Reload(playerId).Inventory.Runes.Single().Quantity);
    }

    [TestMethod]
    public void SavePlayerState_ReplacedRune_RepeatedSaveWithoutReload_DoesNotDuplicateRecord()
    {
        var playerId = SeedPlayer(NewWeapon("Replacement Sword"));
        var fire = SeedRune(false, ElementType.Fire);
        var ice = SeedRune(false, ElementType.Ice);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        player.EquipRune(weapon, AddStack(player, fire, 2));
        _playerDao.SavePlayerState(player);

        player.EquipRune(weapon, AddStack(player, ice, 3, 2));
        _playerDao.SavePlayerState(player);
        var replacementId = _context.EquippedRunes.AsNoTracking().Single().Id;
        _playerDao.SavePlayerState(player);

        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(replacementId, row.Id);
        Assert.AreEqual(ice, row.RuneId);
        Assert.AreEqual(2, row.Tier);
        var saved = Reload(playerId);
        Assert.AreEqual(1, saved.Inventory.Runes.Single(r => r.RuneId == fire).Quantity);
        Assert.AreEqual(3, saved.Inventory.Runes.Single(r => r.RuneId == ice).Quantity);
    }

    [TestMethod]
    public void SavePlayerState_NewRunedItem_RepeatedSaveWithoutReload_PreservesOwnership()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(false, ElementType.Fire);
        var player = Reload(playerId);
        var weapon = NewWeapon("New Runed Blade");
        player.Inventory.AddItem(weapon);
        player.EquipRune(weapon, AddStack(player, runeId, 3));
        _playerDao.SavePlayerState(player);
        var weaponId = weapon.Id;
        Assert.IsTrue(weaponId > 0);
        var runeRowId = _context.EquippedRunes.AsNoTracking().Single().Id;

        _playerDao.SavePlayerState(player);

        var saved = Reload(playerId);
        var savedWeapon = saved.Inventory.Items.OfType<Weapon>().Single();
        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(weaponId, savedWeapon.Id);
        Assert.AreEqual(weaponId, row.WeaponId);
        Assert.AreEqual(runeRowId, row.Id);
        Assert.AreEqual(runeId, savedWeapon.EquippedRune!.RuneId);
        Assert.AreEqual(3, saved.Inventory.Runes.Single().Quantity);
    }

    [TestMethod]
    public void SavePlayerState_MultipleCheckpoints_PreservesEquippedAndUnequippedQuantities()
    {
        var playerId = SeedPlayer(NewWeapon("First"), NewWeapon("Second"));
        var runeId = SeedRune(false, ElementType.Fire);
        var player = Reload(playerId);
        var weapons = player.Inventory.Items.OfType<Weapon>().ToList();
        var stack = AddStack(player, runeId, 5);
        player.EquipRune(weapons[0], stack);
        _playerDao.SavePlayerState(player);
        player.EquipRune(weapons[1], stack);
        _playerDao.SavePlayerState(player);
        player.RemoveRune(runeId, 1, 1);
        _playerDao.SavePlayerState(player);
        _playerDao.SavePlayerState(player);

        var savedStack = Reload(playerId).Inventory.Runes.Single();
        Assert.AreEqual(4, savedStack.Quantity);
        Assert.AreEqual(2, savedStack.EquippedRunes.Count);
        Assert.AreEqual(2, savedStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(2, _context.EquippedRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_EquipCheckpointReplaceCheckpointSellCheckpoint_PreservesExactQuantities()
    {
        var playerId = SeedPlayer(NewWeapon("Rune Sale Blade"));
        var fire = SeedRune(false, ElementType.Fire);
        var ice = SeedRune(false, ElementType.Ice);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        var original = AddStack(player, fire, 3);
        var replacement = AddStack(player, ice, 4);
        player.EquipRune(weapon, original);
        _playerDao.SavePlayerState(player);
        player.EquipRune(weapon, replacement);
        _playerDao.SavePlayerState(player);

        var expectedGold = player.Inventory.Gold + weapon.GetSellPrice();
        player.Sell(weapon);
        _playerDao.SavePlayerState(player);
        _playerDao.SavePlayerState(player);

        var saved = Reload(playerId);
        Assert.AreEqual(expectedGold, saved.Inventory.Gold);
        Assert.AreEqual(0, saved.Inventory.Items.Count);
        Assert.AreEqual(0, _context.EquippedRunes.AsNoTracking().Count());
        Assert.AreEqual(2, saved.Inventory.Runes.Single(r => r.RuneId == fire).Quantity);
        Assert.AreEqual(3, saved.Inventory.Runes.Single(r => r.RuneId == ice).Quantity);
        Assert.IsTrue(saved.Inventory.Runes.All(r => r.EquippedRunes.Count == 0));
    }

    [TestMethod]
    public void SavePlayerState_NewArmorRune_RepeatedSaveWithoutReload_PreservesIdentity()
    {
        var playerId = SeedPlayer(NewArmor("Checkpoint Armor"));
        var runeId = SeedRune(true, ElementType.Fire);
        var player = Reload(playerId);
        var armor = player.Inventory.Items.OfType<Armor>().Single();
        var stack = AddStack(player, runeId, 3, 2);
        player.EquipRune(armor, stack);
        var equippedRune = armor.EquippedRune!;

        _playerDao.SavePlayerState(player);
        var rowId = _context.EquippedRunes.AsNoTracking().Single().Id;
        Assert.IsTrue(rowId > 0);
        Assert.AreEqual(rowId, equippedRune.Id);

        _playerDao.SavePlayerState(player);
        _playerDao.SavePlayerState(player);

        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(rowId, row.Id);
        Assert.AreEqual(armor.Id, row.ArmorId);
        Assert.IsNull(row.WeaponId);
        Assert.AreEqual(runeId, row.RuneId);
        Assert.AreEqual(2, row.Tier);
        Assert.AreSame(equippedRune, armor.EquippedRune);
        Assert.AreEqual(rowId, equippedRune.Id);

        var saved = Reload(playerId);
        var savedStack = saved.Inventory.Runes.Single();
        Assert.AreEqual(3, savedStack.Quantity);
        Assert.AreEqual(2, savedStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(rowId, savedStack.EquippedRunes.Single().Id);
        Assert.AreEqual(rowId, saved.Inventory.Items.OfType<Armor>().Single().EquippedRune!.Id);
    }

    [TestMethod]
    public void SavePlayerState_ReplaceWithSameRuneType_CreatesNewIdentityAndConsumesOldCopy()
    {
        var playerId = SeedPlayer(NewWeapon("Same Rune Sword"));
        var runeId = SeedRune(false, ElementType.Fire);
        var player = Reload(playerId);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        var stack = AddStack(player, runeId, 3);
        player.EquipRune(weapon, stack);

        _playerDao.SavePlayerState(player);
        var originalRune = weapon.EquippedRune!;
        var originalId = _context.EquippedRunes.AsNoTracking().Single().Id;
        Assert.AreEqual(originalId, originalRune.Id);

        // Replace with an identical definition and tier, but a different owned copy.
        player.EquipRune(weapon, stack);
        var replacement = weapon.EquippedRune!;
        Assert.AreNotSame(originalRune, replacement);
        Assert.AreEqual(0, replacement.Id);
        Assert.AreEqual(2, stack.Quantity);
        Assert.AreSame(replacement, stack.EquippedRunes.Single());

        _playerDao.SavePlayerState(player);
        var replacementId = _context.EquippedRunes.AsNoTracking().Single().Id;
        Assert.AreNotEqual(originalId, replacementId);
        Assert.AreEqual(replacementId, replacement.Id);

        _playerDao.SavePlayerState(player);
        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(replacementId, row.Id);
        Assert.AreEqual(runeId, row.RuneId);
        Assert.AreEqual(1, row.Tier);
        Assert.AreEqual(weapon.Id, row.WeaponId);
        Assert.AreEqual(replacementId, replacement.Id);
        Assert.AreEqual(originalId, originalRune.Id);

        var savedStack = Reload(playerId).Inventory.Runes.Single();
        Assert.AreEqual(2, savedStack.Quantity);
        Assert.AreEqual(1, savedStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(replacementId, savedStack.EquippedRunes.Single().Id);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SavePlayerState_SuccessfulSave_SynchronizesRuntimeEquippedRuneId(bool armor)
    {
        Item equipment = armor ? NewArmor("Runtime Armor") : NewWeapon("Runtime Sword");
        var playerId = SeedPlayer();
        var runeId = SeedRune(armor, ElementType.Fire);
        var player = Reload(playerId);
        player.Inventory.AddItem(equipment);
        var equippable = (ConsoleGameEntities.Interfaces.ItemAttributes.IEquippable)equipment;
        var stack = AddStack(player, runeId, 2, 3);
        player.EquipRune(equippable, stack);
        var runtimeRune = equippable.EquippedRune!;
        Assert.AreEqual(0, equipment.Id);
        Assert.AreEqual(0, runtimeRune.Id);

        _playerDao.SavePlayerState(player);

        var row = _context.EquippedRunes.AsNoTracking().Single();
        Assert.IsTrue(row.Id > 0);
        Assert.IsTrue(equipment.Id > 0);
        Assert.AreEqual(row.Id, runtimeRune.Id, "The generated identity must reach the original runtime rune.");
        Assert.AreSame(runtimeRune, equippable.EquippedRune);
        Assert.AreSame(runtimeRune, stack.EquippedRunes.Single());
        Assert.AreSame(stack, runtimeRune.InventoryRune);
        Assert.AreEqual(player.Inventory.Id, row.InventoryId);
        Assert.AreEqual(runeId, row.RuneId);
        Assert.AreEqual(3, row.Tier);
        Assert.AreEqual(armor ? equipment.Id : (int?)null, row.ArmorId);
        Assert.AreEqual(armor ? (int?)null : equipment.Id, row.WeaponId);
    }
}
