using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGame.Helpers.AdventureEnums;

namespace ConsoleGame.Helpers;

public class MerchantHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    IRandomProvider randomProvider,
    IRecipeDao recipeDao)
{
    private readonly IInputManager _inputManager = inputManager;
    private readonly IOutputManager _outputManager = outputManager;
    private readonly IRandomProvider _randomProvider = randomProvider;

    private readonly IRecipeDao _recipeDao = recipeDao;

    private Floor _floor;
    private Player _player;

    public void Meeting(Floor floor, Player player)
    {
        _floor = floor;
        _player = player;

        if (floor.HasMetMerchant)
        {
            StandardMerchantMeeting();
        }
        else
        {
            FirstMerchantMeeting();
        }
    }

    private void FirstMerchantMeeting()
    {
        _outputManager.WriteLine("\nYou approach the stranger and she greets you with a smile.");
        _outputManager.WriteLine($"Hello, {_player.Name}. I am {_floor.GetMerchantName()}.");

        Gift();
        _floor.HasMetMerchant = true;

        _outputManager.WriteLine("\nI also have some other services you might be interested in. Come back soon.");
        _outputManager.WriteLine($"{_floor.GetMerchantName()} smiles and waves goodbye as you leave.");
    }

    private void Gift()
    {
        _outputManager.WriteLine("Take these items as a token of our new friendship.\n");
        
        if (!_floor.HasReceivedStarterPack)
        {
            GiftRuneStarterPack();
            _floor.HasReceivedStarterPack = true;
        }

        var items = _floor.GetMerchantGifts(
            _player.Archetype.ArchetypeType,
            _player.Level);

        foreach (var item in items)
        {
            try
            {
                _player.Inventory.AddItem(item);

                _outputManager.WriteLine($"{item.Name} has been gifted to you!", ConsoleColor.Green);
            }
            catch (OverweightException)
            {
                _outputManager.WriteLine($"You cannot carry {item.Name}, so the gift was skipped.",
                    ConsoleColor.Yellow);
            }
            catch (ConsumableCapacityException)
            {
                _outputManager.WriteLine($"You cannot carry {item.Name}, so the gift was skipped.",
                    ConsoleColor.Yellow);
            }
        }
    }

    private void GiftRuneStarterPack()
    {
        var commonRecipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Rune.Rarity == RarityLevel.Common)
            .ToList();

        if (commonRecipes.Count == 0)
            return;

        // Select the rune before modifying inventory.
        var runeRecipe = commonRecipes[
            _randomProvider.Next(commonRecipes.Count)];

        var rune = runeRecipe.Rune;

        // Select up to three distinct recipes.
        var availableRecipes = commonRecipes.ToList();
        var selectedRecipes = new List<Recipe>();

        while (selectedRecipes.Count < 3 && availableRecipes.Count > 0)
        {
            var index = _randomProvider.Next(availableRecipes.Count);

            selectedRecipes.Add(availableRecipes[index]);
            availableRecipes.RemoveAt(index);
        }

        var ingredients = selectedRecipes
            .SelectMany(r => r.Ingredients)
            .Select(ri => ri.Ingredient)
            .DistinctBy(i => i.Id)
            .ToList();

        // Validate the rune quantity before granting rewards.
        var existingRune = _player.Inventory.Runes
            .SingleOrDefault(ir =>
                ir.RuneId == rune.Id && ir.Tier == 1);

        if (existingRune != null)
            _ = checked(existingRune.Quantity + 1);

        // Validate every ingredient quantity before granting rewards.
        foreach (var ingredient in ingredients)
        {
            var existingIngredient = _player.Inventory.Ingredients
                .SingleOrDefault(ii =>
                    ii.IngredientId == ingredient.Id);

            if (existingIngredient != null)
                _ = checked(existingIngredient.Quantity + 1);
        }

        // All planned quantity increases are valid.
        _player.AddRune(rune, 1);

        _outputManager.WriteLine(
            $"{rune.Name} (Tier 1) has been gifted to you!",
            ConsoleColor.Green);

        foreach (var ingredient in ingredients)
        {
            _player.AddIngredient(ingredient, 1);
        }
        
        if (ingredients.Count > 0)
        {
            var ingredientNames = string.Join(", ", ingredients.Select(i => i.Name));

            _outputManager.WriteLine($"{ingredientNames} have been gifted to you!", ConsoleColor.Green);
        }
    }

    private void StandardMerchantMeeting()
    {
        while (true)
        {
            var options = GetMenuOptions();

            _outputManager.WriteLine($"\nAvailable Gold: {_player.Inventory.Gold}\n", ConsoleColor.DarkYellow);

            var index = 1;
            foreach (var option in options)
            {
                _outputManager.WriteLine($"{index}. {option.Key}", ConsoleColor.Yellow);
                index++;
            }

            var choice = options.ElementAt(_inputManager.ReadInt("\tSelect an option: ", options.Count) - 1);

            switch (choice.Value)
            {
                case MerchantOptions.Purify:
                    PurifyItems();
                    break;
                case MerchantOptions.Reforge:
                    ReforgeArmor();
                    break;
                case MerchantOptions.Enchant:
                    EnchantItems();
                    break;
                case MerchantOptions.Buy:
                    BuyItems();
                    break;
                case MerchantOptions.Sell:
                    SellItems();
                    break;
                case MerchantOptions.Refresh:
                    RefreshStock();
                    break;
                case MerchantOptions.Exit:
                    _outputManager.WriteLine($"\nA pleasure as always, {_player.Name}\n");
                    return;
            }
        }
    }

    private void BuyItems()
    {
        var items = _floor.GetMerchantItems();

        if (items.Count == 0)
        {
            _outputManager.WriteLine("My stock is currently empty. Come back later.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var item = _inputManager.SelectItem("Select an item to purchase", items.ToList(), purpose: "buy");

        if (item == null)
            return;

        try
        {
            _player.Buy(item);
        }
        catch (ItemPurchaseException ex)
        {
            _outputManager.WriteLine("\nIt seems there was an issue with your purchase.", ConsoleColor.Red);

            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            return;
        }

        // The purchase has succeeded.
        _floor.RemoveMerchantItem(item);

        _outputManager.WriteLine(
            $"\n{item.Name} has been purchased!",
            ConsoleColor.Green);

        try
        {
            _floor.RestockPurchasedItem(item);
        }
        catch (Exception ex)
        {
            // Restocking is secondary to the completed purchase.
            // Report the failure without misrepresenting the purchase.
            _outputManager.WriteLine("The merchant couldn't restock that item.", ConsoleColor.Yellow);

            System.Diagnostics.Debug.WriteLine($"Merchant restock failed: {ex}");
        }
    }

    private void SellItems()
    {
        var items = _player.Inventory.Items.ToList();
        if (items.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no items to sell.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();
        var item = _inputManager.SelectItem("Select an item to sell", items, purpose: "sell");

        if (item == null) return;

        try
        {
            _player.Sell(item);
            _outputManager.WriteLine($"\n{item.Name} has been sold!", ConsoleColor.Green);
        }
        catch (Exception ex) when (
            ex is InvalidOperationException or ItemNotFoundException)
        {
            _outputManager.WriteLine(
                "\nIt seems there was an issue with your sale.",
                ConsoleColor.Red);

            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
        }
    }

    private void PurifyItems()
    {
        var items = _player.Inventory.Items
            .Where(i => i is ICursable c && c.IsCursed())
            .ToList();

        if (items.Count == 0)
        {
            _outputManager.WriteLine("You have no cursed items to purify.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();
        var choice = _inputManager.SelectItem("Select an item to purify", items, purpose: "purify");

        if (choice == null) return;

        if (choice is ICursable cursed)
        {
            try
            {
                cursed.Purify();
                _outputManager.WriteLine($"\n{choice.Name} has been purified!", ConsoleColor.Green);
            }
            catch (ItemPurificationException ex)
            {
                _outputManager.WriteLine("\nIt seems there was an issue with your purification.", ConsoleColor.Red);
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }
        }
    }

    private void ReforgeArmor()
    {
        var items = _player.Inventory.Items.Where(i => i is IReforgable).ToList();
        if (items.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no armor to reforge.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();
        var choice = _inputManager.SelectItem("Select an item to reforge.", items, purpose: "reforge");

        if (choice == null) return;

        if (choice is Armor armor)
        {
            try
            {
                int oldDefense = armor.DefensePower;
                int oldResistance = armor.Resistance;

                armor.Reforge();
                _outputManager.WriteLine(
                    $"\nUPDATED [{choice.Name}] LVL: {choice.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
                    ConsoleColor.Blue);
            }
            catch (ItemReforgeException ex)
            {
                _outputManager.WriteLine("\nIt seems there was an issue with reforging.", ConsoleColor.Red);
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }
        }
    }

    private void EnchantItems()
    {
        var items = _player.Inventory.Items
            .Where(i => i is IEnchantable && i.RequiredLevel < _player.Level)
            .ToList();

        if (items.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no items to enchant.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();
        var choice = _inputManager.SelectItem("Select an item to enchant", items, purpose: "enchant");

        if (choice == null) return;

        if (choice is IEnchantable enchanter)
        {
            try
            {
                // Capture pre-enchant stats
                int oldLevel = choice.RequiredLevel;

                if (choice is Weapon weapon)
                {
                    int oldAttack = weapon.AttackPower;

                    enchanter.Enchant();

                    _outputManager.WriteLine(
                        $"\n{choice.Name} | LVL: {oldLevel} --> {choice.RequiredLevel} | ATK: {oldAttack} --> {weapon.AttackPower}",
                        ConsoleColor.Magenta);
                }
                else if (choice is Armor armor)
                {
                    int oldDefense = armor.DefensePower;
                    int oldResistance = armor.Resistance;

                    enchanter.Enchant();

                    _outputManager.WriteLine(
                        $"\n{choice.Name} | LVL: {oldLevel} --> {choice.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
                        ConsoleColor.Magenta);
                }
            }
            catch (ItemEnchantmentException ex)
            {
                _outputManager.WriteLine("\nIt seems there was an issue with the enchantment process.",
                    ConsoleColor.Red);
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }
        }
    }


    private void RefreshStock()
    {
        var price = _floor.StockRefreshPrice;

        if (_player.AvailableGold() < price)
        {
            _outputManager.WriteLine("You don't have enough gold to refresh the stock!", ConsoleColor.Red);
            return;
        }

        // Payment must succeed before any refund is possible.
        _player.ConsumeGold(price);

        try
        {
            _floor.RefreshMerchantStock();
        }
        catch
        {
            // Floor.RefreshMerchantStock() must guarantee
            // unchanged stock and price when it throws.
            _player.RefundGold(price);
            throw;
        }

        _outputManager.WriteLine($"\nMerchant stock refreshed for {price} gold!", ConsoleColor.Green);
    }


    private Dictionary<string, MerchantOptions> GetMenuOptions()
    {
        var options = new Dictionary<string, MerchantOptions>();

        AddMenuOption(options, "Buy Item", MerchantOptions.Buy);
        AddMenuOption(options, "Sell Item", MerchantOptions.Sell);

        if (_player.Inventory.Items.Any(i => i is ICursable c && c.IsCursed()))
        {
            AddMenuOption(options, "Purify Item", MerchantOptions.Purify);
        }

        if (_player.Inventory.Items.OfType<IReforgable>().Any())
        {
            AddMenuOption(options, "Reforge Armor", MerchantOptions.Reforge);
        }

        //add option to raise weapon/armor level if player has lower level items
        if (_player.Inventory.Items.Any(i => i is IEnchantable && i.RequiredLevel < _player.Level))
        {
            AddMenuOption(options, "Enchant Item", MerchantOptions.Enchant);
        }

        AddMenuOption(options, $"Refresh Stock ({_floor.StockRefreshPrice} Gold)", MerchantOptions.Refresh);
        AddMenuOption(options, "Exit", MerchantOptions.Exit);

        return options;
    }

    private static void AddMenuOption(Dictionary<string, MerchantOptions> options, string label, MerchantOptions option)
    {
        options.TryAdd(label, option);
    }
}