using System.Globalization;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class ItemManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private ItemManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = NewContext();
        _context.Database.EnsureCreated();

        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _management = new ItemManagement(_input.Object, _output.Object, new ItemDao(_context));
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    #region Creation

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Valuable)]
    [DataRow(ItemType.Consumable)]
    public void CreateItem_ByLevel_Confirmed_PersistsCorrectDiscriminatorAndStats(ItemType type)
    {
        var before = CountItems();
        SetupCreation(type, 1);
        SetupText("Enter item required level", "5");
        SetupSubtype(type);
        Confirm("creation of item [Integration Item]", true);

        _management.CreateItem();

        var item = LoadCreatedItem();
        Assert.AreEqual(type.ToString(), item.GetType().Name);
        Assert.AreEqual(type.ToString(), item.ItemType);
        Assert.AreEqual(5, item.RequiredLevel);
        Assert.AreEqual(1.25M, item.Weight);
        Assert.AreEqual("Integration description", item.Description);
        Assert.IsTrue(item.Value > 0M);
        Assert.IsTrue(item.Id > 0);
        Assert.IsFalse(item.IsCore);
        Assert.IsNull(item.InventoryId);
        Assert.IsNull(item.MonsterId);
        Assert.AreEqual(before + 1, CountItems());
        _input.Verify(i => i.ReadOptionalString("Enter item durability", null), Times.Never);

        switch (item)
        {
            case Weapon weapon:
                Assert.AreEqual(DamageType.Magical, weapon.DamageType);
                Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);
                Assert.IsTrue(weapon.AttackPower >= 30 && weapon.AttackPower < 45);
                break;
            case Armor armor:
                Assert.AreEqual(ArmorType.Chest, armor.ArmorType);
                Assert.AreEqual(Item.MAX_DURABILITY, armor.Durability);
                Assert.IsTrue(armor.DefensePower + armor.Resistance >= 25 && armor.DefensePower + armor.Resistance < 40);
                break;
            case Consumable consumable:
                Assert.AreEqual(ConsumableType.Health, consumable.ConsumableType);
                Assert.AreEqual(Consumable.MAX_USES, consumable.Durability);
                Assert.IsTrue(consumable.Power >= 15 && consumable.Power < 25);
                break;
            case Valuable:
                Assert.AreEqual(2, item.Durability);
                break;
        }
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Valuable)]
    [DataRow(ItemType.Consumable)]
    public void CreateItem_ByStats_Confirmed_PersistsEnteredAndInferredValues(ItemType type)
    {
        var before = CountItems();
        SetupManualCreation(type);
        Confirm("creation of item [Integration Item]", true);

        _management.CreateItem();

        var item = LoadCreatedItem();
        Assert.AreEqual(type.ToString(), item.ItemType);
        Assert.AreEqual(type.ToString(), item.GetType().Name);
        int expectedDurability = item switch
        {
            Weapon or Armor => Item.MAX_DURABILITY,
            Consumable => Consumable.MAX_USES,
            Valuable => item.RequiredLevel % 2 + 1,
            _ => throw new InvalidOperationException("Unexpected item type.")
        };

        Assert.AreEqual(expectedDurability, item.Durability);
        _input.Verify(i => i.ReadOptionalString("Enter item durability", null), Times.Never);
        Assert.AreEqual(0M, item.Weight);
        Assert.AreEqual(before + 1, CountItems());

        switch (item)
        {
            case Weapon weapon:
                Assert.AreEqual(30, weapon.AttackPower);
                Assert.AreEqual(4, weapon.RequiredLevel);
                Assert.AreEqual(DamageType.Magical, weapon.DamageType);
                Assert.IsTrue(weapon.Value > 0M);
                break;
            case Armor armor:
                Assert.AreEqual(0, armor.DefensePower);
                Assert.AreEqual(26, armor.Resistance);
                Assert.AreEqual(4, armor.RequiredLevel);
                Assert.AreEqual(ArmorType.Chest, armor.ArmorType);
                break;
            case Consumable consumable:
                Assert.AreEqual(20, consumable.Power);
                Assert.AreEqual(5, consumable.RequiredLevel);
                Assert.AreEqual(ConsumableType.Health, consumable.ConsumableType);
                break;
            case Valuable:
                Assert.AreEqual(100.25M, item.Value);
                Assert.IsTrue(item.RequiredLevel > 1);
                break;
        }
    }

    [TestMethod]
    public void CreateItem_ConfirmationDeclined_SubsequentSaveDoesNotCreateItem()
    {
        var before = CountItems();
        SetupManualCreation(ItemType.Weapon);
        Confirm("creation of item [Integration Item]", false);

        _management.CreateItem();

        Assert.AreEqual(before, CountItems());
        FlushUnrelatedWrite();
        Assert.AreEqual(before, CountItems());
        using var db = NewContext();
        Assert.IsFalse(db.Items.Any(i => i.Name == "Integration Item"));
        _input.Verify(i => i.ConfirmAction("creation of item [Integration Item]"), Times.Once);
    }

    [TestMethod]
    public void CreateItem_NumericInputCancelled_DoesNotCreateItem()
    {
        var before = CountItems();
        SetupManualCreation(ItemType.Weapon);
        SetupText("Enter item attack power", null);

        _management.CreateItem();

        _context.SaveChanges();
        Assert.AreEqual(before, CountItems());
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Editing and Persistence

    [TestMethod]
    public void EditItem_Confirmed_PersistsAllWeaponFieldsWithoutChangingIdentity()
    {
        var id = SeedWeapon();
        int before = CountItems();
        SetupEdit(id, 8, 1, 2, 3, 4, 5, 6, 7, 8);
        SetupWeaponEdits();
        Confirm(SavePrompt(id), true);

        _management.EditItem();

        var item = LoadWeapon(id);
        Assert.AreEqual(id, item.Id);
        Assert.AreEqual("Weapon", item.ItemType);
        Assert.AreEqual("Changed Sword", item.Name);
        Assert.AreEqual("Changed description", item.Description);
        Assert.AreEqual(5, item.RequiredLevel);
        Assert.AreEqual(100.25M, item.Value);
        Assert.AreEqual(40, item.Durability, "Definition edits must not repair or damage equipment.");
        _input.Verify(i => i.ReadOptionalString("Enter new durability", null), Times.Never);
        Assert.AreEqual(2.50M, item.Weight);
        Assert.AreEqual(DamageType.Hybrid, item.DamageType);
        Assert.AreEqual(40, item.AttackPower);
        Assert.IsNull(item.InventoryId);
        Assert.AreEqual(before, CountItems());
    }

    [TestMethod]
    public void EditItem_ConfirmedArmorChange_PersistsZeroDefenseAndNewSlot()
    {
        var armor = new Armor { Name = "Helmet", Description = "Original description", RequiredLevel = 2,
            Value = 20M, Weight = 1M, Durability = 40, DefensePower = 10, Resistance = 3, ArmorType = ArmorType.Head };
        _context.Items.Add(armor);
        _context.SaveChanges();
        int id = armor.Id;
        _context.ChangeTracker.Clear();

        SetupEdit(id, 9, 6, 7, 8, 9);
        _input.Setup(i => i.GetOptionalEnumChoice<ArmorType>("Select new armor type")).Returns(ArmorType.Arms);
        SetupText("Enter new defense power", "0");
        SetupText("Enter new resistance", "25");
        Confirm($"saving changes to item [Helmet] (ID: {id})", true);

        _management.EditItem();

        using var db = NewContext();
        var saved = db.Items.AsNoTracking().OfType<Armor>().Single(i => i.Id == id);
        Assert.AreEqual(ArmorType.Arms, saved.ArmorType);
        Assert.AreEqual(0, saved.DefensePower);
        Assert.AreEqual(25, saved.Resistance);
        Assert.AreEqual(40, saved.Durability);
    }

    [TestMethod]
    public void EditItem_ConfirmedZeroValueAndWeight_PreservesDurability()
    {
        var id = SeedWeapon();
        SetupEdit(id, 8, 4, 5, 8);
        SetupText("Enter new value", "0");
        SetupText("Enter new weight", "0");
        Confirm(SavePrompt(id), true);

        _management.EditItem();

        var saved = LoadWeapon(id);
        Assert.AreEqual(0M, saved.Value);
        Assert.AreEqual(0M, saved.Weight);
        Assert.AreEqual(40, saved.Durability);
        _input.Verify(i => i.ReadOptionalString("Enter new durability", null), Times.Never);
    }

    [TestMethod]
    public void EditItem_Cancelled_DoesNotPersistAnyChanges()
    {
        var id = SeedWeapon();
        var original = Snapshot(LoadWeapon(id));
        SetupEdit(id, 8, 1, 2, 3, 4, 5, 6, 7, 0);
        SetupWeaponEdits();
        Confirm(DiscardPrompt, true);

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void EditItem_Cancelled_SubsequentUnrelatedSaveDoesNotPersistChanges()
    {
        var id = SeedWeapon();
        var original = Snapshot(LoadWeapon(id));
        SetupEdit(id, 8, 1, 2, 3, 4, 5, 6, 7, 0);
        SetupWeaponEdits();
        Confirm(DiscardPrompt, true);

        _management.EditItem();

        // No tracker clear or reload on the original context before the subsequent write.
        FlushUnrelatedWrite();

        Assert.AreEqual(original, Snapshot(LoadWeapon(id)),
            "Abandoned edits must not leak into a later SaveChanges call.");
    }

    [TestMethod]
    public void EditItem_SaveDeclined_ThenDiscarded_DoesNotPersistChanges()
    {
        var id = SeedWeapon();
        var original = Snapshot(LoadWeapon(id));
        SetupEdit(id, 8, 1, 7, 8, 0);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(id), false);
        Confirm(DiscardPrompt, true);

        _management.EditItem();

        FlushUnrelatedWrite();
        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
        _input.Verify(i => i.ConfirmAction(SavePrompt(id)), Times.Once);
        _input.Verify(i => i.ConfirmAction(DiscardPrompt), Times.Once);
    }

    [TestMethod]
    public void EditItem_FieldCancelled_PreservesEarlierStagedValue()
    {
        var id = SeedWeapon();
        SetupEdit(id, 8, 1, 1, 8);
        _input.SetupSequence(i => i.ReadOptionalString("Enter new name", null))
            .Returns("Changed Sword").Returns((string?)null);
        Confirm(SavePrompt(id), true);

        _management.EditItem();

        Assert.AreEqual("Changed Sword", LoadWeapon(id).Name);
    }

    [TestMethod]
    public void EditItem_OwnedRunedWeapon_PreservesIdentityOwnerRuneAndFlags()
    {
        var graph = SeedRunedWeapon();
        int before = CountItems();
        SetupEdit(graph.ItemId, 8, 1, 7, 8);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(graph.ItemId), true);

        _management.EditItem();

        var saved = LoadWeapon(graph.ItemId);
        Assert.AreEqual("Changed Sword", saved.Name);
        Assert.AreEqual(40, saved.AttackPower);
        Assert.AreEqual(before, CountItems());
        AssertRunedOwnership(graph, saved);
    }

    [TestMethod]
    public void EditItem_OwnedRunedWeapon_Cancelled_PreservesGraphAfterUnrelatedSave()
    {
        var graph = SeedRunedWeapon();
        var original = Snapshot(LoadWeapon(graph.ItemId));
        SetupEdit(graph.ItemId, 8, 1, 7, 0);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(DiscardPrompt, true);

        _management.EditItem();

        FlushUnrelatedWrite();

        var saved = LoadWeapon(graph.ItemId);
        Assert.AreEqual(original, Snapshot(saved));
        AssertRunedOwnership(graph, saved);
    }

    [TestMethod]
    public void EditItem_DatabaseWriteFailure_RestoresStateAndDoesNotLeakOnLaterSave()
    {
        var id = SeedWeapon();
        var original = Snapshot(LoadWeapon(id));
        // Force an actual relational failure. The ItemDao is expected to clear its tracker.
        _context.Database.ExecuteSqlRaw("CREATE TRIGGER RejectItemEdit BEFORE UPDATE ON Items BEGIN SELECT RAISE(ABORT, 'Injected update failure'); END;");

        SetupEdit(id, 8, 1, 7, 8);
        Weapon? selected = null;
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), "Select item to edit",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                selected = (Weapon)items.Single(i => i.Id == id);
                return selected;
            });
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(id), true);

        var ex = Assert.ThrowsException<DbUpdateException>(() => _management.EditItem());

        Assert.IsNotNull(selected);
        Assert.AreEqual(original, Snapshot(selected));
        Assert.IsInstanceOfType<SqliteException>(ex.InnerException);
        StringAssert.Contains(ex.InnerException!.Message, "Injected update failure");
        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectItemEdit");
        FlushUnrelatedWrite();
        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void EditItem_ExistingConsumable_PreservesRemainingUses(int remainingUses)
    {
        var consumable = new Consumable
        {
            Name = "Used Potion", Description = "Original description", RequiredLevel = 2,
            Value = 10M, Weight = 1M, Durability = remainingUses,
            Power = 8, ConsumableType = ConsumableType.Health
        };
        _context.Items.Add(consumable);
        _context.SaveChanges();
        int id = consumable.Id;
        _context.ChangeTracker.Clear();

        SetupEdit(id, 7, 6, 7);
        SetupText("Enter new power", "20");
        Confirm($"saving changes to item [Used Potion] (ID: {id})", true);

        _management.EditItem();

        using var db = NewContext();
        var saved = db.Items.OfType<Consumable>().AsNoTracking().Single(i => i.Id == id);
        Assert.AreEqual(20, saved.Power);
        Assert.AreEqual(remainingUses, saved.Durability);
        Assert.AreEqual(ConsumableType.Health, saved.ConsumableType);
        _input.Verify(i => i.ReadOptionalString("Enter new durability", null), Times.Never);
    }

    [TestMethod]
    public void EditItem_ValuableLevelChanged_PreservesExistingDurability()
    {
        var valuable = new Valuable
        {
            Name = "Treasure", Description = "Original description", RequiredLevel = 5,
            Value = 100M, Weight = 1M, Durability = 2
        };
        _context.Items.Add(valuable);
        _context.SaveChanges();
        int id = valuable.Id;
        _context.ChangeTracker.Clear();

        SetupEdit(id, 6, 3, 6);
        SetupText("Enter new level", "6");
        Confirm($"saving changes to item [Treasure] (ID: {id})", true);

        _management.EditItem();

        using var db = NewContext();
        var saved = db.Items.OfType<Valuable>().AsNoTracking().Single(i => i.Id == id);
        Assert.AreEqual(6, saved.RequiredLevel);
        Assert.AreEqual(2, saved.Durability, "Editing a definition must not regenerate its durability.");
        Assert.AreEqual(100M, saved.Value);
    }

    [TestMethod]
    public void EditItem_EquippedArmor_RejectsSlotChange()
    {
        var player = CreatePlayer("Armor Owner", CreateArchetype("Armor Warrior", ArchetypeType.Martial), CreateInventory(100));
        player.MaxHealth = 100;
        var armor = new Armor
        {
            Name = "Helmet", Description = "Original description", RequiredLevel = 2,
            Value = 20M, Weight = 1M, Durability = 40,
            DefensePower = 10, Resistance = 3, ArmorType = ArmorType.Head
        };
        armor.Equip();
        player.Inventory.Items.Add(armor);
        _context.Players.Add(player);
        _context.SaveChanges();
        int id = armor.Id;
        _context.ChangeTracker.Clear();

        SetupEdit(id, 9, 6, 0);

        _management.EditItem();

        using var db = NewContext();
        var saved = db.Items.OfType<Armor>().AsNoTracking().Single(i => i.Id == id);
        Assert.AreEqual(ArmorType.Head, saved.ArmorType);
        Assert.IsTrue(saved.IsEquipped());
        Assert.AreEqual(40, saved.Durability);
        Assert.AreEqual(player.Inventory.Id, saved.InventoryId);
        _input.Verify(i => i.GetOptionalEnumChoice<ArmorType>("Select new armor type"), Times.Never);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        _output.Verify(o => o.WriteLine("Unequip this armor before changing its armor type.", ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void EditItem_OwnedWeaponWeightExceedsCapacity_RejectsAllStagedChanges()
    {
        var player = CreatePlayer("Weight Owner", CreateArchetype("Weight Warrior", ArchetypeType.Martial), CreateInventory(100));
        player.MaxHealth = 100;
        player.Inventory.Capacity = 10M;
        var weapon = NewWeapon();
        var other = NewWeapon("Heavy Sword");
        other.Weight = 8M;
        player.Inventory.Items.AddRange([weapon, other]);
        _context.Players.Add(player);
        _context.SaveChanges();
        int id = weapon.Id;
        _context.ChangeTracker.Clear();
        var original = Snapshot(LoadWeapon(id));

        SetupEdit(id, 8, 1, 5, 8);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new weight", "3");
        Confirm(SavePrompt(id), true);

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
        AssertNoPendingChanges();
        FlushUnrelatedWrite();
        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
        _output.Verify(o => o.WriteLine(It.Is<string>(message =>
            message.Contains("Item update failed:") && message.Contains("carrying capacity")), ConsoleColor.Red), Times.Once);
    }

    #endregion

    #region Deletion and Core Protection

    [TestMethod]
    public void DeleteItem_Confirmed_DeletesSelectedItemOnly()
    {
        var id = SeedWeapon();
        var unrelatedId = SeedWeapon("Other Sword");
        int before = CountItems();
        SetupSelection("delete", id);
        Confirm(DeletePrompt(id), true);

        _management.DeleteItem();

        using var db = NewContext();
        Assert.IsFalse(db.Items.Any(i => i.Id == id));
        Assert.IsTrue(db.Items.Any(i => i.Id == unrelatedId));
        Assert.AreEqual(before - 1, CountItems());
    }

    [TestMethod]
    public void DeleteItem_Cancelled_PreservesItem()
    {
        var id = SeedWeapon();
        var original = Snapshot(LoadWeapon(id));
        SetupSelection("delete", id);
        Confirm(DeletePrompt(id), false);

        _management.DeleteItem();

        FlushUnrelatedWrite();
        Assert.AreEqual(original, Snapshot(LoadWeapon(id)));
    }

    [TestMethod]
    public void DeleteItem_RunedWeapon_Confirmed_RemovesAttachedCopyButPreservesRemainingRune()
    {
        var graph = SeedRunedWeapon();
        SetupSelection("delete", graph.ItemId);
        Confirm(DeletePrompt(graph.ItemId), true);

        _management.DeleteItem();

        using var db = NewContext();
        Assert.IsFalse(db.Items.Any(i => i.Id == graph.ItemId));
        Assert.IsFalse(db.EquippedRunes.Any(e => e.WeaponId == graph.ItemId));
        var stack = db.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == graph.InventoryId && r.RuneId == graph.RuneId && r.Tier == 1);
        Assert.AreEqual(1, stack.Quantity, "Only the equipped copy should be destroyed.");
        Assert.IsTrue(db.Runes.Any(r => r.Id == graph.RuneId));
        Assert.IsTrue(db.Inventories.Any(i => i.Id == graph.InventoryId));
    }

    [TestMethod]
    public void DeleteItem_RunedWeapon_Declined_PreservesOwnershipAndRuneStack()
    {
        var graph = SeedRunedWeapon();
        SetupSelection("delete", graph.ItemId);
        Confirm(DeletePrompt(graph.ItemId), false);

        _management.DeleteItem();

        FlushUnrelatedWrite();
        AssertRunedOwnership(graph, LoadWeapon(graph.ItemId));
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementSelection_ExcludesCoreItems(string action)
    {
        var protectedId = SeedWeapon("Protected Sword", isCore: true);
        var editableId = SeedWeapon();
        var original = Snapshot(LoadWeapon(protectedId));

        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), $"Select item to {action}",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                Assert.IsFalse(items.Any(i => i.Id == protectedId));
                Assert.IsTrue(items.Any(i => i.Id == editableId));
                return null;
            });

        if (action == "edit")
            _management.EditItem();
        else
            _management.DeleteItem();

        _context.SaveChanges();
        Assert.AreEqual(original, Snapshot(LoadWeapon(protectedId)));
        Assert.IsTrue(LoadWeapon(protectedId).IsCore);
    }

    #endregion

    #region Helpers

    private const string DiscardPrompt = "discarding unsaved changes to [Sword]";
    private static string SavePrompt(int id) => $"saving changes to item [Sword] (ID: {id})";
    private static string DeletePrompt(int id) => $"deletion of item [Sword] (ID: {id})";
    private static string Format(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    private GameContext NewContext() => new(_options);

    private int CountItems()
    {
        using var db = NewContext();
        return db.Items.Count();
    }

    private Item LoadCreatedItem()
    {
        using var db = NewContext();
        return db.Items.AsNoTracking().Single(i => i.Name == "Integration Item");
    }

    private Weapon LoadWeapon(int id)
    {
        using var db = NewContext();
        return db.Items.OfType<Weapon>().AsNoTracking().Single(i => i.Id == id);
    }

    private static Weapon NewWeapon(string name = "Sword", bool isCore = false) => new()
    {
        Name = name, Description = "Original description", RequiredLevel = 2,
        Value = 20M, Weight = 1M, Durability = 40, AttackPower = 15, DamageType = DamageType.Martial, IsCore = isCore
    };

    private int SeedWeapon(string name = "Sword", bool isCore = false)
    {
        var item = NewWeapon(name, isCore);
        _context.Items.Add(item);
        _context.SaveChanges();
        int id = item.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private sealed record RuneGraph(int ItemId, int PlayerId, int InventoryId, int RuneId);

    private RuneGraph SeedRunedWeapon()
    {
        var player = CreatePlayer("Integration Hero", CreateArchetype("Integration Warrior", ArchetypeType.Martial), CreateInventory(100));
        player.MaxHealth = 100;
        player.Level = 2;
        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);
        weapon.Equip();
        weapon.Curse();

        var rune = new WeaponRune
        {
            Name = "Integration Fire Rune", RuneType = "WeaponRune", Element = ElementType.Fire,
            Rarity = RarityLevel.Common, Power = 2, Duration = 3
        };

        _context.Players.Add(player);
        _context.Runes.Add(rune);
        _context.SaveChanges();

        var stack = new InventoryRune
        {
            Inventory = player.Inventory, InventoryId = player.Inventory.Id,
            Rune = rune, RuneId = rune.Id, Tier = 1, Quantity = 2
        };

        player.Inventory.Runes.Add(stack);
        player.EquipRune(weapon, stack);
        _context.SaveChanges();
        var graph = new RuneGraph(weapon.Id, player.Id, player.Inventory.Id, rune.Id);

        _context.ChangeTracker.Clear();

        // Load the attachment into the actual editing context so a staged clone
        // cannot accidentally replace a tracked relationship without being detected.
        _context.Items.OfType<Weapon>()
            .Include(w => w.EquippedRune)
            .ThenInclude(e => e!.InventoryRune)
            .ThenInclude(r => r.Rune)
            .Single(w => w.Id == graph.ItemId);

        return graph;
    }

    private void AssertRunedOwnership(RuneGraph graph, Weapon weapon)
    {
        Assert.AreEqual(graph.ItemId, weapon.Id);
        Assert.AreEqual((int?)graph.InventoryId, weapon.InventoryId);
        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(weapon.IsCursed());

        using var db = NewContext();
        var attachment = db.EquippedRunes.AsNoTracking().Single(e => e.WeaponId == graph.ItemId);
        Assert.AreEqual(graph.InventoryId, attachment.InventoryId);
        Assert.AreEqual(graph.RuneId, attachment.RuneId);
        Assert.AreEqual(1, attachment.Tier);
        var stack = db.InventoryRunes.AsNoTracking().Single(r =>
            r.InventoryId == graph.InventoryId && r.RuneId == graph.RuneId && r.Tier == 1);
        Assert.AreEqual(2, stack.Quantity);
        Assert.IsTrue(db.Inventories.Any(i => i.Id == graph.InventoryId && i.PlayerId == graph.PlayerId));
    }

    private static (string Name, string Description, int Level, decimal Value, int Durability, decimal Weight, int Attack,
        DamageType Damage, int? OwnerId, bool IsCore) Snapshot(Weapon weapon) =>
        (weapon.Name, weapon.Description, weapon.RequiredLevel, weapon.Value, weapon.Durability,
            weapon.Weight, weapon.AttackPower, weapon.DamageType, weapon.InventoryId, weapon.IsCore);

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string prompt, bool value) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(value);

    private void SetupCreation(ItemType type, int method)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create")).Returns(type);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(method);
        SetupText("Enter item name", "Integration Item");
        SetupText("Enter item description", "Integration description");
        SetupText("Enter item weight", Format(1.25M));
    }

    private void SetupSubtype(ItemType type)
    {
        switch (type)
        {
            case ItemType.Weapon:
                _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select item damage type")).Returns(DamageType.Magical);
                break;
            case ItemType.Armor:
                _input.Setup(i => i.GetOptionalEnumChoice<ArmorType>("Select item armor type")).Returns(ArmorType.Chest);
                break;
            case ItemType.Consumable:
                _input.Setup(i => i.GetOptionalEnumChoice<ConsumableType>("Select item consumable type")).Returns(ConsumableType.Health);
                break;
        }
    }

    private void SetupManualCreation(ItemType type)
    {
        SetupCreation(type, 2);
        SetupText("Enter item weight", "0");
        SetupSubtype(type);

        switch (type)
        {
            case ItemType.Weapon:
                SetupText("Enter item attack power", "30");
                break;
            case ItemType.Armor:
                SetupText("Enter item defense power", "0");
                SetupText("Enter item resistance", "26");
                break;
            case ItemType.Consumable:
                SetupText("Enter item power", "20");
                break;
            case ItemType.Valuable:
                SetupText("Enter item value", Format(100.25M));
                break;
        }

    }

    private void SetupSelection(string action, int id) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), $"Select item to {action}",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
                items.Single(item => item.Id == id));

    private void SetupEdit(int id, int max, params int[] choices)
    {
        SetupSelection("edit", id);
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(max, true));
        foreach (var choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new ApplicationException("Unexpected additional edit input."));
    }

    private void SetupWeaponEdits()
    {
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new description", "Changed description");
        SetupText("Enter new level", "5");
        SetupText("Enter new value", Format(100.25M));
        SetupText("Enter new weight", Format(2.50M));
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns(DamageType.Hybrid);
        SetupText("Enter new attack power", "40");
    }

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted));
    }

    private void FlushUnrelatedWrite()
    {
        var unrelated = CreateArchetype("Unrelated Integration Archetype", ArchetypeType.Hybrid);
        new ArchetypeDao(_context).AddArchetype(unrelated);

        using var db = NewContext();
        Assert.IsTrue(db.Archetypes.Any(a => a.Id == unrelated.Id), "The unrelated database write must succeed.");
    }

    #endregion
}
