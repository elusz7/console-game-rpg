using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class DatabaseConstraintIntegrationTests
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

    private Player SeedPlayer()
    {
        var player = CreatePlayer("Hero", CreateArchetype("Warrior", ArchetypeType.Martial), CreateInventory(100));
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private void AssertDatabaseRejection(int extendedErrorCode)
    {
        var exception = Assert.ThrowsException<DbUpdateException>(() => _context.SaveChanges());
        Assert.IsInstanceOfType<SqliteException>(exception.InnerException);
        Assert.AreEqual(extendedErrorCode, ((SqliteException)exception.InnerException!).SqliteExtendedErrorCode);
        _context.ChangeTracker.Clear();
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(-1, 1)]
    [DataRow(1, 0)]
    [DataRow(1, 4)]
    public void SaveChanges_RuneStackOutsidePersistedBounds_RejectsRow(int quantity, int tier)
    {
        var player = SeedPlayer();
        var rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();

        _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Quantity = quantity, Tier = tier });

        AssertDatabaseRejection(275); // SQLITE_CONSTRAINT_CHECK
        Assert.AreEqual(0, _context.InventoryRunes.Count());
    }

    [TestMethod]
    public void SaveChanges_RuneStacksAtValidTierBounds_PersistsBoth()
    {
        var player = SeedPlayer();
        var rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();

        _context.InventoryRunes.AddRange(
            new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 1 },
            new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 3, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        CollectionAssert.AreEqual(new[] { 1, 3 }, _context.InventoryRunes.OrderBy(r => r.Tier).Select(r => r.Tier).ToArray());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void SaveChanges_NonpositiveIngredientQuantity_RejectsRow(int quantity)
    {
        var player = SeedPlayer();
        var ingredient = CreateIngredient("Claw", ComponentType.MonsterPart);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        _context.InventoryIngredients.Add(new InventoryIngredient { InventoryId = player.Inventory.Id, IngredientId = ingredient.Id, Quantity = quantity });

        AssertDatabaseRejection(275);
        Assert.AreEqual(0, _context.InventoryIngredients.Count());
    }

    [TestMethod]
    public void SaveChanges_PositiveIngredientQuantity_PersistsRow()
    {
        var player = SeedPlayer();
        var ingredient = CreateIngredient("Claw", ComponentType.MonsterPart);
        _context.InventoryIngredients.Add(new InventoryIngredient { Inventory = player.Inventory, Ingredient = ingredient, Quantity = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.AreEqual(1, _context.InventoryIngredients.Single().Quantity);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SaveChanges_NegativeInventoryBalanceOrCapacity_PreservesPreviousValues(bool changeGold)
    {
        var player = SeedPlayer();
        if (changeGold)
            player.Inventory.Gold = -0.01M;
        else
            player.Inventory.Capacity = -0.01M;

        AssertDatabaseRejection(275);
        var inventory = _context.Inventories.Single();
        Assert.AreEqual(100M, inventory.Gold);
        Assert.AreEqual(10M, inventory.Capacity);
    }

    [TestMethod]
    public void SaveChanges_ZeroGoldAndCapacity_AreAllowed()
    {
        var player = SeedPlayer();
        player.Inventory.Gold = 0M;
        player.Inventory.Capacity = 0M;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var inventory = _context.Inventories.Single();
        Assert.AreEqual(0M, inventory.Gold);
        Assert.AreEqual(0M, inventory.Capacity);
    }

    [TestMethod]
    [DataRow("Great Hall")]
    [DataRow("great hall")]
    public void SaveChanges_DuplicateRoomName_RejectsRow(string duplicate)
    {
        _context.Rooms.Add(new Room("Great Hall", "First room"));
        _context.SaveChanges();
        _context.Rooms.Add(new Room(duplicate, "Second room"));

        AssertDatabaseRejection(2067); // SQLITE_CONSTRAINT_UNIQUE
        Assert.AreEqual("First room", _context.Rooms.Single().Description);
    }

    [TestMethod]
    public void SaveChanges_DistinctRoomNames_AreAllowed()
    {
        _context.Rooms.AddRange(new Room("Hall", "First"), new Room("Garden", "Second"));
        _context.SaveChanges();

        Assert.AreEqual(2, _context.Rooms.Count());
    }

    [TestMethod]
    public void SaveChanges_DuplicateRuneDefinition_RejectsRowEvenWithDifferentName()
    {
        _context.Runes.Add(CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon));
        _context.SaveChanges();
        _context.Runes.Add(CreateRune("Another Fire Rune", 5, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon));

        AssertDatabaseRejection(2067);
        Assert.AreEqual(1, _context.Runes.Count());
    }

    [TestMethod]
    public void SaveChanges_RunesWithDistinctTypeElementOrRarity_AreAllowed()
    {
        _context.Runes.AddRange(
            CreateRune("Fire", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon),
            CreateRune("Fire Armor", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Armor),
            CreateRune("Ice", 2, ElementType.Ice, RarityLevel.Common, TestRuneType.Weapon),
            CreateRune("Rare Fire", 2, ElementType.Fire, RarityLevel.Rare, TestRuneType.Weapon));
        _context.SaveChanges();

        Assert.AreEqual(4, _context.Runes.Count());
    }

    [TestMethod]
    public void SaveChanges_DuplicateEssenceRarity_RejectsRow()
    {
        _context.Ingredients.Add(CreateIngredient("Common Essence", ComponentType.Essence, RarityLevel.Common));
        _context.SaveChanges();
        _context.Ingredients.Add(CreateIngredient("Other Essence", ComponentType.Essence, RarityLevel.Common));

        AssertDatabaseRejection(2067);
        Assert.AreEqual(1, _context.Ingredients.Count());
    }

    [TestMethod]
    public void SaveChanges_EssencesOfDifferentRarityAndOtherIngredients_AreAllowed()
    {
        _context.Ingredients.AddRange(
            CreateIngredient("Common Essence", ComponentType.Essence, RarityLevel.Common),
            CreateIngredient("Rare Essence", ComponentType.Essence, RarityLevel.Rare),
            CreateIngredient("Core One", ComponentType.Core, RarityLevel.Common),
            CreateIngredient("Core Two", ComponentType.Core, RarityLevel.Common),
            CreateIngredient("Unknown One", ComponentType.Essence),
            CreateIngredient("Unknown Two", ComponentType.Essence));
        _context.SaveChanges();

        Assert.AreEqual(6, _context.Ingredients.Count());
    }

    [TestMethod]
    public void SaveChanges_SkillWithBothOwners_RejectsRow()
    {
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var monster = CreateMonster("Monster", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        _context.AddRange(archetype, monster);
        _context.SaveChanges();

        var skill = CreateSkill("Shared Skill", TestSkillType.Martial);
        skill.ArchetypeId = archetype.Id;
        skill.MonsterId = monster.Id;
        _context.Skills.Add(skill);

        AssertDatabaseRejection(275);
        Assert.AreEqual(0, _context.Skills.Count());
    }

    [TestMethod]
    public void SaveChanges_UnassignedAndSingleOwnerSkills_AreAllowed()
    {
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var monster = CreateMonster("Monster", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var playerSkill = CreateSkill("Player Skill", TestSkillType.Martial);
        var monsterSkill = CreateSkill("Monster Skill", TestSkillType.Martial);
        playerSkill.Archetype = archetype;
        monsterSkill.Monster = monster;
        _context.Skills.AddRange(playerSkill, monsterSkill, CreateSkill("Unassigned", TestSkillType.Martial));
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.AreEqual(1, _context.Skills.Count(s => s.ArchetypeId != null && s.MonsterId == null));
        Assert.AreEqual(1, _context.Skills.Count(s => s.MonsterId != null && s.ArchetypeId == null));
        Assert.AreEqual(1, _context.Skills.Count(s => s.MonsterId == null && s.ArchetypeId == null));
    }

    [TestMethod]
    public void Model_RelationshipRequirednessAndDeletionRules_AreExplicit()
    {
        void Check<TEntity>(bool required, DeleteBehavior behavior, bool unique, params string[] properties)
        {
            var entity = _context.Model.FindEntityType(typeof(TEntity))!;
            var foreignKey = entity.GetForeignKeys().Single(f => f.Properties.Select(p => p.Name).SequenceEqual(properties));
            Assert.AreEqual(required, foreignKey.IsRequired, typeof(TEntity).Name);
            Assert.AreEqual(behavior, foreignKey.DeleteBehavior, typeof(TEntity).Name);
            Assert.AreEqual(unique, foreignKey.IsUnique, typeof(TEntity).Name);
        }

        Check<Player>(true, DeleteBehavior.Restrict, false, nameof(Player.ArchetypeId));
        Check<Player>(false, DeleteBehavior.SetNull, false, nameof(Player.RoomId));
        Check<Inventory>(true, DeleteBehavior.Cascade, true, nameof(Inventory.PlayerId));
        Check<Item>(false, DeleteBehavior.SetNull, false, nameof(Item.InventoryId));
        Check<Item>(false, DeleteBehavior.SetNull, true, nameof(Item.MonsterId));
        Check<Monster>(false, DeleteBehavior.SetNull, false, nameof(Monster.RoomId));
        Check<InventoryRune>(true, DeleteBehavior.Cascade, false, nameof(InventoryRune.InventoryId));
        Check<InventoryRune>(true, DeleteBehavior.Restrict, false, nameof(InventoryRune.RuneId));
        Check<InventoryIngredient>(true, DeleteBehavior.Cascade, false, nameof(InventoryIngredient.InventoryId));
        Check<InventoryIngredient>(true, DeleteBehavior.Restrict, false, nameof(InventoryIngredient.IngredientId));
        Check<Recipe>(true, DeleteBehavior.Restrict, true, nameof(Recipe.RuneId));
        Check<RecipeIngredient>(true, DeleteBehavior.Cascade, false, nameof(RecipeIngredient.RecipeId));
        Check<RecipeIngredient>(true, DeleteBehavior.Restrict, false, nameof(RecipeIngredient.IngredientId));
        Check<MonsterDrop>(true, DeleteBehavior.Restrict, false, nameof(MonsterDrop.IngredientId));
        Check<EquippedRune>(false, DeleteBehavior.NoAction, true, nameof(EquippedRune.ArmorId));
        Check<EquippedRune>(false, DeleteBehavior.NoAction, true, nameof(EquippedRune.WeaponId));
        Check<EquippedRune>(true, DeleteBehavior.Restrict, false, nameof(EquippedRune.InventoryId), nameof(EquippedRune.RuneId), nameof(EquippedRune.Tier));
        foreach (var direction in new[] { nameof(Room.NorthId), nameof(Room.SouthId), nameof(Room.EastId), nameof(Room.WestId) })
            Check<Room>(false, DeleteBehavior.Restrict, false, direction);
        Check<Skill>(false, DeleteBehavior.SetNull, false, nameof(Skill.ArchetypeId));
        Check<Skill>(false, DeleteBehavior.SetNull, false, nameof(Skill.MonsterId));
    }

    [TestMethod]
    public void Model_RuntimeFieldsRemainUnmapped()
    {
        var player = _context.Model.FindEntityType(typeof(Player))!;
        Assert.IsNull(player.FindProperty(nameof(Player.CurrentHealth)));
        Assert.IsNull(player.FindProperty(nameof(Player.DodgeChance)));
        Assert.IsNull(player.FindNavigation(nameof(Player.Equipment)));
        var skill = _context.Model.FindEntityType(typeof(Skill))!;
        Assert.IsNull(skill.FindProperty(nameof(Skill.ElapsedTime)));
        var room = _context.Model.FindEntityType(typeof(Room))!;
        Assert.AreEqual(Room.MaxNameLength, room.FindProperty(nameof(Room.Name))!.GetMaxLength());
    }

    [TestMethod]
    public void SqlServerModel_GeneratesExpectedConstraintAndIndexDefinitions()
    {
        // Generate DDL from the SQL Server model without connecting to an actual server.
        using var context = new GameContext(new DbContextOptionsBuilder<GameContext>()
            .UseSqlServer("Server=localhost;Database=Step15CModelOnly;Integrated Security=True;TrustServerCertificate=True").Options);
        var ddl = context.Database.GenerateCreateScript();

        StringAssert.Contains(ddl, "Latin1_General_100_CI_AS");
        StringAssert.Contains(ddl, "CK_Inventory_Gold_Nonnegative");
        StringAssert.Contains(ddl, "CK_Inventory_Capacity_Nonnegative");
        StringAssert.Contains(ddl, "CK_InventoryRune_Tier_Range");
        StringAssert.Contains(ddl, "CK_InventoryRune_Quantity_Positive");
        StringAssert.Contains(ddl, "CK_InventoryIngredient_Quantity_Positive");
        StringAssert.Contains(ddl, "CK_Skill_AtMostOneOwner");
        StringAssert.Contains(ddl, "IX_Rooms_Name");
        StringAssert.Contains(ddl, "IX_Runes_RuneType_Element_Rarity");
        StringAssert.Contains(ddl, "IX_Ingredients_EssenceRarity");
        StringAssert.Contains(ddl, "WHERE [ComponentType] = 1 AND [EssenceRarity] IS NOT NULL");
    }
}
