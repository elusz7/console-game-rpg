using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class RelationshipDeletionTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = new GameContext(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Player SeedPlayer(string name, Archetype? archetype = null, params Item[] items)
    {
        var player = CreatePlayer(name, archetype ?? CreateArchetype($"{name} Archetype", ArchetypeType.Martial), CreateInventory(100));
        foreach (var item in items)
            player.Inventory.Items.Add(item);

        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private InventoryRune SeedStack(Player player, bool armor, int quantity)
    {
        var rune = CreateRune(armor ? "Armor Rune" : "Weapon Rune", 2, ElementType.Fire, RarityLevel.Common,
            armor ? TestRuneType.Armor : TestRuneType.Weapon);
        var stack = new InventoryRune { Inventory = player.Inventory, Rune = rune, Tier = 1, Quantity = quantity };
        _context.InventoryRunes.Add(stack);
        _context.SaveChanges();
        return stack;
    }

    private void Attach(InventoryRune stack, Item item)
    {
        var attachment = new EquippedRune
        {
            InventoryRune = stack,
            InventoryId = stack.InventoryId,
            RuneId = stack.RuneId,
            Tier = stack.Tier,
            Weapon = item as Weapon,
            Armor = item as Armor
        };
        _context.EquippedRunes.Add(attachment);
        _context.SaveChanges();
    }

    [TestMethod]
    public void DeleteArchetype_AssignedToPlayer_RejectsDeletionAndPreservesGraph()
    {
        var player = SeedPlayer("Hero");
        var archetypeId = player.ArchetypeId;
        var playerId = player.Id;
        var inventoryId = player.Inventory.Id;
        _context.ChangeTracker.Clear();

        var archetype = _context.Archetypes.AsNoTracking().Single(a => a.Id == archetypeId);
        Assert.ThrowsException<InvalidOperationException>(() => new ArchetypeDao(_context).DeleteArchetype(archetype));

        _context.ChangeTracker.Clear();
        Assert.IsTrue(_context.Archetypes.Any(a => a.Id == archetypeId));
        Assert.IsTrue(_context.Players.Any(p => p.Id == playerId && p.ArchetypeId == archetypeId));
        Assert.IsTrue(_context.Inventories.Any(i => i.Id == inventoryId));
    }

    [TestMethod]
    public void SaveChanges_DeleteReferencedArchetype_DatabaseRestrictsDeletion()
    {
        var player = SeedPlayer("Hero");
        var archetypeId = player.ArchetypeId;
        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Do not track the dependent player: verify the database FK itself.
        var archetype = _context.Archetypes.Single(a => a.Id == archetypeId);
        _context.Archetypes.Remove(archetype);
        Assert.ThrowsException<DbUpdateException>(() => _context.SaveChanges());

        _context.ChangeTracker.Clear();
        Assert.IsTrue(_context.Players.Any(p => p.Id == playerId));
        Assert.IsTrue(_context.Archetypes.Any(a => a.Id == archetypeId));
    }

    [TestMethod]
    public void DeletePlayer_WithRunedWeaponAndArmor_PreservesItemsAndDefinitions()
    {
        var weapon = (Weapon)CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var armor = (Armor)CreateItem("Armor", 1, 10, TestItemType.Armor);
        weapon.Equip();
        armor.Equip();
        var player = SeedPlayer("Hero", null, weapon, armor);
        var other = SeedPlayer("Other Hero", player.Archetype);
        var weaponStack = SeedStack(player, false, 2);
        var armorStack = SeedStack(player, true, 1);
        Attach(weaponStack, weapon);
        Attach(armorStack, armor);
        var otherWeapon = (Weapon)CreateItem("Other Sword", 1, 10, TestItemType.Weapon);
        other.Inventory.Items.Add(otherWeapon);
        var otherStack = new InventoryRune { Inventory = other.Inventory, Rune = weaponStack.Rune, Tier = 1, Quantity = 1 };
        _context.InventoryRunes.Add(otherStack);
        _context.SaveChanges();
        Attach(otherStack, otherWeapon);

        var inventoryId = player.Inventory.Id;
        var otherInventoryId = other.Inventory.Id;
        var runeIds = new[] { weaponStack.RuneId, armorStack.RuneId };
        _context.ChangeTracker.Clear();

        new PlayerDao(_context).DeletePlayer(player);
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Players.Any(p => p.Id == player.Id));
        Assert.IsFalse(_context.Inventories.Any(i => i.Id == inventoryId));
        Assert.IsFalse(_context.InventoryRunes.Any(r => r.InventoryId == inventoryId));
        Assert.IsFalse(_context.EquippedRunes.Any(e => e.InventoryId == inventoryId));
        Assert.AreEqual(2, _context.Runes.Count(r => runeIds.Contains(r.Id)));
        var savedWeapon = _context.Items.OfType<Weapon>().Include(w => w.EquippedRune).Single(w => w.Id == weapon.Id);
        var savedArmor = _context.Items.OfType<Armor>().Include(a => a.EquippedRune).Single(a => a.Id == armor.Id);
        Assert.IsNull(savedWeapon.InventoryId);
        Assert.IsNull(savedArmor.InventoryId);
        Assert.IsNull(savedWeapon.EquippedRune);
        Assert.IsNull(savedArmor.EquippedRune);
        Assert.IsFalse(savedWeapon.IsEquipped());
        Assert.IsFalse(savedArmor.IsEquipped());
        Assert.IsTrue(_context.Players.Any(p => p.Id == other.Id));
        Assert.AreEqual(1, _context.InventoryRunes.Single(r => r.InventoryId == otherInventoryId).Quantity);
        Assert.IsTrue(_context.EquippedRunes.Any(e => e.InventoryId == otherInventoryId && e.WeaponId == otherWeapon.Id));
    }

    [TestMethod]
    public void DeletePlayer_DatabaseFailure_RollsBackEquipmentAndOwnershipCleanup()
    {
        var item = (Weapon)CreateItem("Sword", 1, 10, TestItemType.Weapon);
        item.Equip();
        var player = SeedPlayer("Hero", null, item);
        var stack = SeedStack(player, false, 2);
        Attach(stack, item);
        var inventoryId = player.Inventory.Id;
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("CREATE TRIGGER RejectPlayerDelete BEFORE DELETE ON Players BEGIN SELECT RAISE(ABORT, 'Delete rejected'); END;");

        Assert.ThrowsException<DbUpdateException>(() => new PlayerDao(_context).DeletePlayer(player));

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.IsTrue(_context.Players.Any(p => p.Id == player.Id));
        Assert.AreEqual(2, _context.InventoryRunes.Single(r => r.InventoryId == inventoryId).Quantity);
        Assert.IsTrue(_context.EquippedRunes.Any(e => e.WeaponId == item.Id));
        var saved = _context.Items.OfType<Weapon>().Single(w => w.Id == item.Id);
        Assert.AreEqual(inventoryId, saved.InventoryId);
        Assert.IsTrue(saved.IsEquipped());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteItem_LastEquippedRuneCopy_DeletesAttachmentAndStackButPreservesDefinition(bool armor)
    {
        var item = CreateItem("Equipment", 1, 10, armor ? TestItemType.Armor : TestItemType.Weapon);
        var player = SeedPlayer("Hero", null, item);
        var stack = SeedStack(player, armor, 1);
        Attach(stack, item);
        var inventoryId = player.Inventory.Id;
        var runeId = stack.RuneId;
        _context.ChangeTracker.Clear();

        new ItemDao(_context).DeleteItem(item);
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Items.Any(i => i.Id == item.Id));
        Assert.IsFalse(_context.EquippedRunes.Any(e => e.InventoryId == inventoryId));
        Assert.IsFalse(_context.InventoryRunes.Any(r => r.InventoryId == inventoryId));
        Assert.IsTrue(_context.Runes.Any(r => r.Id == runeId));
        Assert.AreEqual(100M, _context.Inventories.Single(i => i.Id == inventoryId).Gold);
    }

    [TestMethod]
    public void DeleteItem_SharedRuneStack_ConsumesOnlyDeletedEquipmentCopy()
    {
        var first = CreateItem("First sword", 1, 10, TestItemType.Weapon);
        var second = CreateItem("Second sword", 1, 10, TestItemType.Weapon);
        var player = SeedPlayer("Hero", null, first, second);
        var stack = SeedStack(player, false, 3);
        Attach(stack, first);
        Attach(stack, second);
        var inventoryId = player.Inventory.Id;
        _context.ChangeTracker.Clear();

        new ItemDao(_context).DeleteItem(first);
        _context.ChangeTracker.Clear();

        var remaining = _context.InventoryRunes.Include(r => r.EquippedRunes).Single(r => r.InventoryId == inventoryId);
        Assert.AreEqual(2, remaining.Quantity);
        Assert.AreEqual(1, remaining.EquippedRunes.Count);
        Assert.AreEqual(second.Id, remaining.EquippedRunes.Single().WeaponId);
        Assert.IsFalse(_context.Items.Any(i => i.Id == first.Id));
        Assert.IsTrue(_context.Items.Any(i => i.Id == second.Id));
    }

    [TestMethod]
    public void DeleteItem_DatabaseFailure_RollsBackRuneConsumption()
    {
        var item = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var player = SeedPlayer("Hero", null, item);
        var stack = SeedStack(player, false, 2);
        Attach(stack, item);
        var inventoryId = player.Inventory.Id;
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("CREATE TRIGGER RejectItemDelete BEFORE DELETE ON Items BEGIN SELECT RAISE(ABORT, 'Delete rejected'); END;");

        Assert.ThrowsException<DbUpdateException>(() => new ItemDao(_context).DeleteItem(item));

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.IsTrue(_context.Items.Any(i => i.Id == item.Id));
        Assert.AreEqual(2, _context.InventoryRunes.Single(r => r.InventoryId == inventoryId).Quantity);
        Assert.IsTrue(_context.EquippedRunes.Any(e => e.WeaponId == item.Id));
    }

    private (Room Entrance, Room Bridge, Room Far, Room Branch) SeedMap()
    {
        var entrance = CreateRoom("Entrance");
        entrance.IsCore = true;
        var bridge = CreateRoom("Bridge");
        var far = CreateRoom("Far");
        var branch = CreateRoom("Branch");
        _context.Rooms.AddRange(entrance, bridge, far, branch);
        _context.SaveChanges();
        entrance.North = bridge;
        bridge.South = entrance;
        bridge.North = far;
        far.South = bridge;
        entrance.East = branch;
        branch.West = entrance;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return (entrance, bridge, far, branch);
    }

    [TestMethod]
    public void DeleteRoom_ConnectedBridge_UnlinksAndPreservesSurvivingRooms()
    {
        var (entrance, bridge, far, branch) = SeedMap();

        var disconnected = new RoomDao(_context).DeleteRoom(bridge);
        CollectionAssert.AreEqual(new[] { far.Id }, disconnected.Select(r => r.Id).ToArray());
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Rooms.Any(r => r.Id == bridge.Id));
        var actualEntrance = _context.Rooms.Single(r => r.Id == entrance.Id);
        var actualFar = _context.Rooms.Single(r => r.Id == far.Id);
        var actualBranch = _context.Rooms.Single(r => r.Id == branch.Id);
        Assert.IsNull(actualEntrance.NorthId);
        Assert.AreEqual(branch.Id, actualEntrance.EastId);
        Assert.IsNull(actualFar.SouthId);
        Assert.AreEqual(entrance.Id, actualBranch.WestId);
    }

    [TestMethod]
    public void DeleteRoom_OneWayIncomingLink_ClearsLinkAndPreservesPlayer()
    {
        var entrance = CreateRoom("Entrance");
        var target = CreateRoom("Target");
        _context.Rooms.AddRange(entrance, target);
        _context.SaveChanges();
        entrance.North = target;
        var player = SeedPlayer("Hero");
        player.CurrentRoom = target;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        new RoomDao(_context).DeleteRoom(target);
        _context.ChangeTracker.Clear();

        Assert.IsNull(_context.Rooms.Single(r => r.Id == entrance.Id).NorthId);
        Assert.IsNull(_context.Players.Single(p => p.Id == player.Id).RoomId);
    }

    [TestMethod]
    public void DeleteRoom_DatabaseFailure_RollsBackConnectionCleanup()
    {
        var (entrance, bridge, far, _) = SeedMap();
        _context.Database.ExecuteSqlRaw("CREATE TRIGGER RejectRoomDelete BEFORE DELETE ON Rooms BEGIN SELECT RAISE(ABORT, 'Delete rejected'); END;");

        Assert.ThrowsException<DbUpdateException>(() => new RoomDao(_context).DeleteRoom(bridge));

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.AreEqual(bridge.Id, _context.Rooms.Single(r => r.Id == entrance.Id).NorthId);
        Assert.AreEqual(bridge.Id, _context.Rooms.Single(r => r.Id == far.Id).SouthId);
        Assert.IsTrue(_context.Rooms.Any(r => r.Id == bridge.Id));
    }

    [TestMethod]
    public void DeleteRoom_EntranceNotMarkedCore_StillRejectsDeletion()
    {
        var entrance = CreateRoom("Entrance");
        entrance.IsCore = false;
        _context.Rooms.Add(entrance);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.ThrowsException<InvalidOperationException>(() => new RoomDao(_context).DeleteRoom(entrance));
        Assert.IsTrue(_context.Rooms.Any(r => r.Id == entrance.Id));
    }
}
