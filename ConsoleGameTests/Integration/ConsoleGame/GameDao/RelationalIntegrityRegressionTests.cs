using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

/// <summary>
/// Bypass EF relationship fix-up when testing database constraints, so a client-side
/// identity-map exception cannot accidentally satisfy a relational integrity test.
/// </summary>
[TestClass]
public class RelationalIntegrityRegressionTests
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

    private void RejectSql(FormattableString sql, int? extendedCode = null)
    {
        var exception = Assert.ThrowsException<SqliteException>(() => _context.Database.ExecuteSqlInterpolated(sql));
        Assert.AreEqual(19, exception.SqliteErrorCode); // SQLITE_CONSTRAINT
        if (extendedCode.HasValue)
            Assert.AreEqual(extendedCode.Value, exception.SqliteExtendedErrorCode);
        else
            StringAssert.Contains(exception.Message, "FOREIGN KEY constraint failed");
    }

    private Player SeedPlayer(string name = "Hero", params Item[] items)
    {
        var player = CreatePlayer(name, CreateArchetype(name + " Archetype", ArchetypeType.Martial), CreateInventory(100));
        player.Inventory.Items.AddRange(items);
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private Rune SeedRune(bool armor = false)
    {
        var rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, armor ? TestRuneType.Armor : TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();
        return rune;
    }

    private Ingredient SeedIngredient()
    {
        var ingredient = CreateIngredient("Claw", ComponentType.MonsterPart);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        return ingredient;
    }

    private (Recipe Recipe, Rune Rune, Ingredient Ingredient) SeedRecipe()
    {
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        var recipe = new Recipe { Name = "Recipe", RuneId = rune.Id };
        recipe.Ingredients.Add(new RecipeIngredient { IngredientId = ingredient.Id, Quantity = 2 });
        _context.Recipes.Add(recipe);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return (recipe, rune, ingredient);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Database_RecipeIngredientQuantityNotPositive_RejectsUpdate(int quantity)
    {
        var (recipe, _, ingredient) = SeedRecipe();

        RejectSql($"UPDATE RecipeIngredients SET Quantity = {quantity} WHERE RecipeId = {recipe.Id} AND IngredientId = {ingredient.Id}", 275);

        Assert.AreEqual(2, _context.RecipeIngredients.AsNoTracking().Single().Quantity);
    }

    [TestMethod]
    public void Database_DuplicateRecipeIngredient_RejectsSecondEntry()
    {
        var (recipe, _, ingredient) = SeedRecipe();

        RejectSql($"INSERT INTO RecipeIngredients (RecipeId, IngredientId, Quantity) VALUES ({recipe.Id}, {ingredient.Id}, {3})", 2067);

        Assert.AreEqual(1, _context.RecipeIngredients.Count());
        Assert.AreEqual(2, _context.RecipeIngredients.AsNoTracking().Single().Quantity);
    }

    [TestMethod]
    public void Database_DuplicateRecipeForRune_RejectsSecondDefinition()
    {
        var (_, rune, _) = SeedRecipe();

        RejectSql($"INSERT INTO Recipes (Name, RuneId) VALUES ({"Other recipe"}, {rune.Id})", 2067);

        Assert.AreEqual(1, _context.Recipes.Count());
    }

    [TestMethod]
    public void Database_DeleteReferencedRecipeRune_RestrictsDeletion()
    {
        var (recipe, rune, _) = SeedRecipe();

        RejectSql($"DELETE FROM Runes WHERE Id = {rune.Id}");

        Assert.IsTrue(_context.Runes.Any(r => r.Id == rune.Id));
        Assert.IsTrue(_context.Recipes.Any(r => r.Id == recipe.Id));
    }

    [TestMethod]
    public void Database_DeleteRecipe_CascadesRequirementsButPreservesDefinitions()
    {
        var (recipe, rune, ingredient) = SeedRecipe();

        Assert.AreEqual(1, _context.Database.ExecuteSqlInterpolated($"DELETE FROM Recipes WHERE Id = {recipe.Id}"));

        Assert.AreEqual(0, _context.Recipes.Count());
        Assert.AreEqual(0, _context.RecipeIngredients.Count());
        Assert.IsTrue(_context.Runes.Any(r => r.Id == rune.Id));
        Assert.IsTrue(_context.Ingredients.Any(i => i.Id == ingredient.Id));
    }

    [TestMethod]
    [DataRow("Recipe")]
    [DataRow("Drop")]
    [DataRow("Inventory")]
    public void Database_DeleteReferencedIngredient_RestrictsEveryDependentRelationship(string reference)
    {
        var ingredient = SeedIngredient();
        switch (reference)
        {
            case "Recipe":
                var rune = SeedRune();
                var recipe = new Recipe { Name = "Recipe", RuneId = rune.Id };
                recipe.Ingredients.Add(new RecipeIngredient { IngredientId = ingredient.Id, Quantity = 2 });
                _context.Recipes.Add(recipe);
                break;
            case "Drop":
                _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Low, ingredient, 10M));
                break;
            case "Inventory":
                var player = SeedPlayer();
                _context.InventoryIngredients.Add(new InventoryIngredient { InventoryId = player.Inventory.Id, IngredientId = ingredient.Id, Quantity = 2 });
                break;
            default:
                Assert.Fail("Unsupported fixture.");
                break;
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"DELETE FROM Ingredients WHERE Id = {ingredient.Id}");

        Assert.IsTrue(_context.Ingredients.Any(i => i.Id == ingredient.Id));
        Assert.AreEqual(1, reference switch
        {
            "Recipe" => _context.RecipeIngredients.Count(),
            "Drop" => _context.MonsterDrops.Count(),
            _ => _context.InventoryIngredients.Count()
        });
    }

    [TestMethod]
    public void Database_DeleteRuneOwnedByInventory_RestrictsDefinitionDeletion()
    {
        var player = SeedPlayer();
        var rune = SeedRune();
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"DELETE FROM Runes WHERE Id = {rune.Id}");

        Assert.AreEqual(1, _context.Runes.Count());
        Assert.AreEqual(2, _context.InventoryRunes.AsNoTracking().Single().Quantity);
    }

    [TestMethod]
    public void Database_DuplicateRuneStackKey_RejectsRepeatedKey()
    {
        var player = SeedPlayer();
        var rune = SeedRune();
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"INSERT INTO InventoryRunes (InventoryId, RuneId, Tier, Quantity) VALUES ({player.Inventory.Id}, {rune.Id}, {1}, {3})", 1555);

        Assert.AreEqual(1, _context.InventoryRunes.Count());
        Assert.AreEqual(2, _context.InventoryRunes.AsNoTracking().Single().Quantity);
    }

    [TestMethod]
    public void Database_DuplicateIngredientStackKey_RejectsRepeatedKey()
    {
        var player = SeedPlayer();
        var ingredient = SeedIngredient();
        _context.InventoryIngredients.Add(new InventoryIngredient { InventoryId = player.Inventory.Id, IngredientId = ingredient.Id, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"INSERT INTO InventoryIngredients (InventoryId, IngredientId, Quantity) VALUES ({player.Inventory.Id}, {ingredient.Id}, {3})", 1555);

        Assert.AreEqual(1, _context.InventoryIngredients.Count());
        Assert.AreEqual(2, _context.InventoryIngredients.AsNoTracking().Single().Quantity);
    }

    [TestMethod]
    public void Database_DuplicateMonsterDropKey_RejectsRepeatedKeyButAllowsDistinctThreat()
    {
        var ingredient = SeedIngredient();
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Low, ingredient, 10M));
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"INSERT INTO MonsterDrops (Element, ThreatLevel, IngredientId, DropRate) VALUES ({(int)ElementType.Fire}, {(int)ThreatLevel.Low}, {ingredient.Id}, {20M})", 1555);

        _context.MonsterDrops.Add(new MonsterDrop { Element = ElementType.Fire, ThreatLevel = ThreatLevel.High, IngredientId = ingredient.Id, DropRate = 20M });
        _context.SaveChanges();

        Assert.AreEqual(2, _context.MonsterDrops.Count());
    }

    [TestMethod]
    public void Database_SecondInventoryForSamePlayer_RejectsOneToOneViolation()
    {
        var player = SeedPlayer();
        _context.ChangeTracker.Clear();

        RejectSql($"INSERT INTO Inventories (PlayerId, Gold, Capacity) VALUES ({player.Id}, {10M}, {20M})", 2067);

        Assert.AreEqual(1, _context.Inventories.Count());
    }

    private (Player Player, Rune Rune, Item Weapon, Item Armor) SeedEquipment()
    {
        var weapon = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var armor = CreateItem("Armor", 1, 10, TestItemType.Armor);
        var player = SeedPlayer("Hero", weapon, armor);
        var rune = SeedRune();
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return (player, rune, weapon, armor);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Database_EquippedRuneWithoutExactlyOneOwner_RejectsRow(bool both)
    {
        var (player, rune, weapon, armor) = SeedEquipment();
        int? weaponId = both ? weapon.Id : null;
        int? armorId = both ? armor.Id : null;

        RejectSql($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId, ArmorId) VALUES ({player.Inventory.Id}, {rune.Id}, {1}, {weaponId}, {armorId})", 275);

        Assert.AreEqual(0, _context.EquippedRunes.Count());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Database_DuplicateAttachmentForSameEquipment_RejectsOneToOneViolation(bool armor)
    {
        var item = CreateItem("Equipment", 1, 10, armor ? TestItemType.Armor : TestItemType.Weapon);
        var player = SeedPlayer("Hero", item);
        var rune = SeedRune(armor);
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        int? weaponId = armor ? null : item.Id;
        int? armorId = armor ? item.Id : null;

        _context.Database.ExecuteSqlInterpolated($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId, ArmorId) VALUES ({player.Inventory.Id}, {rune.Id}, {1}, {weaponId}, {armorId})");
        RejectSql($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId, ArmorId) VALUES ({player.Inventory.Id}, {rune.Id}, {1}, {weaponId}, {armorId})", 2067);

        Assert.AreEqual(1, _context.EquippedRunes.Count());
    }

    [TestMethod]
    public void Database_EquippedRuneWithMissingCompositeStack_RejectsAttachment()
    {
        var (player, rune, weapon, _) = SeedEquipment();

        RejectSql($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId) VALUES ({player.Inventory.Id}, {rune.Id}, {2}, {weapon.Id})");

        Assert.AreEqual(0, _context.EquippedRunes.Count());
        Assert.AreEqual(1, _context.InventoryRunes.AsNoTracking().Single().Tier);
    }

    [TestMethod]
    public void Database_DirectDeleteRunedItemOrStack_RestrictsBothWithoutDaoCleanup()
    {
        var (player, rune, weapon, _) = SeedEquipment();
        _context.Database.ExecuteSqlInterpolated($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId) VALUES ({player.Inventory.Id}, {rune.Id}, {1}, {weapon.Id})");

        RejectSql($"DELETE FROM Items WHERE Id = {weapon.Id}");
        RejectSql($"DELETE FROM InventoryRunes WHERE InventoryId = {player.Inventory.Id} AND RuneId = {rune.Id} AND Tier = {1}");

        Assert.IsTrue(_context.Items.Any(i => i.Id == weapon.Id));
        Assert.AreEqual(2, _context.InventoryRunes.AsNoTracking().Single().Quantity);
        Assert.AreEqual(1, _context.EquippedRunes.Count());
    }

    [TestMethod]
    public void Database_DirectDeleteConnectedRoom_RestrictsWithoutDaoCleanup()
    {
        var entrance = CreateRoom("Entrance");
        var target = CreateRoom("Target");
        entrance.North = target;
        _context.Rooms.Add(entrance);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        RejectSql($"DELETE FROM Rooms WHERE Id = {target.Id}");

        Assert.AreEqual(2, _context.Rooms.Count());
        Assert.AreEqual(target.Id, _context.Rooms.AsNoTracking().Single(r => r.Id == entrance.Id).NorthId);
    }

    [TestMethod]
    public void DeleteArchetype_UnassignedDefinition_PreservesAssociatedSkills()
    {
        var archetype = CreateArchetype("Retired archetype", ArchetypeType.Martial);
        var skill = CreateSkill("Surviving skill", TestSkillType.Martial);
        archetype.Skills.Add(skill);
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        new ArchetypeDao(_context).DeleteArchetype(archetype);
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Archetypes.Any(a => a.Id == archetype.Id));
        Assert.IsNull(_context.Skills.AsNoTracking().Single(s => s.Id == skill.Id).ArchetypeId);
    }
}
