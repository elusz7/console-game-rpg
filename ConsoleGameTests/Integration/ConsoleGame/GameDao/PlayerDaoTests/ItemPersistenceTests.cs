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
public class ItemPersistenceTests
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

    private static Weapon NewWeapon(string name) => new()
    {
        Name = name,
        Description = $"Test weapon: {name}",
        AttackPower = 12,
        DamageType = DamageType.Martial,
        Durability = 10,
        RequiredLevel = 1,
        Value = 25M,
        Weight = 2M
    };

    private static Armor NewArmor(string name) => new()
    {
        Name = name,
        Description = $"Test armor: {name}",
        DefensePower = 8,
        Resistance = 4,
        Durability = 10,
        RequiredLevel = 1,
        Value = 30M,
        Weight = 4M
    };

    private int SeedPlayer(params Item[] items)
    {
        var archetype = CreateArchetype("Item Persistence Warrior", ArchetypeType.Martial);
        var player = new Player
        {
            Name = "Item Persistence Test Player",
            Archetype = archetype
        };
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

    private Player Reload(int playerId)
    {
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Items)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.EquippedRunes)
                        .ThenInclude(er => er.Weapon)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.EquippedRunes)
                        .ThenInclude(er => er.Armor)
            .Single(p => p.Id == playerId);
    }

    private Player SaveAndReload(Player player)
    {
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return Reload(player.Id);
    }

    private int SeedWeaponRune()
    {
        var rune = new WeaponRune
        {
            Name = "Fire Weapon Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        _context.Runes.Add(rune);
        _context.SaveChanges();
        var id = rune.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    [TestMethod]
    public void SavePlayerState_NewWeapon_PersistsAfterReload()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        var weapon = NewWeapon("Found Sword");
        weapon.Inventory = player.Inventory;
        player.Inventory.Items.Add(weapon);

        var saved = SaveAndReload(player);
        var persisted = saved.Inventory.Items.OfType<Weapon>().Single();

        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual("Found Sword", persisted.Name);
        Assert.AreEqual(12, persisted.AttackPower);
        Assert.AreEqual(DamageType.Martial, persisted.DamageType);
        Assert.AreEqual(10, persisted.Durability);
        Assert.AreEqual(saved.Inventory.Id, persisted.InventoryId);
        Assert.AreEqual(1, _context.Items.AsNoTracking().Count(i => i.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_NewArmor_PersistsAfterReload()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        var armor = NewArmor("Found Armor");
        armor.Inventory = player.Inventory;
        player.Inventory.Items.Add(armor);

        var saved = SaveAndReload(player);
        var persisted = saved.Inventory.Items.OfType<Armor>().Single();

        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual("Found Armor", persisted.Name);
        Assert.AreEqual(8, persisted.DefensePower);
        Assert.AreEqual(4, persisted.Resistance);
        Assert.AreEqual(saved.Inventory.Id, persisted.InventoryId);
        Assert.AreEqual(1, _context.Items.AsNoTracking().Count(i => i.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_NewItemWithRune_PersistsEntireGraph()
    {
        var id = SeedPlayer();
        var runeId = SeedWeaponRune();
        var player = Reload(id);
        var weapon = NewWeapon("Socketed Loot Sword");
        weapon.Inventory = player.Inventory;
        player.Inventory.Items.Add(weapon);

        var definition = _context.Runes.AsNoTracking().OfType<WeaponRune>().Single(r => r.Id == runeId);
        var stack = new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            RuneId = runeId,
            Rune = definition,
            Tier = 1,
            Quantity = 1
        };
        player.Inventory.Runes.Add(stack);
        player.EquipRune(weapon, stack);

        var saved = SaveAndReload(player);
        var persisted = saved.Inventory.Items.OfType<Weapon>().Single();
        var persistedStack = saved.Inventory.Runes.Single(r => r.RuneId == runeId);

        Assert.IsTrue(persisted.Id > 0);
        Assert.IsNotNull(persisted.EquippedRune);
        Assert.AreEqual(runeId, persisted.EquippedRune.RuneId);
        Assert.AreEqual(persisted.Id, persisted.EquippedRune.WeaponId);
        Assert.AreEqual(1, persistedStack.Quantity);
        Assert.AreEqual(1, persistedStack.EquippedRunes.Count);
        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_RemovedItem_UpdatesInventoryOwnership()
    {
        var id = SeedPlayer(NewWeapon("Kept Sword"), NewWeapon("Sold Sword"));
        var player = Reload(id);
        var sold = player.Inventory.Items.Single(i => i.Name == "Sold Sword");
        var soldId = sold.Id;
        player.Inventory.Items.Remove(sold);

        var saved = SaveAndReload(player);

        Assert.AreEqual(1, saved.Inventory.Items.Count);
        Assert.AreEqual("Kept Sword", saved.Inventory.Items.Single().Name);
        Assert.IsFalse(_context.Items.AsNoTracking()
            .Any(i => i.Id == soldId && i.InventoryId == saved.Inventory.Id));
        // Item -> Inventory is configured SetNull, so the sold item may remain
        // in the item catalog as an unowned record; it must not be owned here.
    }

    [TestMethod]
    public void SavePlayerState_ItemDurabilityChanged_PersistsNewDurability()
    {
        var id = SeedPlayer(NewWeapon("Iron Sword"));
        var player = Reload(id);
        player.Inventory.Items.OfType<Weapon>().Single().Durability = 4;

        var saved = SaveAndReload(player);
        Assert.AreEqual(4, saved.Inventory.Items.OfType<Weapon>().Single().Durability);
    }

    [TestMethod]
    public void SavePlayerState_WeaponEnchanted_PersistsAttackAndRequiredLevel()
    {
        var id = SeedPlayer(NewWeapon("Iron Sword"));
        var player = Reload(id);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        // Represent the successful result of Enchant() without introducing
        // randomized enhancement rolls into a persistence integration test.
        weapon.AttackPower = 21;
        weapon.RequiredLevel = 2;
        weapon.Value = 44M;

        var saved = SaveAndReload(player);
        var persisted = saved.Inventory.Items.OfType<Weapon>().Single();
        Assert.AreEqual(21, persisted.AttackPower);
        Assert.AreEqual(2, persisted.RequiredLevel);
        Assert.AreEqual(44M, persisted.Value);
    }

    [TestMethod]
    public void SavePlayerState_ArmorReforged_PersistsDefenseAndResistance()
    {
        var id = SeedPlayer(NewArmor("Iron Armor"));
        var player = Reload(id);
        var armor = player.Inventory.Items.OfType<Armor>().Single();
        // Reforging redistributes defensive stats; this test isolates saving.
        armor.DefensePower = 5;
        armor.Resistance = 7;

        var saved = SaveAndReload(player);
        var persisted = saved.Inventory.Items.OfType<Armor>().Single();
        Assert.AreEqual(5, persisted.DefensePower);
        Assert.AreEqual(7, persisted.Resistance);
    }

    [TestMethod]
    public void SavePlayerState_EquippedItemStatusChanged_PersistsEquipmentSelection()
    {
        var id = SeedPlayer(NewWeapon("Primary Sword"), NewWeapon("Backup Sword"), NewArmor("Iron Armor"));
        var player = Reload(id);
        var primary = player.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Primary Sword");
        var backup = player.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Backup Sword");
        var armor = player.Inventory.Items.OfType<Armor>().Single();

        primary.Equip();
        armor.Equip();
        player = SaveAndReload(player);

        primary = player.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Primary Sword");
        backup = player.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Backup Sword");
        armor = player.Inventory.Items.OfType<Armor>().Single();
        Assert.IsTrue(primary.IsEquipped());
        Assert.IsFalse(backup.IsEquipped());
        Assert.IsTrue(armor.IsEquipped());

        primary.Unequip();
        backup.Equip();
        armor.Unequip();
        var saved = SaveAndReload(player);

        Assert.IsFalse(saved.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Primary Sword").IsEquipped());
        Assert.IsTrue(saved.Inventory.Items.OfType<Weapon>().Single(w => w.Name == "Backup Sword").IsEquipped());
        Assert.IsFalse(saved.Inventory.Items.OfType<Armor>().Single().IsEquipped());
    }

    [TestMethod]
    public void SavePlayerState_MultipleNewItemsWithZeroIds_PersistsAllItems()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        var sword = NewWeapon("Loot Sword");
        var armor = NewArmor("Loot Armor");
        var secondSword = NewWeapon("Spare Sword");
        Assert.AreEqual(0, sword.Id);
        Assert.AreEqual(0, armor.Id);
        Assert.AreEqual(0, secondSword.Id);

        foreach (var item in new Item[] { sword, armor, secondSword })
        {
            item.Inventory = player.Inventory;
            player.Inventory.Items.Add(item);
        }

        var saved = SaveAndReload(player);
        var items = saved.Inventory.Items;
        Assert.AreEqual(3, items.Count);
        Assert.AreEqual(3, items.Select(i => i.Id).Distinct().Count());
        Assert.IsTrue(items.All(i => i.Id > 0));
        Assert.IsTrue(items.Any(i => i.Name == "Loot Sword"));
        Assert.IsTrue(items.Any(i => i.Name == "Loot Armor"));
        Assert.IsTrue(items.Any(i => i.Name == "Spare Sword"));
    }

    [TestMethod]
    public void SavePlayerState_RepeatedSave_DoesNotDuplicateItems()
    {
        var id = SeedPlayer(NewWeapon("Existing Sword"));
        var player = Reload(id);
        var added = NewArmor("New Armor");
        added.Inventory = player.Inventory;
        player.Inventory.Items.Add(added);

        player = SaveAndReload(player);
        player = SaveAndReload(player);
        player = SaveAndReload(player);

        var ownedRows = _context.Items.AsNoTracking()
            .Where(i => i.InventoryId == player.Inventory.Id)
            .ToList();
        Assert.AreEqual(2, ownedRows.Count);
        Assert.AreEqual(2, ownedRows.Select(i => i.Id).Distinct().Count());
        Assert.AreEqual(1, ownedRows.Count(i => i.Name == "Existing Sword"));
        Assert.AreEqual(1, ownedRows.Count(i => i.Name == "New Armor"));
        Assert.AreEqual(2, player.Inventory.Items.Count);
    }
    
    [TestMethod]
    public void SavePlayerState_NewCursedWeapon_PersistsCurse()
    {
        // Arrange
        var id = SeedPlayer();
        var player = Reload(id);

        var weapon = NewWeapon("Cursed Sword");
        weapon.Curse();

        weapon.Inventory = player.Inventory;
        player.Inventory.Items.Add(weapon);

        Assert.AreEqual(0, weapon.Id);
        Assert.IsTrue(weapon.IsCursed());

        // Act
        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Weapon>()
            .Single();

        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual("Cursed Sword", persisted.Name);
        Assert.IsTrue(persisted.IsCursed());

        Assert.AreEqual(
            saved.Inventory.Id,
            persisted.InventoryId);

        Assert.IsFalse(persisted.IsEquipped());
    }
    
    [TestMethod]
    public void SavePlayerState_NewCursedArmor_PersistsCurse()
    {
        // Arrange
        var id = SeedPlayer();
        var player = Reload(id);

        var armor = NewArmor("Cursed Armor");
        armor.Curse();

        armor.Inventory = player.Inventory;
        player.Inventory.Items.Add(armor);

        Assert.AreEqual(0, armor.Id);
        Assert.IsTrue(armor.IsCursed());

        // Act
        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Armor>()
            .Single();

        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual("Cursed Armor", persisted.Name);
        Assert.IsTrue(persisted.IsCursed());

        Assert.AreEqual(
            saved.Inventory.Id,
            persisted.InventoryId);

        Assert.IsFalse(persisted.IsEquipped());
    }
    
    [TestMethod]
    public void SavePlayerState_ExistingWeaponBecomesCursed_PersistsCurse()
    {
        // Arrange
        var id = SeedPlayer(
            NewWeapon("Original Sword"));

        var player = Reload(id);

        var weapon = player.Inventory.Items
            .OfType<Weapon>()
            .Single();

        var weaponId = weapon.Id;

        Assert.IsTrue(weaponId > 0);
        Assert.IsFalse(weapon.IsCursed());

        weapon.Curse();

        // Act
        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Weapon>()
            .Single();

        Assert.AreEqual(weaponId, persisted.Id);
        Assert.AreEqual("Original Sword", persisted.Name);
        Assert.IsTrue(persisted.IsCursed());

        Assert.AreEqual(
            1,
            _context.Items.AsNoTracking()
                .Count(i => i.InventoryId == saved.Inventory.Id));
    }
    
    [TestMethod]
    public void SavePlayerState_ExistingArmorBecomesCursed_PersistsCurse()
    {
        // Arrange
        var id = SeedPlayer(
            NewArmor("Original Armor"));

        var player = Reload(id);

        var armor = player.Inventory.Items
            .OfType<Armor>()
            .Single();

        var armorId = armor.Id;

        Assert.IsTrue(armorId > 0);
        Assert.IsFalse(armor.IsCursed());

        armor.Curse();

        // Act
        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Armor>()
            .Single();

        Assert.AreEqual(armorId, persisted.Id);
        Assert.AreEqual("Original Armor", persisted.Name);
        Assert.IsTrue(persisted.IsCursed());

        Assert.AreEqual(
            1,
            _context.Items.AsNoTracking()
                .Count(i => i.InventoryId == saved.Inventory.Id));
    }
    
    [TestMethod]
    public void SavePlayerState_PurifiedWeapon_RemainsUncursedAfterReload()
    {
        // Arrange
        var cursedWeapon = NewWeapon("Cursed Sword");
        cursedWeapon.Curse();

        var id = SeedPlayer(cursedWeapon);
        var player = Reload(id);

        var weapon = player.Inventory.Items
            .OfType<Weapon>()
            .Single();

        var weaponId = weapon.Id;

        Assert.IsTrue(weapon.IsCursed());

        player.Inventory.Gold = 100M;

        // Act
        weapon.Purify();

        Assert.IsFalse(weapon.IsCursed());

        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Weapon>()
            .Single();

        Assert.AreEqual(weaponId, persisted.Id);
        Assert.AreEqual("Cursed Sword", persisted.Name);
        Assert.IsFalse(persisted.IsCursed());

        Assert.AreEqual(25M, persisted.Value);
        Assert.AreEqual(10, persisted.Durability);
        Assert.AreEqual(12, persisted.AttackPower);
    }
    
    [TestMethod]
    public void SavePlayerState_PurifiedArmor_RemainsUncursedAfterReload()
    {
        // Arrange
        var cursedArmor = NewArmor("Cursed Armor");
        cursedArmor.Curse();

        var id = SeedPlayer(cursedArmor);
        var player = Reload(id);

        var armor = player.Inventory.Items
            .OfType<Armor>()
            .Single();

        var armorId = armor.Id;

        Assert.IsTrue(armor.IsCursed());

        player.Inventory.Gold = 100M;

        // Act
        armor.Purify();

        Assert.IsFalse(armor.IsCursed());

        var saved = SaveAndReload(player);

        // Assert
        var persisted = saved.Inventory.Items
            .OfType<Armor>()
            .Single();

        Assert.AreEqual(armorId, persisted.Id);
        Assert.AreEqual("Cursed Armor", persisted.Name);
        Assert.IsFalse(persisted.IsCursed());

        Assert.AreEqual(30M, persisted.Value);
        Assert.AreEqual(10, persisted.Durability);
        Assert.AreEqual(8, persisted.DefensePower);
        Assert.AreEqual(4, persisted.Resistance);
    }
    
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SavePlayerState_PurifiedEquipment_PreservesGoldDeduction(
        bool isWeapon)
    {
        // Arrange
        Item item = isWeapon
            ? NewWeapon("Cursed Sword")
            : NewArmor("Cursed Armor");

        switch (item)
        {
            case Weapon weapon:
                weapon.Curse();
                break;

            case Armor armor:
                armor.Curse();
                break;
        }

        var id = SeedPlayer(item);
        var player = Reload(id);

        player.Inventory.Gold = 100.75M;

        var equipment = player.Inventory.Items.Single();
        var equipmentId = equipment.Id;

        // Act
        switch (equipment)
        {
            case Weapon weapon:
                Assert.IsTrue(weapon.IsCursed());
                weapon.Purify();
                break;

            case Armor armor:
                Assert.IsTrue(armor.IsCursed());
                armor.Purify();
                break;
        }

        // Weapon: 25 * 0.50 = 12.50 G.
        // Armor: 30 * 0.50 = 15.00 G.
        var expectedGold = isWeapon
            ? 88.25M
            : 85.75M;

        Assert.AreEqual(
            expectedGold,
            player.Inventory.Gold);

        var saved = SaveAndReload(player);

        // Assert
        Assert.AreEqual(
            expectedGold,
            saved.Inventory.Gold);

        var persisted = saved.Inventory.Items.Single();

        Assert.AreEqual(equipmentId, persisted.Id);

        switch (persisted)
        {
            case Weapon weapon:
                Assert.IsFalse(weapon.IsCursed());
                break;

            case Armor armor:
                Assert.IsFalse(armor.IsCursed());
                break;

            default:
                Assert.Fail("Unexpected persisted equipment type.");
                break;
        }
    }
    
    [TestMethod]
public void SavePlayerState_MixedCursedAndUncursedEquipment_PreservesIndividualStates()
{
    // Arrange
    var cursedWeapon = NewWeapon("Cursed Sword");
    var normalWeapon = NewWeapon("Normal Sword");

    var cursedArmor = NewArmor("Cursed Armor");
    var normalArmor = NewArmor("Normal Armor");

    cursedWeapon.Curse();
    cursedArmor.Curse();

    var id = SeedPlayer(
        cursedWeapon,
        normalWeapon,
        cursedArmor,
        normalArmor);

    var player = Reload(id);

    // Verify initial persisted states.
    Assert.IsTrue(
        player.Inventory.Items
            .OfType<Weapon>()
            .Single(w => w.Name == "Cursed Sword")
            .IsCursed());

    Assert.IsFalse(
        player.Inventory.Items
            .OfType<Weapon>()
            .Single(w => w.Name == "Normal Sword")
            .IsCursed());

    Assert.IsTrue(
        player.Inventory.Items
            .OfType<Armor>()
            .Single(a => a.Name == "Cursed Armor")
            .IsCursed());

    Assert.IsFalse(
        player.Inventory.Items
            .OfType<Armor>()
            .Single(a => a.Name == "Normal Armor")
            .IsCursed());

    // Reverse the curse states before saving again.
    player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Cursed Sword")
        .TargetCursed();

    player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Normal Sword")
        .Curse();

    player.Inventory.Items
        .OfType<Armor>()
        .Single(a => a.Name == "Cursed Armor")
        .TargetCursed();

    player.Inventory.Items
        .OfType<Armor>()
        .Single(a => a.Name == "Normal Armor")
        .Curse();

    var originalIds = player.Inventory.Items
        .Select(item => item.Id)
        .ToList();

    // Act
    var saved = SaveAndReload(player);

    // Assert
    Assert.AreEqual(4, saved.Inventory.Items.Count);

    Assert.IsFalse(
        saved.Inventory.Items
            .OfType<Weapon>()
            .Single(w => w.Name == "Cursed Sword")
            .IsCursed());

    Assert.IsTrue(
        saved.Inventory.Items
            .OfType<Weapon>()
            .Single(w => w.Name == "Normal Sword")
            .IsCursed());

    Assert.IsFalse(
        saved.Inventory.Items
            .OfType<Armor>()
            .Single(a => a.Name == "Cursed Armor")
            .IsCursed());

    Assert.IsTrue(
        saved.Inventory.Items
            .OfType<Armor>()
            .Single(a => a.Name == "Normal Armor")
            .IsCursed());

    CollectionAssert.AreEquivalent(
        originalIds,
        saved.Inventory.Items
            .Select(item => item.Id)
            .ToList());
}

[TestMethod]
public void SavePlayerState_EquippedCursedEquipment_PreservesEquipmentAndCurse()
{
    // Arrange
    var id = SeedPlayer(
        NewWeapon("Equipped Sword"),
        NewArmor("Equipped Armor"),
        NewWeapon("Spare Sword"),
        NewArmor("Spare Armor"));

    var player = _playerDao.GetPlayerByIdNoTracking(id);

    Assert.IsNotNull(player);

    var weapon = player.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Equipped Sword");

    var armor = player.Inventory.Items
        .OfType<Armor>()
        .Single(a => a.Name == "Equipped Armor");

    var weaponId = weapon.Id;
    var armorId = armor.Id;

    // Equip before applying curses so that the normal
    // equipment operation does not trigger the curse effect.
    player.Equip(weapon);
    player.Equip(armor);

    weapon.Curse();
    armor.Curse();

    Assert.IsTrue(weapon.IsEquipped());
    Assert.IsTrue(armor.IsEquipped());

    Assert.IsTrue(weapon.IsCursed());
    Assert.IsTrue(armor.IsCursed());

    var originalMaxHealth = player.MaxHealth;

    // Act
    _playerDao.SavePlayerState(player);

    _context.ChangeTracker.Clear();

    var saved = _playerDao.GetPlayerByIdNoTracking(id);

    // Assert
    Assert.IsNotNull(saved);

    var persistedWeapon = saved.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Id == weaponId);

    var persistedArmor = saved.Inventory.Items
        .OfType<Armor>()
        .Single(a => a.Id == armorId);

    Assert.IsTrue(persistedWeapon.IsEquipped());
    Assert.IsTrue(persistedArmor.IsEquipped());

    Assert.IsTrue(persistedWeapon.IsCursed());
    Assert.IsTrue(persistedArmor.IsCursed());

    // Verify runtime equipment reconstruction.
    Assert.AreEqual(2, saved.Equipment.Count);

    Assert.AreSame(
        persistedWeapon,
        saved.Equipment.OfType<Weapon>().Single());

    Assert.AreSame(
        persistedArmor,
        saved.Equipment.OfType<Armor>().Single());

    // Loading equipment must not trigger the curse effect.
    Assert.AreEqual(originalMaxHealth, saved.MaxHealth);

    // Unequipped items must remain unequipped and uncursed.
    var spareWeapon = saved.Inventory.Items
        .OfType<Weapon>()
        .Single(w => w.Name == "Spare Sword");

    var spareArmor = saved.Inventory.Items
        .OfType<Armor>()
        .Single(a => a.Name == "Spare Armor");

    Assert.IsFalse(spareWeapon.IsEquipped());
    Assert.IsFalse(spareWeapon.IsCursed());

    Assert.IsFalse(spareArmor.IsEquipped());
    Assert.IsFalse(spareArmor.IsCursed());
}

    [DataTestMethod]
    [DataRow("Weapon")]
    [DataRow("Armor")]
    [DataRow("Consumable")]
    [DataRow("Valuable")]
    public void SavePlayerState_NewItem_RepeatedSaveWithoutReload_PreservesDiscriminator(string itemType)
    {
        var playerId = SeedPlayer();
        var player = Reload(playerId);
        Item item = itemType switch
        {
            "Weapon" => NewWeapon("Discriminator Sword"),
            "Armor" => NewArmor("Discriminator Armor"),
            "Consumable" => new Consumable { Name = "Test Potion", Description = "Checkpoint potion", RequiredLevel = 1, Durability = 2, Power = 10, ConsumableType = ConsumableType.Health, Value = 5M, Weight = 1M },
            "Valuable" => new Valuable { Name = "Test Gem", Description = "Checkpoint gem", RequiredLevel = 1, Durability = 1, Value = 15M, Weight = 1M },
            _ => throw new ArgumentOutOfRangeException(nameof(itemType))
        };
        // A newly generated runtime item need not carry EF's discriminator.
        item.ItemType = null!;
        player.Inventory.AddItem(item);

        _playerDao.SavePlayerState(player);
        var itemId = item.Id;
        Assert.IsTrue(itemId > 0);
        Assert.AreEqual(itemType, item.ItemType);

        var firstRow = _context.Items.AsNoTracking().Single(i => i.InventoryId == player.Inventory.Id);
        Assert.AreEqual(itemId, firstRow.Id);
        Assert.AreEqual(itemType, firstRow.ItemType);
        Assert.AreEqual(item.GetType(), firstRow.GetType());

        // Save ordinary runtime mutations through the same object and DAO.
        item.Value += 3M;
        _playerDao.SavePlayerState(player);
        _playerDao.SavePlayerState(player);

        var saved = Reload(playerId);
        var persisted = saved.Inventory.Items.Single();
        Assert.AreEqual(itemId, item.Id);
        Assert.AreEqual(itemId, persisted.Id);
        Assert.AreEqual(itemType, persisted.ItemType);
        Assert.AreEqual(itemType, item.ItemType);
        Assert.AreEqual(item.GetType(), persisted.GetType());
        Assert.AreEqual(item.Value, persisted.Value);
        Assert.AreEqual(item.Name, persisted.Name);
        Assert.AreEqual(1, _context.Items.AsNoTracking().Count(i => i.InventoryId == player.Inventory.Id));
    }
}
