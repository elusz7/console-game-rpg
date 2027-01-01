using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.PlayerTests;

[TestClass]
public class PlayerCraftingQueryTests
{
    private static Player CreatePlayer() => new() { Inventory = new Inventory() };

    private static Ingredient CreateIngredient(int id, ComponentType type = ComponentType.Essence, RarityLevel? rarity = RarityLevel.Common) =>
        new() { Id = id, Name = $"Ingredient {id}", ComponentType = type, EssenceRarity = rarity };

    private static Recipe CreateRecipe(int id, params (Ingredient Ingredient, int Quantity)[] requirements) => new()
    {
        Id = id, Name = $"Recipe {id}",
        Ingredients = requirements.Select(r => new RecipeIngredient { IngredientId = r.Ingredient.Id, Ingredient = r.Ingredient, Quantity = r.Quantity }).ToList()
    };

    private static InventoryRune CreateRune(Player player, int id, int tier, int quantity, int equipped = 0, RarityLevel rarity = RarityLevel.Common)
    {
        var rune = new WeaponRune { Id = id, Name = $"Rune {id}", Rarity = rarity, Power = 2 };
        for (var i = 0; i < quantity; i++)
            player.AddRune(rune, tier);

        var entry = player.GetRune(id, tier)!;
        for (var i = 0; i < equipped; i++)
            entry.AddEquippedRune(new EquippedRune { InventoryRune = entry, RuneId = id, Tier = tier });

        return entry;
    }

    [TestMethod]
    public void GetCraftableRecipes_ExactQuantities_ReturnsOnlyFullyAffordableRecipes()
    {
        var player = CreatePlayer();
        var essence = CreateIngredient(1);
        var core = CreateIngredient(2, ComponentType.Core);
        var missing = CreateIngredient(3);
        player.AddIngredient(essence, 3);
        player.AddIngredient(core, 2);
        var eligible = CreateRecipe(1, (essence, 3), (core, 2));
        var insufficient = CreateRecipe(2, (essence, 4));
        var missingIngredient = CreateRecipe(3, (essence, 1), (missing, 1));
        var empty = CreateRecipe(4);

        CollectionAssert.AreEqual(new[] { eligible }, player.GetCraftableRecipes([eligible, insufficient, missingIngredient, empty]));
    }

    [TestMethod]
    public void GetCraftableRecipes_InventoryChange_ImmediatelyUpdatesEligibility()
    {
        var player = CreatePlayer();
        var ingredient = CreateIngredient(1);
        var recipe = CreateRecipe(1, (ingredient, 3));
        player.AddIngredient(ingredient, 2);
        Assert.AreEqual(0, player.GetCraftableRecipes([recipe]).Count);

        player.AddIngredient(ingredient, 1);
        CollectionAssert.AreEqual(new[] { recipe }, player.GetCraftableRecipes([recipe]));

        player.RemoveIngredient(player.GetEssence(ingredient.Id)!, 3);
        Assert.AreEqual(0, player.GetCraftableRecipes([recipe]).Count);
    }

    [TestMethod]
    public void GetCraftableRecipes_MatchesIngredientIdNotObjectReference()
    {
        var player = CreatePlayer();
        player.AddIngredient(CreateIngredient(1), 5);
        var recipe = CreateRecipe(1, (CreateIngredient(1), 5));
        CollectionAssert.AreEqual(new[] { recipe }, player.GetCraftableRecipes([recipe]));
    }

    [TestMethod]
    public void GetCraftableRecipes_EmptyInventoryOrRecipeList_ReturnsEmpty()
    {
        var player = CreatePlayer();
        Assert.AreEqual(0, player.GetCraftableRecipes([CreateRecipe(1, (CreateIngredient(1), 1))]).Count);
        Assert.AreEqual(0, player.GetCraftableRecipes([]).Count);
    }

    [TestMethod]
    public void GetFuseableRunes_FiltersByUnequippedQuantityAndMaximumRarity()
    {
        var player = CreatePlayer();
        var eligible = CreateRune(player, 1, 1, 4, equipped: 1);
        CreateRune(player, 2, 1, 3, equipped: 1);
        CreateRune(player, 3, 3, 3, rarity: RarityLevel.Mythic);
        var mythicTierTwo = CreateRune(player, 4, 2, 3, rarity: RarityLevel.Mythic);
        var legendaryTierThree = CreateRune(player, 5, 3, 3, rarity: RarityLevel.Legendary);

        CollectionAssert.AreEquivalent(new[] { eligible, mythicTierTwo, legendaryTierThree }, player.GetFuseableRunes());
    }

    [TestMethod]
    public void GetFuseableRunes_DifferentTiersAreNotCombined()
    {
        var player = CreatePlayer();
        CreateRune(player, 1, 1, 2);
        CreateRune(player, 1, 2, 2);
        Assert.AreEqual(0, player.GetFuseableRunes().Count);
    }

