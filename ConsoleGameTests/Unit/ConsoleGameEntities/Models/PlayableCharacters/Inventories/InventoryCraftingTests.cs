using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.Inventories;

[TestClass]
public class InventoryCraftingTests
{
    private static Rune NewRune(int id = 1) => new WeaponRune { Id = id, Name = $"Rune {id}", Power = 2, Rarity = RarityLevel.Common };
    private static Ingredient NewIngredient(int id = 1) => new() { Id = id, Name = $"Ingredient {id}", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };

    private static InventoryRune AddStack(Inventory inventory, int quantity, int tier = 1)
    {
        var definition = NewRune();
        for (var i = 0; i < quantity; i++)
            inventory.AddRune(definition, tier);
        return inventory.Runes.Single();
    }

    [TestMethod]
    public void AddRune_SameIdAndTier_MergesExistingStack()
    {
        var inventory = new Inventory { Id = 7 };
        var definition = NewRune();
        inventory.AddRune(definition, 1);
        var stack = inventory.Runes.Single();
        inventory.AddRune(NewRune(), 1);

        Assert.AreSame(stack, inventory.Runes.Single());
        Assert.AreSame(definition, stack.Rune);
        Assert.AreSame(inventory, stack.Inventory);
        Assert.AreEqual(7, stack.InventoryId);
        Assert.AreEqual(2, stack.Quantity);
    }

    [TestMethod]
    public void AddRune_DifferentTierOrId_CreatesSeparateStacks()
    {
        var inventory = new Inventory();
        inventory.AddRune(NewRune(1), 1);
        inventory.AddRune(NewRune(1), 2);
        inventory.AddRune(NewRune(2), 1);

        Assert.AreEqual(3, inventory.Runes.Count);
        CollectionAssert.AreEquivalent(new[] { (1, 1), (1, 2), (2, 1) }, inventory.Runes.Select(r => (r.RuneId, r.Tier)).ToArray());
        Assert.IsTrue(inventory.Runes.All(r => r.Quantity == 1));
    }

