using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class ItemDaoDefinitionTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private ItemDao _dao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        _context = new GameContext(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _dao = new ItemDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Creation

    [TestMethod]
    public void AddItem_UnsetDiscriminator_AssignsCorrectConcreteType()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 1M);
        weapon.ItemType = null!;

        _dao.AddItem(weapon);

        Assert.AreEqual(nameof(Weapon), ReloadItem(weapon.Id).ItemType);
    }

    [TestMethod]
    public void AddItem_WrongDiscriminator_RejectsCreation()
    {
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        item.ItemType = nameof(Armor);

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(item));
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void AddItem_InvalidDefinition_RejectsCreation()
    {
        var item = MakeItem("Sword", TestItemType.Weapon, -1M);

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(item));
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void AddItem_ConsumableAboveMaximumUses_RejectsCreation()
    {
        var item = MakePotion("Potion", ConsumableType.Health);
        item.Durability = Consumable.MAX_USES + 1;

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(item));
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void AddItem_NewOwnedItem_RejectsCreationWithoutTransferringOwnership()
    {
        var player = SeedPlayer(10M);
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        item.InventoryId = player.Inventory.Id;

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(item));
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void AddItem_EquippedOrCursedEquipment_RejectsCreation()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 1M);
        weapon.Equip();

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(weapon));

        weapon.Unequip();
        weapon.Curse();

        Assert.ThrowsException<InvalidOperationException>(() => _dao.AddItem(weapon));
        Assert.AreEqual(0, _context.Items.Count());
    }

    #endregion

    #region Definition updates

    [DataTestMethod]
    [DataRow(TestItemType.Weapon, 0)]
    [DataRow(TestItemType.Weapon, 12)]
    [DataRow(TestItemType.Armor, 9)]
    [DataRow(TestItemType.Consumable, 1)]
    [DataRow(TestItemType.Valuable, 2)]
    public void UpdateItem_ChangesDefinition_PreservesCurrentDurability(TestItemType type, int durability)
    {
        var item = MakeItem("Original", type, 1M);
        item.Durability = durability;

        // Seed existing runtime condition directly, not through creation.
        _context.Items.Add(item);
        _context.SaveChanges();

        item.Name = "Updated";
        item.Value = 25M;
        _dao.UpdateItem(item);

        var saved = ReloadItem(item.Id);
        Assert.AreEqual("Updated", saved.Name);
        Assert.AreEqual(25M, saved.Value);
        Assert.AreEqual(durability, saved.Durability);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateItem_ChangedDurability_RejectsEntireWrite(bool detached)
    {
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        item.Durability = 12;
        _dao.AddItem(item);
        int originalDurability = item.Durability;

        if (detached)
            _context.ChangeTracker.Clear();

        item.Durability = Item.MAX_DURABILITY;
        item.Name = "Rejected";

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(item));

        _context.SaveChanges();
        var saved = ReloadItem(item.Id);
        Assert.AreEqual("Sword", saved.Name);
        Assert.AreEqual(originalDurability, saved.Durability);
    }

    [TestMethod]
    public void UpdateItem_DetachedDefinition_UpdatesOnlyAllowedScalars()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 2M);
        _dao.AddItem(weapon);
        _context.ChangeTracker.Clear();

        weapon.Name = "Improved Sword";
        weapon.AttackPower = 35;
        weapon.DamageType = DamageType.Hybrid;
        weapon.Weight = 3M;

        _dao.UpdateItem(weapon);

        var saved = (Weapon)ReloadItem(weapon.Id);
        Assert.AreEqual("Improved Sword", saved.Name);
        Assert.AreEqual(35, saved.AttackPower);
        Assert.AreEqual(DamageType.Hybrid, saved.DamageType);
        Assert.AreEqual(3M, saved.Weight);
        Assert.AreEqual(weapon.Durability, saved.Durability);
    }

    [TestMethod]
    public void UpdateItem_NegativeWeight_RejectsEntireWrite()
    {
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        _dao.AddItem(item);
        item.Weight = -1M;
        item.Name = "Rejected";

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(item));

        _context.SaveChanges();
        var saved = ReloadItem(item.Id);
        Assert.AreEqual("Sword", saved.Name);
        Assert.AreEqual(1M, saved.Weight);
    }

    [TestMethod]
    public void UpdateItem_ConcreteTypeChange_RejectsReplacement()
    {
        var original = MakeItem("Sword", TestItemType.Weapon, 1M);
        _dao.AddItem(original);
        _context.ChangeTracker.Clear();

        var proposed = MakeItem("Armor", TestItemType.Armor, 1M);
        proposed.Id = original.Id;
        proposed.ItemType = nameof(Armor);

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(proposed));

        Assert.IsInstanceOfType(ReloadItem(original.Id), typeof(Weapon));
    }

    [TestMethod]
    public void UpdateItem_OwnershipChange_RejectsTransfer()
    {
        var player = SeedPlayer(10M);
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        _dao.AddItem(item);

        item.InventoryId = player.Inventory.Id;
        item.Name = "Rejected";

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(item));

        _context.SaveChanges();
        var saved = ReloadItem(item.Id);
        Assert.IsNull(saved.InventoryId);
        Assert.AreEqual("Sword", saved.Name);
    }

    [TestMethod]
    public void UpdateItem_EquippedStateChange_RejectsWrite()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 1M);
        _dao.AddItem(weapon);
        weapon.Equip();

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(weapon));

        Assert.IsFalse(((Weapon)ReloadItem(weapon.Id)).IsEquipped());
    }

    [TestMethod]
    public void UpdateItem_CurseStateChange_RejectsWrite()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 1M);
        _dao.AddItem(weapon);
        weapon.Curse();

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(weapon));

        Assert.IsFalse(((Weapon)ReloadItem(weapon.Id)).IsCursed());
    }

    [TestMethod]
    public void UpdateItem_EquippedArmorSlotChange_RejectsWrite()
    {
        var armor = (Armor)MakeItem("Helmet", TestItemType.Armor, 1M);
        armor.ArmorType = ArmorType.Head;
        armor.Equip();
        SeedPlayer(10M, armor);

        armor.ArmorType = ArmorType.Chest;

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(armor));

        var saved = (Armor)ReloadItem(armor.Id);
        Assert.AreEqual(ArmorType.Head, saved.ArmorType);
        Assert.IsTrue(saved.IsEquipped());
    }

    [TestMethod]
    public void UpdateItem_AnotherTrackedEntityModified_RejectsBothWrites()
    {
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        var other = MakeItem("Other", TestItemType.Weapon, 1M);
        _dao.AddItem(item);
        _dao.AddItem(other);

        item.Name = "Rejected target";
        other.Name = "Rejected other";

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(item));

        _context.SaveChanges();
        Assert.AreEqual("Sword", ReloadItem(item.Id).Name);
        Assert.AreEqual("Other", ReloadItem(other.Id).Name);
    }

    #endregion

    #region Inventory capacity

    [TestMethod]
    public void UpdateItem_OwnedEquipmentAtExactRemainingCapacity_PersistsChange()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 3M);
        SeedPlayer(10M, weapon, MakeItem("Armor", TestItemType.Armor, 4M));
        var inventoryId = weapon.InventoryId;

        weapon.Weight = 6M;
        _dao.UpdateItem(weapon);

        var saved = ReloadItem(weapon.Id);
        Assert.AreEqual(6M, saved.Weight);
        Assert.AreEqual(inventoryId, saved.InventoryId);
    }

    [TestMethod]
    public void UpdateItem_TrackedOwnedEquipmentAboveCapacity_RejectsEntireWrite()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 3M);
        SeedPlayer(10M, weapon, MakeItem("Armor", TestItemType.Armor, 4M));

        weapon.Weight = 6.01M;
        weapon.Name = "Rejected";

        Assert.ThrowsException<OverweightException>(() => _dao.UpdateItem(weapon));

        _context.SaveChanges();
        var saved = ReloadItem(weapon.Id);
        Assert.AreEqual(3M, saved.Weight);
        Assert.AreEqual("Sword", saved.Name);
    }

    [TestMethod]
    public void UpdateItem_DetachedOwnedEquipmentWithUnloadedInventory_UsesPersistedContents()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 3M);
        SeedPlayer(10M, weapon, MakeItem("Armor", TestItemType.Armor, 4M));
        _context.ChangeTracker.Clear();

        var detached = _context.Items.OfType<Weapon>().AsNoTracking().Single(w => w.Id == weapon.Id);
        Assert.IsNull(detached.Inventory);
        detached.Weight = 7M;

        Assert.ThrowsException<OverweightException>(() => _dao.UpdateItem(detached));
        Assert.AreEqual(3M, ReloadItem(weapon.Id).Weight);
    }

    [TestMethod]
    public void UpdateItem_ExistingOverweightInventory_AllowsWeightReduction()
    {
        var weapon = (Weapon)MakeItem("Sword", TestItemType.Weapon, 15M);
        var player = SeedPlayer(20M, weapon);
        player.Inventory.Capacity = 5M;
        _context.SaveChanges();

        weapon.Weight = 12M;
        _dao.UpdateItem(weapon);

        Assert.AreEqual(12M, ReloadItem(weapon.Id).Weight);
    }

    [TestMethod]
    public void UpdateItem_ConsumableTypeChangeToFullCategory_RejectsEntireWrite()
    {
        var potion = MakePotion("Health potion", ConsumableType.Health);
        SeedPlayer(0M, potion, MakePotion("Resource 1", ConsumableType.Resource),
            MakePotion("Resource 2", ConsumableType.Resource), MakePotion("Resource 3", ConsumableType.Resource));

        potion.ConsumableType = ConsumableType.Resource;
        potion.Power = 99;

        Assert.ThrowsException<ConsumableCapacityException>(() => _dao.UpdateItem(potion));

        var saved = (Consumable)ReloadItem(potion.Id);
        Assert.AreEqual(ConsumableType.Health, saved.ConsumableType);
        Assert.AreEqual(10, saved.Power);
    }

    [TestMethod]
    public void UpdateItem_ConsumableTypeChangeToAvailableCategory_PersistsChange()
    {
        var potion = MakePotion("Health potion", ConsumableType.Health);
        SeedPlayer(0M, potion, MakePotion("Resource 1", ConsumableType.Resource),
            MakePotion("Resource 2", ConsumableType.Resource));
        int remainingUses = potion.Durability;

        potion.ConsumableType = ConsumableType.Resource;
        _dao.UpdateItem(potion);

        var saved = (Consumable)ReloadItem(potion.Id);
        Assert.AreEqual(ConsumableType.Resource, saved.ConsumableType);
        Assert.AreEqual(remainingUses, saved.Durability);
    }

    #endregion

    #region Rune attachment preservation

    [TestMethod]
    public void UpdateItem_RunedAndEquippedWeapon_PreservesRuneAndRuntimeState()
    {
        var (weaponId, attachmentId) = SeedRunedWeapon();

        var weapon = _context.Items.OfType<Weapon>().Single(w => w.Id == weaponId);
        weapon.Name = "Updated Sword";
        weapon.AttackPower = 25;

        _dao.UpdateItem(weapon);

        var saved = (Weapon)ReloadItem(weaponId);
        Assert.AreEqual("Updated Sword", saved.Name);
        Assert.AreEqual(25, saved.AttackPower);
        Assert.AreEqual(3, saved.Durability);
        Assert.IsTrue(saved.IsEquipped());
        Assert.IsTrue(saved.IsCursed());
        Assert.AreEqual(attachmentId, _context.EquippedRunes.Single(e => e.WeaponId == weaponId).Id);
        Assert.AreEqual(2, _context.InventoryRunes.Single().Quantity);
    }

    [TestMethod]
    public void UpdateItem_RuneRemovalPending_RejectsDefinitionWriteAndPreservesAttachment()
    {
        var (weaponId, attachmentId) = SeedRunedWeapon();
        var weapon = _context.Items.OfType<Weapon>().Include(w => w.EquippedRune).Single(w => w.Id == weaponId);
        weapon.RemoveRune();
        weapon.Name = "Rejected";

        Assert.ThrowsException<InvalidOperationException>(() => _dao.UpdateItem(weapon));

        _context.SaveChanges();
        var saved = (Weapon)ReloadItem(weaponId);
        Assert.AreEqual("Runed Sword", saved.Name);
        Assert.AreEqual(attachmentId, _context.EquippedRunes.Single(e => e.WeaponId == weaponId).Id);
        Assert.AreEqual(2, _context.InventoryRunes.Single().Quantity);
    }

    #endregion

    private static Item MakeItem(string name, TestItemType type, decimal weight)
    {
        var item = CreateItem(name, 1, 10, type);
        item.Weight = weight;
        item.IsCore = false;
        return item;
    }

    private static Consumable MakePotion(string name, ConsumableType type)
    {
        var item = (Consumable)CreateItem(name, 1, 10, TestItemType.Consumable, consumable: type);
        item.IsCore = false;
        return item;
    }

    private Player SeedPlayer(decimal capacity, params Item[] items)
    {
        var inventory = CreateInventory(100);
        inventory.Capacity = capacity;
        // Trusted fixture setup allows existing runtime states.
        inventory.Items.AddRange(items);

        var player = CreatePlayer("Hero", CreateArchetype("Warrior", ArchetypeType.Martial), inventory);
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private (int WeaponId, int AttachmentId) SeedRunedWeapon()
    {
        var weapon = (Weapon)MakeItem("Runed Sword", TestItemType.Weapon, 1M);
        weapon.Durability = 3;
        weapon.Equip();
        weapon.Curse();
        var player = SeedPlayer(10M, weapon);

        var rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        var stack = new InventoryRune { Inventory = player.Inventory, Rune = rune, Tier = 1, Quantity = 2 };
        _context.InventoryRunes.Add(stack);
        _context.SaveChanges();

        var attachment = new EquippedRune
        {
            InventoryRune = stack,
            InventoryId = stack.InventoryId,
            RuneId = stack.RuneId,
            Tier = 1,
            Weapon = weapon
        };
        _context.EquippedRunes.Add(attachment);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        return (weapon.Id, attachment.Id);
    }

    private Item ReloadItem(int id)
    {
        _context.ChangeTracker.Clear();
        return _context.Items.Single(i => i.Id == id);
    }
}