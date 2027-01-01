using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class SaveFailureTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _dao = null!;
    private FailNextSaveInterceptor _failure = null!;
    private Rune _rune = null!;
    private Ingredient _ingredient = null!;

    private sealed class FailNextSaveInterceptor : SaveChangesInterceptor
    {
        public bool FailNext { get; set; }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new DbUpdateException("Injected checkpoint failure.");
            }

            return base.SavingChanges(eventData, result);
        }
    }

    private GameContext NewContext(bool injectFailure = false)
    {
        var builder = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection);
        if (injectFailure)
            builder.AddInterceptors(_failure);
        return new GameContext(builder.Options);
    }

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _failure = new FailNextSaveInterceptor();
        _context = NewContext(true);
        _context.Database.EnsureCreated();
        _dao = new PlayerDao(_context);

        _rune = new WeaponRune { Name = "Recovery Rune", RuneType = "WeaponRune", Element = ElementType.Fire, Rarity = RarityLevel.Common, Power = 2, Duration = 3 };
        _ingredient = new Ingredient { Name = "Recovery Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };
        _context.AddRange(_rune, _ingredient);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Player NewPlayer(string name)
    {
        var archetype = CreateArchetype($"{name} Archetype", ArchetypeType.Martial);
        archetype.Skills.Add(CreateSkill($"{name} Skill", TestSkillType.Martial));
        var player = new Player { Name = name, Archetype = archetype };
        player.Initialize();
        player.Inventory.Gold = 100M;
        player.Inventory.Capacity = 100M;
        return player;
    }

    private Player SeedPlayer(string name = "Recovery Hero")
    {
        var player = NewPlayer(name);
        _dao.AddPlayer(player);
        _context.ChangeTracker.Clear();
        return _dao.GetPlayerByIdNoTracking(player.Id)!;
    }

    private static Weapon NewWeapon() => new()
    {
        Name = "Recovery Blade", Description = "Test blade", RequiredLevel = 1,
        DamageType = DamageType.Martial, AttackPower = 10, Weight = 1M, Durability = 50, Value = 20M
    };

    private void ModifySession(Player player)
    {
        player.Level = 2;
        player.MaxHealth = 35;
        player.Inventory.Gold = 73.25M;
        player.Inventory.AddItem(NewWeapon());
        player.AddRune(_rune, 1);
        player.AddIngredient(_ingredient, 4);
    }

    // A separate context is essential: do not confuse pending tracked changes with committed rows.
    private void AssertOriginalState(int playerId)
    {
        using var verification = NewContext();
        var persisted = new PlayerDao(verification).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(1, persisted.Level);
        Assert.AreEqual(25, persisted.MaxHealth);
        Assert.AreEqual(100M, persisted.Inventory.Gold);
        Assert.AreEqual(0, persisted.Inventory.Items.Count);
        Assert.AreEqual(0, persisted.Inventory.Runes.Count);
        Assert.AreEqual(0, persisted.Inventory.Ingredients.Count);
    }

    private void AssertModifiedState(int playerId)
    {
        using var verification = NewContext();
        var persisted = new PlayerDao(verification).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(2, persisted.Level);
        Assert.AreEqual(35, persisted.MaxHealth);
        Assert.AreEqual(73.25M, persisted.Inventory.Gold);
        Assert.AreEqual(1, persisted.Inventory.Items.Count);
        Assert.AreEqual("Recovery Blade", persisted.Inventory.Items.Single().Name);
        Assert.AreEqual(1, persisted.Inventory.Runes.Count);
        Assert.AreEqual(_rune.Id, persisted.Inventory.Runes.Single().RuneId);
        Assert.AreEqual(1, persisted.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(1, persisted.Inventory.Ingredients.Count);
        Assert.AreEqual(_ingredient.Id, persisted.Inventory.Ingredients.Single().IngredientId);
        Assert.AreEqual(4, persisted.Inventory.Ingredients.Single().Quantity);
    }
    [TestMethod]
    public void SavePlayerState_SaveChangesFails_PreservesPersistedState()
    {
        var player = SeedPlayer();
        ModifySession(player);

        // Use a real relational constraint violation, not only an injected exception.
        player.AddIngredient(new Ingredient { Id = int.MaxValue, Name = "Unknown ingredient", ComponentType = ComponentType.Core }, 1);

        Assert.ThrowsException<DbUpdateException>(() => _dao.SavePlayerState(player));

        AssertOriginalState(player.Id);
        Assert.AreEqual(2, player.Level);
        Assert.AreEqual(73.25M, player.Inventory.Gold);
        Assert.AreEqual(1, player.Inventory.Items.Count);
        Assert.AreEqual(0, player.Inventory.Items.Single().Id);
    }

    [TestMethod]
    public void SavePlayerState_MissingRuneDefinition_DoesNotPersistPartialChanges()
    {
        var player = SeedPlayer();
        ModifySession(player);
        player.AddRune(new WeaponRune { Id = int.MaxValue, Name = "Missing rune", Power = 2 }, 1);

        Assert.ThrowsException<RuneNotFoundException>(() => _dao.SavePlayerState(player));

        AssertOriginalState(player.Id);
        Assert.AreEqual(73.25M, player.Inventory.Gold);
        Assert.AreEqual(2, player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void SavePlayerState_FailedSaveThenRetry_PersistsStateExactlyOnce()
    {
        var player = SeedPlayer();
        ModifySession(player);
        _failure.FailNext = true;

        Assert.ThrowsException<DbUpdateException>(() => _dao.SavePlayerState(player));
        AssertOriginalState(player.Id);

        // Retry the same runtime graph and DAO, without clearing the tracker.
        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        var itemId = player.Inventory.Items.Single().Id;
        Assert.IsTrue(itemId > 0);

        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        Assert.AreEqual(itemId, player.Inventory.Items.Single().Id);
    }

    [TestMethod]
    public void SavePlayerState_FailedSave_SubsequentUnrelatedSaveDoesNotPersistPartialChanges()
    {
        var player = SeedPlayer();
        var otherPlayer = SeedPlayer("Unrelated Hero");
        ModifySession(player);
        _failure.FailNext = true;

        Assert.ThrowsException<DbUpdateException>(() => _dao.SavePlayerState(player));
        AssertOriginalState(player.Id);

        otherPlayer.Inventory.Gold = 240M;
        _dao.SavePlayerState(otherPlayer);

        AssertOriginalState(player.Id);
        using var verification = NewContext();
        Assert.AreEqual(240M, new PlayerDao(verification).GetPlayerByIdNoTracking(otherPlayer.Id)!.Inventory.Gold);
    }

    [TestMethod]
    public void AddPlayer_SaveChangesFails_PreservesRuntimeArchetype()
    {
        var player = NewPlayer("Failed Creation");
        var runtime = player.Archetype;
        var skill = runtime.Skills.Single();
        var originalId = player.ArchetypeId;
        _failure.FailNext = true;

        Assert.ThrowsException<DbUpdateException>(() => _dao.AddPlayer(player));

        Assert.AreSame(runtime, player.Archetype);
        Assert.AreSame(skill, player.Archetype.Skills.Single());
        Assert.AreEqual(originalId, player.ArchetypeId);
        Assert.AreEqual(0, player.Id);
        using var verification = NewContext();
        Assert.IsFalse(verification.Players.Any(p => p.Name == player.Name));
        Assert.IsFalse(verification.Archetypes.Any(a => a.Name == runtime.Name));
        Assert.IsFalse(verification.Skills.Any(s => s.Name == skill.Name));
    }

    [TestMethod]
    public void AddPlayer_FailedSaveThenRetry_DoesNotDuplicateDefinitions()
    {
        var player = NewPlayer("Retry Creation");
        var archetypeName = player.Archetype.Name;
        var skillName = player.Archetype.Skills.Single().Name;
        _failure.FailNext = true;
        Assert.ThrowsException<DbUpdateException>(() => _dao.AddPlayer(player));

        _dao.AddPlayer(player);

        using var verification = NewContext();
        var definition = verification.Archetypes.Include(a => a.Skills).Single(a => a.Name == archetypeName);
        var persisted = verification.Players.Single(p => p.Name == player.Name);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);
        Assert.AreEqual(1, verification.Skills.Count(s => s.Name == skillName));
        Assert.AreEqual(skillName, definition.Skills.Single().Name);
        Assert.AreEqual(persisted.Id, player.Id);
        Assert.AreNotSame(definition, player.Archetype);
    }

    [TestMethod]
    public void SavePlayerState_MissingRuneThenRetry_PersistsCorrectedInventory()
    {
        var player = SeedPlayer();
        ModifySession(player);
        player.AddRune(new WeaponRune { Id = int.MaxValue, Name = "Missing rune", Power = 2 }, 1);

        Assert.ThrowsException<RuneNotFoundException>(() => _dao.SavePlayerState(player));
        AssertOriginalState(player.Id);

        // Correct only the invalid runtime stack; do not reload or reset the DAO.
        player.RemoveRune(int.MaxValue, 1, 1);
        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        var itemId = player.Inventory.Items.Single().Id;
        Assert.IsTrue(itemId > 0);

        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        using var verification = NewContext();
        Assert.AreEqual(itemId, verification.Items.AsNoTracking().Single(i => i.InventoryId == player.Inventory.Id).Id);
    }

    [TestMethod]
    public void SavePlayerState_DbConstraintFailureThenRetry_PersistsCorrectedState()
    {
        var player = SeedPlayer();
        ModifySession(player);
        player.AddIngredient(new Ingredient { Id = int.MaxValue, Name = "Unknown ingredient", ComponentType = ComponentType.Core }, 1);
        var invalidIngredient = player.Inventory.Ingredients.Single(i => i.IngredientId == int.MaxValue);

        var exception = Assert.ThrowsException<DbUpdateException>(() => _dao.SavePlayerState(player));
        Assert.IsInstanceOfType(exception.InnerException, typeof(SqliteException));
        Assert.AreEqual(787, ((SqliteException)exception.InnerException!).SqliteExtendedErrorCode, "Expected a SQLite foreign-key constraint failure.");
        AssertOriginalState(player.Id);

        // A zero-quantity stack should be ignored during persistence.
        player.RemoveIngredient(invalidIngredient, 1);
        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        var itemId = player.Inventory.Items.Single().Id;
        Assert.IsTrue(itemId > 0);

        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        using var verification = NewContext();
        Assert.AreEqual(itemId, verification.Items.AsNoTracking().Single(i => i.InventoryId == player.Inventory.Id).Id);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SavePlayerState_FailedSave_PreservesRuntimeItemAndRuneIds(bool useConstraintFailure)
    {
        var player = SeedPlayer();
        ModifySession(player);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        var stack = player.Inventory.Runes.Single();
        player.EquipRune(weapon, stack);
        var equippedRune = weapon.EquippedRune!;
        Assert.AreEqual(0, weapon.Id);
        Assert.AreEqual(0, equippedRune.Id);

        if (useConstraintFailure)
            player.AddIngredient(new Ingredient { Id = int.MaxValue, Name = "Unknown ingredient", ComponentType = ComponentType.Core }, 1);
        else
            _failure.FailNext = true;

        Assert.ThrowsException<DbUpdateException>(() => _dao.SavePlayerState(player));

        AssertOriginalState(player.Id);
        Assert.AreEqual(0, weapon.Id, "A failed save must not publish an uncommitted item identity.");
        Assert.AreEqual(0, equippedRune.Id, "A failed save must not publish an uncommitted rune identity.");
        Assert.AreSame(weapon, player.Inventory.Items.Single());
        Assert.AreSame(equippedRune, weapon.EquippedRune);
        Assert.AreSame(equippedRune, stack.EquippedRunes.Single());
        Assert.AreEqual(1, stack.Quantity);

        if (useConstraintFailure)
            player.RemoveIngredient(player.Inventory.Ingredients.Single(i => i.IngredientId == int.MaxValue), 1);

        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        Assert.IsTrue(weapon.Id > 0);
        Assert.IsTrue(equippedRune.Id > 0);
        var weaponId = weapon.Id;
        var runeRowId = equippedRune.Id;

        _dao.SavePlayerState(player);
        AssertModifiedState(player.Id);
        Assert.AreEqual(weaponId, weapon.Id);
        Assert.AreEqual(runeRowId, equippedRune.Id);

        using var verification = NewContext();
        var row = verification.EquippedRunes.AsNoTracking().Single(r => r.InventoryId == player.Inventory.Id);
        Assert.AreEqual(runeRowId, row.Id);
        Assert.AreEqual(weaponId, row.WeaponId);
        Assert.AreEqual(_rune.Id, row.RuneId);
        Assert.AreEqual(1, row.Tier);
    }
}