    [TestMethod]
    public void AddRune_QuantityOverflow_PreservesExistingStack()
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 1);
        stack.Quantity = int.MaxValue;
        Assert.ThrowsException<OverflowException>(() => inventory.AddRune(stack.Rune, 1));
        Assert.AreSame(stack, inventory.Runes.Single());
        Assert.AreEqual(int.MaxValue, stack.Quantity);
    }

    [TestMethod]
    public void AddRune_InvalidArguments_DoNotModifyInventory()
    {
        var inventory = new Inventory();
        Assert.ThrowsException<ArgumentNullException>(() => inventory.AddRune(null!, 1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.AddRune(NewRune(), 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.AddRune(NewRune(), -1));
        Assert.AreEqual(0, inventory.Runes.Count);
    }

    [TestMethod]
    public void RemoveRune_OnlyUnequippedCopiesCanBeRemoved()
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 3);
        var equipped = new EquippedRune { RuneId = stack.RuneId, Tier = stack.Tier, InventoryRune = stack };
        stack.AddEquippedRune(equipped);

        Assert.ThrowsException<RuneQuantityException>(() => inventory.RemoveRune(1, 1, 3));
        Assert.AreEqual(3, stack.Quantity);
        inventory.RemoveRune(1, 1, 2);
        Assert.AreEqual(1, stack.Quantity);
        CollectionAssert.AreEqual(new[] { equipped }, stack.EquippedRunes);
        Assert.AreEqual(0, stack.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void RemoveRune_ExactQuantity_LeavesZeroQuantityRuntimeStack()
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 2);
        inventory.RemoveRune(1, 1, 2);
        Assert.AreSame(stack, inventory.Runes.Single());
        Assert.AreEqual(0, stack.Quantity);
    }

    [TestMethod]
    public void RemoveRune_InsufficientQuantity_PreservesStack()
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 1);
        Assert.ThrowsException<RuneQuantityException>(() => inventory.RemoveRune(1, 1, 2));
        Assert.AreEqual(1, stack.Quantity);
    }

    [TestMethod]
    public void RemoveRune_MissingIdOrTier_ThrowsWithoutModification()
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 2);
        Assert.ThrowsException<RuneNotFoundException>(() => inventory.RemoveRune(2, 1, 1));
        Assert.ThrowsException<RuneNotFoundException>(() => inventory.RemoveRune(1, 2, 1));
        Assert.AreEqual(2, stack.Quantity);
    }

    [DataTestMethod]
    [DataRow(0, 1, 1)]
    [DataRow(-1, 1, 1)]
    [DataRow(1, 0, 1)]
    [DataRow(1, -1, 1)]
    [DataRow(1, 1, 0)]
    [DataRow(1, 1, -1)]
    public void RemoveRune_InvalidArguments_DoNotModifyInventory(int id, int tier, int quantity)
    {
        var inventory = new Inventory();
        var stack = AddStack(inventory, 2);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.RemoveRune(id, tier, quantity));
        Assert.AreEqual(2, stack.Quantity);
    }

    [TestMethod]
    public void AddIngredient_SameId_MergesExistingRecord()
    {
        var inventory = new Inventory { Id = 7 };
        var definition = NewIngredient();
        inventory.AddIngredient(definition, 2);
        var entry = inventory.Ingredients.Single();
        inventory.AddIngredient(NewIngredient(), 3);
        Assert.AreSame(entry, inventory.Ingredients.Single());
        Assert.AreSame(definition, entry.Ingredient);
        Assert.AreSame(inventory, entry.Inventory);
        Assert.AreEqual(7, entry.InventoryId);
        Assert.AreEqual(5, entry.Quantity);
    }

    [TestMethod]
    public void AddIngredient_DifferentIds_CreateSeparateRecords()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(1), 2);
        inventory.AddIngredient(NewIngredient(2), 3);
        Assert.AreEqual(2, inventory.Ingredients.Count);
        Assert.AreEqual(2, inventory.Ingredients.Single(i => i.IngredientId == 1).Quantity);
        Assert.AreEqual(3, inventory.Ingredients.Single(i => i.IngredientId == 2).Quantity);
    }

    [TestMethod]
    public void AddIngredient_QuantityOverflow_PreservesExistingRecord()
    {
        var inventory = new Inventory();
        var ingredient = NewIngredient();
        inventory.AddIngredient(ingredient, int.MaxValue);
        Assert.ThrowsException<OverflowException>(() => inventory.AddIngredient(ingredient, 1));
        Assert.AreEqual(int.MaxValue, inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void AddIngredient_InvalidArguments_DoNotModifyInventory()
    {
        var inventory = new Inventory();
        Assert.ThrowsException<ArgumentNullException>(() => inventory.AddIngredient(null!, 1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.AddIngredient(NewIngredient(), 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.AddIngredient(NewIngredient(), -1));
        Assert.AreEqual(0, inventory.Ingredients.Count);
    }

    [TestMethod]
    public void RemoveIngredient_ExactQuantity_LeavesZeroQuantityRuntimeRecord()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(), 4);
        var ingredient = inventory.Ingredients.Single();
        inventory.RemoveIngredient(ingredient, 4);
        Assert.AreSame(ingredient, inventory.Ingredients.Single());
        Assert.AreEqual(0, ingredient.Quantity);
    }

    [TestMethod]
    public void RemoveIngredient_PartialQuantity_UpdatesOnlyMatchingEntry()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(1), 5);
        inventory.AddIngredient(NewIngredient(2), 6);
        inventory.RemoveIngredient(inventory.Ingredients.Single(i => i.IngredientId == 1), 2);
        Assert.AreEqual(3, inventory.Ingredients.Single(i => i.IngredientId == 1).Quantity);
        Assert.AreEqual(6, inventory.Ingredients.Single(i => i.IngredientId == 2).Quantity);
    }

    [TestMethod]
    public void RemoveIngredient_InsufficientQuantity_PreservesEntry()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(), 2);
        var entry = inventory.Ingredients.Single();
        Assert.ThrowsException<IngredientQuantityException>(() => inventory.RemoveIngredient(entry, 3));
        Assert.AreEqual(2, entry.Quantity);
    }

    [TestMethod]
    public void RemoveIngredient_MissingIngredient_ThrowsWithoutModification()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(), 2);
        var missing = new InventoryIngredient { IngredientId = 2, Ingredient = NewIngredient(2), Quantity = 1 };
        Assert.ThrowsException<IngredientNotFoundException>(() => inventory.RemoveIngredient(missing, 1));
        Assert.AreEqual(2, inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void RemoveIngredient_InvalidArguments_DoNotModifyInventory()
    {
        var inventory = new Inventory();
        inventory.AddIngredient(NewIngredient(), 2);
        var entry = inventory.Ingredients.Single();
        Assert.ThrowsException<ArgumentNullException>(() => inventory.RemoveIngredient(null!, 1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.RemoveIngredient(entry, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => inventory.RemoveIngredient(entry, -1));
        Assert.AreEqual(2, entry.Quantity);
    }

}
