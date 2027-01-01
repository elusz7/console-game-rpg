using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class AdministrativeDefinitionTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Definition Updates

    [TestMethod]
    public void UpdatePlayerDefinition_ValidChanges_PersistsEditableFields()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);
        var archetype = SeedArchetype("Mage", ArchetypeType.Magical);
        var proposed = new PlayerDefinitionValues("Renamed Hero", 90, 7, archetype.Id, 125.75M, 80.25M);

        _playerDao.UpdatePlayerDefinition(player.Id, original, proposed);

        Assert.AreEqual(proposed, ReadDefinition(player.Id));

        using var verification = NewContext();
        var saved = verification.Players.AsNoTracking().Include(p => p.Inventory).Single(p => p.Id == player.Id);
        Assert.AreEqual(player.Inventory.Id, saved.Inventory.Id);
        Assert.AreEqual(player.Id, saved.Inventory.PlayerId);
        Assert.AreEqual(original, PlayerDefinitionValues.From(player),
            "The detached caller's snapshot must not be mutated.");
    }

    [TestMethod]
    public void UpdatePlayerDefinition_ChangesArchetype_PreservesDefinitions()
    {
        var warrior = SeedArchetype("Warrior", ArchetypeType.Martial);
        var mage = SeedArchetype("Mage", ArchetypeType.Magical);
        var player = SeedPlayer(archetype: warrior);
        var other = SeedPlayer("Other Hero", warrior);
        var original = ReadDefinition(player.Id);

        using var before = NewContext();
        var definitions = before.Archetypes.AsNoTracking().ToDictionary(a => a.Id,
            a => (a.Name, a.AttackBonus, a.MagicBonus, a.DefenseBonus, a.ResistanceBonus, a.Speed,
                a.MaxResource, a.RecoveryRate, a.IsCore));

        var skills = before.Skills.AsNoTracking().ToDictionary(s => s.Id,
            s => (s.Name, s.ArchetypeId, s.Power, s.Cost, s.Cooldown, s.RequiredLevel, s.IsCore));

        _playerDao.UpdatePlayerDefinition(player.Id, original, original with { ArchetypeId = mage.Id, Level = 5 });

        using var verification = NewContext();
        var runtime = new PlayerDao(verification).GetPlayerByIdNoTracking(player.Id)!;
        var expected = mage.CreateRuntimeArchetype(5);
        Assert.AreEqual(mage.Id, runtime.ArchetypeId);
        Assert.AreEqual(5, runtime.Level);
        Assert.AreEqual(expected.MagicBonus, runtime.Archetype.MagicBonus);
        Assert.AreEqual(expected.MaxResource, runtime.Archetype.MaxResource);
        CollectionAssert.AreEquivalent(mage.Skills.Select(s => s.Name).ToArray(),
            runtime.Archetype.Skills.Select(s => s.Name).ToArray());
        Assert.AreEqual(warrior.Id, verification.Players.AsNoTracking().Single(p => p.Id == other.Id).ArchetypeId);

        var savedDefinitions = verification.Archetypes.AsNoTracking().ToList();
        var savedSkills = verification.Skills.AsNoTracking().ToList();
        Assert.AreEqual(definitions.Count, savedDefinitions.Count);
        Assert.AreEqual(skills.Count, savedSkills.Count);

        foreach (var a in savedDefinitions)
            Assert.AreEqual(definitions[a.Id], (a.Name, a.AttackBonus, a.MagicBonus, a.DefenseBonus, a.ResistanceBonus,
                a.Speed, a.MaxResource, a.RecoveryRate, a.IsCore));
        foreach (var s in savedSkills)
            Assert.AreEqual(skills[s.Id], (s.Name, s.ArchetypeId, s.Power, s.Cost, s.Cooldown, s.RequiredLevel, s.IsCore));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_LevelChange_DoesNotAwardGameplayRewards()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);

        _playerDao.UpdatePlayerDefinition(player.Id, original, original with { Level = 10 });

        Assert.AreEqual(original with { Level = 10 }, ReadDefinition(player.Id));
    }

    [DataTestMethod]
    [DataRow("empty-name")]
    [DataRow("whitespace-name")]
    [DataRow("zero-health")]
    [DataRow("negative-health")]
    [DataRow("zero-level")]
    [DataRow("excessive-level")]
    [DataRow("unsaved-archetype")]
    [DataRow("negative-gold")]
    [DataRow("gold-precision")]
    [DataRow("gold-overflow")]
    [DataRow("negative-capacity")]
    [DataRow("capacity-precision")]
    [DataRow("capacity-overflow")]
    public void UpdatePlayerDefinition_InvalidDefinition_RejectsWithoutChangingDatabase(string invalidField)
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);
        var draft = invalidField switch
        {
            "empty-name" => original with { Name = "" },
            "whitespace-name" => original with { Name = "    " },
            "zero-health" => original with { MaxHealth = 0 },
            "negative-health" => original with { MaxHealth = -1 },
            "zero-level" => original with { Level = 0 },
            "excessive-level" => original with { Level = PlayerDefinitionRules.MaximumAdministrativeLevel + 1 },
            "unsaved-archetype" => original with { ArchetypeId = 0 },
            "negative-gold" => original with { Gold = -1M },
            "gold-precision" => original with { Gold = 1.001M },
            "gold-overflow" => original with { Gold = PlayerDefinitionRules.MaximumStoredDecimal + 0.01M },
            "negative-capacity" => original with { Capacity = -1M },
            "capacity-precision" => original with { Capacity = 1.001M },
            "capacity-overflow" => original with { Capacity = PlayerDefinitionRules.MaximumStoredDecimal + 0.01M },
            _ => throw new ArgumentOutOfRangeException(nameof(invalidField))
        };

        Assert.ThrowsException<ArgumentException>(() => _playerDao.UpdatePlayerDefinition(player.Id, original, draft));

        Assert.AreEqual(original, ReadDefinition(player.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_MissingArchetype_RejectsUpdate()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);

        Assert.ThrowsException<InvalidOperationException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { ArchetypeId = int.MaxValue }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_MissingPlayer_ThrowsInvalidOperationException()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);

        Assert.ThrowsException<InvalidOperationException>(() =>
            _playerDao.UpdatePlayerDefinition(int.MaxValue, original, original with { Level = 2 }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void UpdatePlayerDefinition_InvalidPlayerId_ThrowsArgumentOutOfRangeException(int id)
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _playerDao.UpdatePlayerDefinition(id, original, original with { Level = 2 }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
    }

    #endregion

    #region Capacity Validation

    [TestMethod]
    public void UpdatePlayerDefinition_CapacityBelowCarryingWeight_RejectsUpdate()
    {
        var weapon = MakeWeapon("Heavy Sword", 25M);
        var player = SeedPlayer(items: [weapon]);
        var original = ReadDefinition(player.Id);

        Assert.ThrowsException<OverweightException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { Capacity = 24.99M, Gold = 1M }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
        using var verification = NewContext();
        Assert.AreEqual(player.Inventory.Id, verification.Items.Single(i => i.Id == weapon.Id).InventoryId);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_CapacityEqualToCarryingWeight_PersistsCapacity()
    {
        var player = SeedPlayer(items: [MakeWeapon("Heavy Sword", 25M)]);
        var original = ReadDefinition(player.Id);
        var proposed = original with { Capacity = 25M };

        _playerDao.UpdatePlayerDefinition(player.Id, original, proposed);

        Assert.AreEqual(proposed, ReadDefinition(player.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_CapacityBelowConsumableLimit_RejectsUpdate()
    {
        var items = Enumerable.Range(1, 5).Select(i =>
            CreateItem($"Health Potion {i}", 1, 5, TestItemType.Consumable, consumable: ConsumableType.Health)).ToArray();
        var player = SeedPlayer(items: items);
        var original = ReadDefinition(player.Id);

        Assert.ThrowsException<ConsumableCapacityException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { Capacity = 30M, MaxHealth = 99 }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
        using var verification = NewContext();
        Assert.AreEqual(5, verification.Items.Count(i => i.InventoryId == player.Inventory.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_CapacityIncrease_PersistsCapacity()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);
        var proposed = original with { Capacity = 100M };

        _playerDao.UpdatePlayerDefinition(player.Id, original, proposed);

        Assert.AreEqual(proposed, ReadDefinition(player.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_ItemsAddedAfterSnapshot_RevalidatesCapacity()
    {
        var player = SeedPlayer(items: [MakeWeapon("First Sword", 10M)]);
        var original = ReadDefinition(player.Id);

        // Simulate a committed inventory addition after the administration snapshot.
        using (var writer = NewContext())
        {
            var item = MakeWeapon("Second Sword", 20M);
            item.InventoryId = player.Inventory.Id;
            writer.Items.Add(item);
            writer.SaveChanges();
        }

        Assert.ThrowsException<OverweightException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { Capacity = 25M }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
        using var verification = NewContext();
        Assert.AreEqual(2, verification.Items.Count(i => i.InventoryId == player.Inventory.Id));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_UnchangedLegacyOverweightCapacity_AllowsUnrelatedScalarEdit()
    {
        // Existing legacy violations are not introduced or worsened.
        var player = SeedPlayer(items: [MakeWeapon("Legacy Heavy Sword", 60M)]);
        var original = ReadDefinition(player.Id);
        var proposed = original with { Name = "Renamed Hero" };

        _playerDao.UpdatePlayerDefinition(player.Id, original, proposed);

        Assert.AreEqual(proposed, ReadDefinition(player.Id));
    }

    #endregion

    #region Ownership and Progression Isolation

    [TestMethod]
    public void UpdatePlayerDefinition_PreservesInventoryItemsRunesIngredientsAndRoom()
    {
        var weapon = MakeWeapon("Rune Sword", 10M);
        weapon.Equip();
        weapon.Curse();
        var room = CreateRoom("Administration Test Room");
        _context.Rooms.Add(room);
        _context.SaveChanges();

        var player = SeedPlayer(roomId: room.Id, items: [weapon]);
        var stack = SeedStack(player.Inventory.Id, 3);
        var attachment = Attach(stack, weapon.Id);
        var ingredient = CreateIngredient("Fire Essence", ComponentType.Core);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        _context.InventoryIngredients.Add(new InventoryIngredient
        {
            InventoryId = player.Inventory.Id, IngredientId = ingredient.Id, Quantity = 5
        });
        _context.SaveChanges();

        var original = ReadDefinition(player.Id);

        _playerDao.UpdatePlayerDefinition(player.Id, original,
            original with { Name = "Renamed Hero", MaxHealth = 75, Level = 3, Gold = 20M, Capacity = 60M });

        using var verification = NewContext();
        var saved = verification.Players.AsNoTracking().Include(p => p.Inventory).Single(p => p.Id == player.Id);
        Assert.AreEqual(room.Id, saved.RoomId);
        Assert.AreEqual(player.Inventory.Id, saved.Inventory.Id);
        Assert.AreEqual(1, verification.Items.Count(i => i.InventoryId == player.Inventory.Id));

        var savedWeapon = verification.Items.OfType<Weapon>().AsNoTracking()
            .Include(w => w.EquippedRune).Single(w => w.Id == weapon.Id);
        Assert.AreEqual(player.Inventory.Id, savedWeapon.InventoryId);
        Assert.AreEqual(weapon.Name, savedWeapon.Name);
        Assert.AreEqual(weapon.Durability, savedWeapon.Durability);
        Assert.AreEqual(weapon.AttackPower, savedWeapon.AttackPower);
        Assert.AreEqual(weapon.Value, savedWeapon.Value);
        Assert.AreEqual(weapon.Weight, savedWeapon.Weight);
        Assert.IsTrue(savedWeapon.IsEquipped());
        Assert.IsTrue(savedWeapon.IsCursed());
        Assert.AreEqual(attachment.Id, savedWeapon.EquippedRune!.Id);

        var savedStack = verification.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == stack.RuneId);
        Assert.AreEqual(3, savedStack.Quantity);
        Assert.AreEqual(stack.Tier, savedStack.Tier);
        Assert.AreEqual(5, verification.InventoryIngredients.AsNoTracking()
            .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredient.Id).Quantity);
    }

    #endregion

    #region Persistence Boundaries

    [TestMethod]
    public void UpdatePlayerDefinition_StaleOriginalValues_RejectsUpdate()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);

        // Force a clean but stale tracked instance in the DAO's context.
        var tracked = _context.Players.Single(p => p.Id == player.Id);
        using (var writer = NewContext())
        {
            var current = writer.Players.Single(p => p.Id == player.Id);
            current.Name = "Updated Elsewhere";
            writer.SaveChanges();
        }

        Assert.AreEqual(original.Name, tracked.Name);
        Assert.ThrowsException<InvalidOperationException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { MaxHealth = 99 }));

        Assert.AreEqual(original with { Name = "Updated Elsewhere" }, ReadDefinition(player.Id));
        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
    }

    [TestMethod]
    public void UpdatePlayerDefinition_UnrelatedPendingChanges_RejectsWithoutCommittingOrDiscarding()
    {
        var player = SeedPlayer();
        var other = SeedPlayer("Other Hero");
        var original = ReadDefinition(player.Id);
        var otherOriginal = ReadDefinition(other.Id);
        var tracked = _context.Players.Single(p => p.Id == other.Id);
        tracked.Name = "Pending";

        Assert.ThrowsException<InvalidOperationException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, original with { MaxHealth = 99 }));

        Assert.AreEqual(original, ReadDefinition(player.Id));
        Assert.AreEqual(otherOriginal, ReadDefinition(other.Id));
        Assert.AreEqual("Pending", tracked.Name);
        Assert.AreEqual(EntityState.Modified, _context.Entry(tracked).State);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_DatabaseSaveFailure_RollsBackAndAllowsRetry()
    {
        var player = SeedPlayer();
        var original = ReadDefinition(player.Id);
        var proposed = original with { Name = "Renamed Hero", MaxHealth = 50, Gold = 20M, Capacity = 60M };

        // Force a real relational write failure while updating both entities.
        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectInventoryUpdate BEFORE UPDATE ON Inventories BEGIN SELECT RAISE(ABORT, 'Inventory update rejected'); END;");

        Assert.ThrowsException<DbUpdateException>(() =>
            _playerDao.UpdatePlayerDefinition(player.Id, original, proposed));

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.AreEqual(original, ReadDefinition(player.Id));

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectInventoryUpdate;");
        _playerDao.UpdatePlayerDefinition(player.Id, original, proposed);

        Assert.AreEqual(proposed, ReadDefinition(player.Id));
    }

    #endregion

    #region Deletion Regressions

    [TestMethod]
    public void DeletePlayer_UnrelatedPendingChanges_RejectsWithoutCommittingOrDiscarding()
    {
        var player = SeedPlayer();
        var other = SeedPlayer("Other Hero");
        var original = ReadDefinition(player.Id);
        var otherOriginal = ReadDefinition(other.Id);
        var tracked = _context.Players.Single(p => p.Id == other.Id);
        tracked.Name = "Pending";

        Assert.ThrowsException<InvalidOperationException>(() => _playerDao.DeletePlayer(player));

        Assert.AreEqual(original, ReadDefinition(player.Id));
        Assert.AreEqual(otherOriginal, ReadDefinition(other.Id));
        Assert.AreEqual("Pending", tracked.Name);
        Assert.AreEqual(EntityState.Modified, _context.Entry(tracked).State);
    }

    [TestMethod]
    public void DeletePlayer_WithCursedEquippedWeapon_PreservesCurseDurabilityAndDefinitions()
    {
        var weapon = MakeWeapon("Cursed Sword", 10M);
        weapon.Equip();
        weapon.Curse();
        weapon.Durability = 17;
        var room = CreateRoom("Player Room");
        _context.Rooms.Add(room);
        _context.SaveChanges();
        var archetype = SeedArchetype("Warrior", ArchetypeType.Martial);
        var player = SeedPlayer(archetype: archetype, roomId: room.Id, items: [weapon]);
        var skillIds = archetype.Skills.Select(s => s.Id).ToArray();

        _playerDao.DeletePlayer(player);

        using var verification = NewContext();
        Assert.IsFalse(verification.Players.Any(p => p.Id == player.Id));
        Assert.IsFalse(verification.Inventories.Any(i => i.Id == player.Inventory.Id));
        var released = verification.Items.OfType<Weapon>().AsNoTracking().Single(w => w.Id == weapon.Id);
        Assert.IsNull(released.InventoryId);
        Assert.IsFalse(released.IsEquipped());
        Assert.IsTrue(released.IsCursed());
        Assert.AreEqual(17, released.Durability);
        Assert.IsTrue(verification.Archetypes.Any(a => a.Id == archetype.Id));
        Assert.IsTrue(verification.Rooms.Any(r => r.Id == room.Id));
        CollectionAssert.AreEquivalent(skillIds, verification.Skills.AsNoTracking()
            .Where(s => s.ArchetypeId == archetype.Id).Select(s => s.Id).ToArray());
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeletePlayer_CrossInventoryRuneOwnership_RejectsDeletion(bool stackBelongsToDeletedPlayer)
    {
        var firstWeapon = MakeWeapon("First Sword", 10M);
        var secondWeapon = MakeWeapon("Second Sword", 10M);
        firstWeapon.Equip();
        secondWeapon.Equip();

        var first = SeedPlayer(items: [firstWeapon]);
        var second = SeedPlayer("Other Hero", items: [secondWeapon]);
        var stack = SeedStack(stackBelongsToDeletedPlayer ? first.Inventory.Id : second.Inventory.Id, 1);

        // Both foreign keys are valid independently, but the association
        // violates the domain's cross-inventory ownership invariant.
        int weaponId = stackBelongsToDeletedPlayer ? secondWeapon.Id : firstWeapon.Id;
        var attachment = Attach(stack, weaponId);

        Assert.ThrowsException<InvalidOperationException>(() => _playerDao.DeletePlayer(first));

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        using var verification = NewContext();
        Assert.IsTrue(verification.Players.Any(p => p.Id == first.Id));
        Assert.IsTrue(verification.Players.Any(p => p.Id == second.Id));
        Assert.AreEqual(first.Inventory.Id, verification.Items.Single(i => i.Id == firstWeapon.Id).InventoryId);
        Assert.AreEqual(second.Inventory.Id, verification.Items.Single(i => i.Id == secondWeapon.Id).InventoryId);
        Assert.IsTrue(verification.EquippedRunes.Any(e => e.Id == attachment.Id && e.WeaponId == weaponId));
        Assert.AreEqual(1, verification.InventoryRunes.Single(r =>
            r.InventoryId == stack.InventoryId && r.RuneId == stack.RuneId && r.Tier == stack.Tier).Quantity);
    }

    #endregion

    #region Helpers

    private GameContext NewContext() =>
        new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    // Use a separate context so verification cannot accidentally read uncommitted tracked changes.
    private PlayerDefinitionValues ReadDefinition(int playerId)
    {
        using var verification = NewContext();
        var player = verification.Players.AsNoTracking().Include(p => p.Inventory).Single(p => p.Id == playerId);
        return PlayerDefinitionValues.From(player);
    }

    private Archetype SeedArchetype(string name, ArchetypeType type)
    {
        var archetype = CreateArchetype(name, type);
        archetype.IsCore = true;
        var skill = CreateSkill($"{name} Strike", type == ArchetypeType.Magical ? TestSkillType.Magical : TestSkillType.Martial);
        skill.IsCore = true;
        archetype.Skills.Add(skill);
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();
        return archetype;
    }

    private Player SeedPlayer(string name = "Hero", Archetype? archetype = null, int? roomId = null, params Item[] items)
    {
        archetype ??= SeedArchetype($"{name} Archetype", ArchetypeType.Martial);
        var player = new Player
        {
            Name = name, Level = 1, MaxHealth = 25, ArchetypeId = archetype.Id, RoomId = roomId,
            Inventory = new Inventory { Gold = 100M, Capacity = 50M, Items = [.. items] }
        };

        // Seed directly to isolate administration from AddPlayer checkpoint behavior.
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return player;
    }

    private static Weapon MakeWeapon(string name, decimal weight)
    {
        var weapon = (Weapon)CreateItem(name, 1, 10, TestItemType.Weapon);
        weapon.Weight = weight;
        return weapon;
    }

    private InventoryRune SeedStack(int inventoryId, int quantity)
    {
        var rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();

        var stack = new InventoryRune { InventoryId = inventoryId, RuneId = rune.Id, Tier = 1, Quantity = quantity };
        _context.InventoryRunes.Add(stack);
        _context.SaveChanges();
        return stack;
    }

    private EquippedRune Attach(InventoryRune stack, int weaponId)
    {
        var attachment = new EquippedRune
        {
            InventoryId = stack.InventoryId, RuneId = stack.RuneId, Tier = stack.Tier, WeaponId = weaponId
        };
        _context.EquippedRunes.Add(attachment);
        _context.SaveChanges();
        return attachment;
    }

    #endregion
}