    [TestMethod]
    public void GetFuseableRunes_AddRemoveAndEquip_ImmediatelyUpdatesEligibility()
    {
        var player = CreatePlayer();
        var entry = CreateRune(player, 1, 1, 2);
        Assert.AreEqual(0, player.GetFuseableRunes().Count);

        player.AddRune(entry.Rune, entry.Tier);
        CollectionAssert.AreEqual(new[] { entry }, player.GetFuseableRunes());

        var equipped = new EquippedRune { InventoryRune = entry, RuneId = entry.RuneId, Tier = entry.Tier };
        entry.AddEquippedRune(equipped);
        Assert.AreEqual(0, player.GetFuseableRunes().Count);

        player.AddRune(entry.Rune, entry.Tier);
        CollectionAssert.AreEqual(new[] { entry }, player.GetFuseableRunes());

        player.RemoveRune(entry.RuneId, entry.Tier, 1);
        Assert.AreEqual(0, player.GetFuseableRunes().Count);
    }

    [TestMethod]
    public void GetDestroyableRunes_RequiresAtLeastOneUnequippedCopy()
    {
        var player = CreatePlayer();
        var one = CreateRune(player, 1, 1, 1);
        CreateRune(player, 2, 1, 2, equipped: 2);
        var mixed = CreateRune(player, 3, 2, 2, equipped: 1);
        var mythic = CreateRune(player, 4, 3, 1, rarity: RarityLevel.Mythic);

        CollectionAssert.AreEquivalent(new[] { one, mixed, mythic }, player.GetDestroyableRunes());
    }

    [TestMethod]
    public void GetDestroyableRunes_RemovingLastCopy_ImmediatelyExcludesEntry()
    {
        var player = CreatePlayer();
        var entry = CreateRune(player, 1, 1, 1);
        player.RemoveRune(entry.RuneId, entry.Tier, 1);
        Assert.AreEqual(0, player.GetDestroyableRunes().Count);
    }

    [TestMethod]
    public void GetTransmutableEssence_FiltersQuantityTypeAndRarity()
    {
        var player = CreatePlayer();
        player.AddIngredient(CreateIngredient(1), 4);
        player.AddIngredient(CreateIngredient(2), 5);
        player.AddIngredient(CreateIngredient(3, rarity: RarityLevel.Legendary), 10);
        player.AddIngredient(CreateIngredient(4, rarity: RarityLevel.Mythic), 10);
        player.AddIngredient(CreateIngredient(5, rarity: null), 10);
        player.AddIngredient(CreateIngredient(6, ComponentType.Core), 10);
        player.AddIngredient(CreateIngredient(7, ComponentType.MonsterPart), 10);

        CollectionAssert.AreEquivalent(new[] { 2, 3 }, player.GetTransmutableEssence().Select(i => i.IngredientId).ToArray());
    }

    [TestMethod]
    public void GetTransmutableEssence_QuantityChange_ImmediatelyUpdatesEligibility()
    {
        var player = CreatePlayer();
        var essence = CreateIngredient(1);
        player.AddIngredient(essence, 4);
        Assert.AreEqual(0, player.GetTransmutableEssence().Count);
        player.AddIngredient(essence, 1);
        var entry = player.GetEssence(essence.Id)!;
        CollectionAssert.AreEqual(new[] { entry }, player.GetTransmutableEssence());
        player.RemoveIngredient(entry, 5);
        Assert.AreEqual(0, player.GetTransmutableEssence().Count);
    }

    [TestMethod]
    public void CraftingQueries_EmptyInventory_ReturnsEmptyCollections()
    {
        var player = CreatePlayer();
        Assert.AreEqual(0, player.GetFuseableRunes().Count);
        Assert.AreEqual(0, player.GetDestroyableRunes().Count);
        Assert.AreEqual(0, player.GetTransmutableEssence().Count);
    }

    [TestMethod]
    public void CraftingQueries_DoNotConsumeOrModifyInventory()
    {
        var player = CreatePlayer();
        var ingredient = CreateIngredient(1);
        player.AddIngredient(ingredient, 5);
        var rune = CreateRune(player, 1, 1, 4, equipped: 1);
        var recipe = CreateRecipe(1, (ingredient, 5));

        player.GetCraftableRecipes([recipe]).Clear();
        player.GetFuseableRunes().Clear();
        player.GetDestroyableRunes().Clear();
        player.GetTransmutableEssence().Clear();

        Assert.AreEqual(5, player.GetEssence(ingredient.Id)!.Quantity);
        Assert.AreEqual(4, rune.Quantity);
        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreEqual(1, player.Inventory.Runes.Count);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);
    }
}
