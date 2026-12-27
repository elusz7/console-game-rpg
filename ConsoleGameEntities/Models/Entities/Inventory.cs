using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;

namespace ConsoleGameEntities.Models.Entities;

public class Inventory : IInventory
{
    public int Id { get; set; }
    public decimal Gold { get; set; }
    public decimal Capacity { get; set; }
    public int PlayerId { get; set; }
    public virtual Player Player { get; set; } = null!;
    public virtual List<Item> Items { get; set; } = [];
    public virtual List<InventoryRune> Runes { get; set; } = [];
    public virtual List<InventoryIngredient> Ingredients { get; set; } = [];

    public virtual void AddItem(Item item)
    {
        InventoryCapacityRules.ValidateAddition(this, item);
        AttachItem(item);
    }

    /// <summary>
    /// Removes an item from the inventory and clears its ownership relationship.
    /// </summary>
    public virtual void RemoveItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        
        if (!Items.Contains(item))
        {
            throw new ItemNotFoundException(
                $"You do not have {item.Name} in your inventory.");
        }

        Items.Remove(item);

        // Clear the item's inventory ownership after removal.
        item.Inventory = null;
        item.InventoryId = null;
    }

    public decimal GetCarryingWeight() => InventoryCapacityRules.GetCarryingWeight(this);

    public bool ContainsConsumables()
    {
        return Items
            .OfType<Consumable>()
            .Any();
    }

    /// <summary>
    /// Sells an item from the inventory and credits the sale proceeds.
    /// </summary>
    
    public void Sell(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!Items.Contains(item))
        {
            throw new ItemNotFoundException(
                $"You do not have {item.Name} in your inventory.");
        }

        // Calculate price while the rune is still attached.
        var salePrice = item.GetSellPrice();

        if (salePrice < 0M)
            throw new InventoryException(
                "Item sale price cannot be negative.");

        var price = GoldCalculator.Round(salePrice);

        var newGold = checked(Gold + price);

        var equippedRune = GetAttachedRune(item);

        // Validate rune ownership before changing anything.
        if (equippedRune != null)
        {
            var inventoryRune = equippedRune.InventoryRune;

            if (!Runes.Contains(inventoryRune) || !inventoryRune.EquippedRunes.Contains(equippedRune) || inventoryRune.Quantity < 1)
            {
                throw new InventoryException("The equipped rune is not valid for this inventory.");
            }
        }

        // Consume the rune being sold with the item.
        if (equippedRune != null)
            RemoveSoldRune(item, equippedRune);

        RemoveItem(item);
        Gold = newGold;
    }
    
    private static EquippedRune? GetAttachedRune(Item item)
    {
        return item switch
        {
            Weapon weapon => weapon.EquippedRune,
            Armor armor => armor.EquippedRune,
            _ => null
        };
    }

    private static void RemoveSoldRune(Item item, EquippedRune rune)
    {
        var inventoryRune = rune.InventoryRune;

        inventoryRune.RemoveEquippedRune(rune);

        switch (item)
        {
            case Weapon weapon:
                weapon.RemoveRune();
                break;

            case Armor armor:
                armor.RemoveRune();
                break;
        }
    }

    public void Buy(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var purchasePrice = item.GetBuyPrice();

        if (purchasePrice < 0M)
            throw new ItemPurchaseException("Item purchase price cannot be negative.");

        var price = GoldCalculator.Round(purchasePrice);

        if (Gold < price)
            throw new ItemPurchaseException($"You are short by {price - Gold:F2} gold.");

        var newGold = checked(Gold - price);

        try
        {
            AddItem(item);
        }
        catch (InventoryException ex)
        {
            throw new ItemPurchaseException(ex.Message);
        }

        Gold = newGold;
    }

    public EquippedRune CreateEquippedRune(InventoryRune inventoryRune)
    {
        return new EquippedRune
        {
            InventoryId = Id,
            InventoryRune = inventoryRune,
            RuneId = inventoryRune.RuneId,
            Tier = inventoryRune.Tier
        };
    }

    public void AddIngredient(Ingredient ingredient, int quantity)
    {
        ArgumentNullException.ThrowIfNull(ingredient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        var existingIngredient = Ingredients.SingleOrDefault(
            ii => ii.IngredientId == ingredient.Id);

        if (existingIngredient == null)
        {
            var newIngredient = new InventoryIngredient
            {
                IngredientId = ingredient.Id,
                Ingredient = ingredient,
                Inventory = this,
                InventoryId = Id,
                Quantity = quantity
            };

            Ingredients.Add(newIngredient);
            return;
        }

        var newQuantity = checked(existingIngredient.Quantity + quantity);
        existingIngredient.Quantity = newQuantity;
    }

    public void AddRune(Rune rune, int tier)
    {
        ArgumentNullException.ThrowIfNull(rune);
        if (tier is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(tier));
        
        var existingRune = Runes.SingleOrDefault(ir => ir.RuneId == rune.Id && ir.Tier == tier);

        if (existingRune == null)
        {
            var newRune = new InventoryRune
            {
                EquippedRunes = [],
                Inventory = this,
                InventoryId = Id,
                Quantity = 1,
                Rune = rune,
                RuneId = rune.Id,
                Tier = tier
            };
            Runes.Add(newRune);
            return;
        }

        var newQuantity = checked(existingRune.Quantity + 1);
        existingRune.Quantity = newQuantity;
    }

    public void RemoveRune(int runeId, int tier, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runeId);
        if (tier is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(tier));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        var rune = Runes.SingleOrDefault(
            ri => ri.RuneId == runeId && ri.Tier == tier);

        if (rune == null)
            throw new RuneNotFoundException("Rune not found in inventory.");

        if (rune.GetNumberOfUnequippedCopies() < quantity)
            throw new RuneQuantityException("Not enough unequipped runes available.");

        var newQuantity = checked(rune.Quantity - quantity);
        rune.Quantity = newQuantity;
    }

    public void RemoveIngredient(InventoryIngredient ingredient, int quantity)
    {
        ArgumentNullException.ThrowIfNull(ingredient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        
        var existingIngredient = Ingredients.SingleOrDefault(ii => ii.IngredientId == ingredient.IngredientId);
        
        if (existingIngredient == null)
            throw new IngredientNotFoundException("Ingredient not found.");
        
        if (existingIngredient.Quantity < quantity)
            throw new IngredientQuantityException("Not enough ingredients available.");
        
        var newQuantity = checked(existingIngredient.Quantity - quantity);
        existingIngredient.Quantity = newQuantity;
    }
    
    private void AttachItem(Item item)
    {
        Items.Add(item);
        item.InventoryId = Id;
        item.Inventory = this;
    }
}