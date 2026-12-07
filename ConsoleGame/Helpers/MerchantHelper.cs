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
using Microsoft.Extensions.Logging;
using static ConsoleGame.Helpers.AdventureEnums;

namespace ConsoleGame.Helpers;

public class MerchantHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    IRandomProvider randomProvider,
    IRecipeDao recipeDao,
    ILogger<MerchantHelper> logger)
{
    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly IRecipeDao _recipeDao = recipeDao ?? throw new ArgumentNullException(nameof(recipeDao));
    private readonly ILogger<MerchantHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private Floor _floor = null!;
    private Player _player = null!;

    public void Meeting(Floor floor, Player player)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(player);

        _floor = floor;
        _player = player;

        _logger.LogDebug(
            "Player {PlayerName} entered merchant encounter with {MerchantName}. First meeting: {IsFirstMeeting}, Current gold: {CurrentGold}, Player level: {PlayerLevel}",
            player.Name, floor.GetMerchantName(), !floor.HasMetMerchant, player.AvailableGold(), player.Level);

        if (floor.HasMetMerchant)
        {
            StandardMerchantMeeting();
        }
        else
        {
            FirstMerchantMeeting();
        }

        _logger.LogDebug(
            "Player {PlayerName} completed merchant encounter with {MerchantName}. Remaining gold: {CurrentGold}",
            player.Name, floor.GetMerchantName(), player.AvailableGold());
    }

    private void FirstMerchantMeeting()
    {
        _outputManager.WriteLine("\nYou approach the stranger and she greets you with a smile.");
        _outputManager.WriteLine($"Hello, {_player.Name}. I am {_floor.GetMerchantName()}.");

        Gift();
        _floor.HasMetMerchant = true;

        _logger.LogInformation(
            "Player {PlayerName} completed their first meeting with merchant {MerchantName}. Starter pack marked received: {HasReceivedStarterPack}",
            _player.Name, _floor.GetMerchantName(), _floor.HasReceivedStarterPack);

        _outputManager.WriteLine("\nI also have some other services you might be interested in. Come back soon.");
        _outputManager.WriteLine($"{_floor.GetMerchantName()} smiles and waves goodbye as you leave.");
    }

    private void Gift()
    {
        _outputManager.WriteLine("Take these items as a token of our new friendship.\n");

        _logger.LogDebug(
            "Distributing merchant gifts to player {PlayerName}. Starter pack previously received: {HasReceivedStarterPack}",
            _player.Name, _floor.HasReceivedStarterPack);

        if (!_floor.HasReceivedStarterPack)
        {
            GiftRuneStarterPack();
            _floor.HasReceivedStarterPack = true;
        }
        else
        {
            _logger.LogTrace("Skipped rune starter pack for player {PlayerName} because it was previously received.",
                _player.Name);
        }

        var items = _floor.GetMerchantGifts(
            _player.Archetype.ArchetypeType,
            _player.Level);

        var giftedCount = 0;
        var skippedCount = 0;

        _logger.LogTrace(
            "Generated merchant gifts for player {PlayerName}. Archetype: {ArchetypeType}, Player level: {PlayerLevel}, Generated gifts: {GiftCount}",
            _player.Name, _player.Archetype.ArchetypeType, _player.Level, items.Count);

        foreach (var item in items)
        {
            try
            {
                _player.Inventory.AddItem(item);
                giftedCount++;

                _logger.LogTrace(
                    "Merchant gifted item {ItemName} to player {PlayerName}. Item ID: {ItemId}, Required level: {RequiredLevel}",
                    item.Name, _player.Name, item.Id, item.RequiredLevel);

                _outputManager.WriteLine($"{item.Name} has been gifted to you!", ConsoleColor.Green);
            }
            catch (Exception ex) when (
                ex is OverweightException
                    or ConsumableCapacityException)
            {
                skippedCount++;

                _logger.LogDebug(ex,
                    "Merchant gift {ItemName} was skipped for player {PlayerName}. Item ID: {ItemId}, Exception type: {ExceptionType}, Reason: {Reason}",
                    item.Name, _player.Name, item.Id, ex.GetType().Name, ex.Message);

                _outputManager.WriteLine($"You cannot carry {item.Name}, so the gift was skipped.",
                    ConsoleColor.Yellow);
            }
        }

        _logger.LogDebug(
            "Completed merchant item gift distribution for player {PlayerName}. Awarded items: {GiftedItemCount}, Skipped items: {SkippedItemCount}",
            _player.Name, giftedCount, skippedCount);
    }

    private void GiftRuneStarterPack()
    {
        var commonRecipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Rune.Rarity == RarityLevel.Common)
            .ToList();

        _logger.LogTrace(
            "Evaluated recipes for merchant rune starter pack for player {PlayerName}. Common recipes: {CommonRecipeCount}",
            _player.Name, commonRecipes.Count);

        if (commonRecipes.Count == 0)
        {
            _logger.LogWarning(
                "Unable to generate rune starter pack for player {PlayerName} because no common recipes are available.",
                _player.Name);

            return;
        }

        var runeRecipe = commonRecipes[_randomProvider.Next(commonRecipes.Count)];
        var rune = runeRecipe.Rune;

        _logger.LogTrace(
            "Selected starter pack rune {RuneName} for player {PlayerName}. Rune ID: {RuneId}, Rarity: {RuneRarity}, Tier: {RuneTier}",
            rune.Name, _player.Name, rune.Id, rune.Rarity, 1);

        var availableRecipes = commonRecipes.ToList();
        var selectedRecipes = new List<Recipe>();

        while (selectedRecipes.Count < 3 && availableRecipes.Count > 0)
        {
            var index = _randomProvider.Next(availableRecipes.Count);

            selectedRecipes.Add(availableRecipes[index]);
            availableRecipes.RemoveAt(index);
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            _logger.LogTrace(
                "Selected starter pack recipes for player {PlayerName}. Recipe count: {RecipeCount}, Selected rune recipes: {SelectedRecipes}",
                _player.Name, selectedRecipes.Count,
                string.Join(", ", selectedRecipes.Select(r => r.Rune.Name)));
        }

        var ingredients = selectedRecipes
            .SelectMany(r => r.Ingredients)
            .Select(ri => ri.Ingredient)
            .DistinctBy(i => i.Id)
            .ToList();

        _logger.LogTrace(
            "Generated starter pack ingredients for player {PlayerName}. Unique ingredients: {IngredientCount}",
            _player.Name, ingredients.Count);

        var existingRune = _player.Inventory.Runes
            .SingleOrDefault(ir => ir.RuneId == rune.Id && ir.Tier == 1);

        if (existingRune != null)
            _ = checked(existingRune.Quantity + 1);

        foreach (var ingredient in ingredients)
        {
            var existingIngredient = _player.Inventory.Ingredients
                .SingleOrDefault(ii => ii.IngredientId == ingredient.Id);

            if (existingIngredient != null)
                _ = checked(existingIngredient.Quantity + 1);
        }

        _logger.LogTrace(
            "Validated starter pack inventory quantity increases for player {PlayerName}. Rune quantity increase: {RuneQuantity}, Ingredient quantity increases: {IngredientCount}",
            _player.Name, 1, ingredients.Count);

        _player.AddRune(rune, 1);

        _outputManager.WriteLine(
            $"{rune.Name} (Tier 1) has been gifted to you!",
            ConsoleColor.Green);

        foreach (var ingredient in ingredients)
        {
            _player.AddIngredient(ingredient, 1);

            _logger.LogTrace(
                "Granted starter pack ingredient {IngredientName} to player {PlayerName}. Ingredient ID: {IngredientId}, Quantity awarded: {Quantity}",
                ingredient.Name, _player.Name, ingredient.Id, 1);
        }

        if (ingredients.Count > 0)
        {
            var ingredientNames = string.Join(", ", ingredients.Select(i => i.Name));

            _outputManager.WriteLine($"{ingredientNames} have been gifted to you!", ConsoleColor.Green);
        }

        _logger.LogInformation(
            "Awarded rune starter pack to player {PlayerName}. Rune: {RuneName}, Rune ID: {RuneId}, Rune tier: {RuneTier}, Recipes selected: {RecipeCount}, Ingredients awarded: {IngredientCount}",
            _player.Name, rune.Name, rune.Id, 1, selectedRecipes.Count, ingredients.Count);
    }

    private void StandardMerchantMeeting()
    {
        while (true)
        {
            var options = GetMenuOptions();

            _logger.LogTrace(
                "Generated merchant menu for player {PlayerName}. Available options: {OptionCount}, Current gold: {CurrentGold}",
                _player.Name, options.Count, _player.AvailableGold());

            _outputManager.WriteLine($"\nAvailable Gold: {_player.AvailableGold()}\n", ConsoleColor.DarkYellow);

            var index = 1;
            foreach (var option in options)
            {
                _outputManager.WriteLine($"{index}. {option.Key}", ConsoleColor.Yellow);
                index++;
            }

            var choice = options.ElementAt(_inputManager.ReadInt("\tSelect an option: ", options.Count) - 1);

            _logger.LogTrace(
                "Player {PlayerName} selected merchant option {MerchantOption}. Current gold: {CurrentGold}",
                _player.Name, choice.Value, _player.AvailableGold());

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

        _logger.LogTrace(
            "Evaluated merchant stock for player {PlayerName}. Available items: {StockCount}, Current gold: {CurrentGold}",
            _player.Name, items.Count, _player.AvailableGold());

        if (items.Count == 0)
        {
            _logger.LogDebug("Merchant stock is empty for player {PlayerName}.",
                _player.Name);

            _outputManager.WriteLine("My stock is currently empty. Come back later.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var item = _inputManager.SelectItem("Select an item to purchase", items.ToList(), purpose: "buy");

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled merchant purchase selection.",
                _player.Name);

            return;
        }

        var goldBefore = _player.AvailableGold();

        _logger.LogTrace(
            "Player {PlayerName} is attempting to purchase item {ItemName}. Item ID: {ItemId}, Gold before: {GoldBefore}",
            _player.Name, item.Name, item.Id, goldBefore);

        try
        {
            _player.Buy(item);
        }
        catch (ItemPurchaseException ex)
        {
            _logger.LogDebug(ex,
                "Purchase of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                item.Name, _player.Name, item.Id, ex.Message);

            _outputManager.WriteLine("\nIt seems there was an issue with your purchase.", ConsoleColor.Red);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);

            return;
        }

        _logger.LogDebug(
            "Player {PlayerName} purchased item {ItemName}. Item ID: {ItemId}, Gold spent: {GoldSpent}, Gold before: {GoldBefore}, Gold after: {GoldAfter}",
            _player.Name, item.Name, item.Id, goldBefore - _player.AvailableGold(),
            goldBefore, _player.AvailableGold());

        _floor.RemoveMerchantItem(item);

        _logger.LogTrace("Removed purchased item {ItemName} from merchant stock. Item ID: {ItemId}",
            item.Name, item.Id);

        _outputManager.WriteLine(
            $"\n{item.Name} has been purchased!",
            ConsoleColor.Green);

        try
        {
            _floor.RestockPurchasedItem(item);

            _logger.LogDebug("Completed merchant restocking after purchase of item {ItemName}. Item ID: {ItemId}",
                item.Name, item.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Merchant restocking failed after successful purchase of item {ItemName} by player {PlayerName}. Item ID: {ItemId}",
                item.Name, _player.Name, item.Id);

            _outputManager.WriteLine("The merchant couldn't restock that item.", ConsoleColor.Yellow);
        }
    }

    private void SellItems()
    {
        var items = _player.Inventory.Items.ToList();

        _logger.LogTrace(
            "Evaluated items available for sale for player {PlayerName}. Available items: {AvailableItemCount}",
            _player.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no items available to sell.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no items to sell.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var item = _inputManager.SelectItem("Select an item to sell", items, purpose: "sell");

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled merchant sale selection.",
                _player.Name);

            return;
        }

        var goldBefore = _player.AvailableGold();
        var equippedRune = (item as IEquippable)?.EquippedRune?.InventoryRune;

        var runeName = equippedRune?.Rune.Name;
        var runeTier = equippedRune?.Tier;

        _logger.LogTrace(
            "Player {PlayerName} is attempting to sell item {ItemName}. Item ID: {ItemId}, Has equipped rune: {HasEquippedRune}, Gold before: {GoldBefore}",
            _player.Name, item.Name, item.Id, equippedRune != null, goldBefore);

        try
        {
            _player.Sell(item);

            _logger.LogDebug(
                "Player {PlayerName} sold item {ItemName}. Item ID: {ItemId}, Gold earned: {GoldEarned}, Gold before: {GoldBefore}, Gold after: {GoldAfter}",
                _player.Name, item.Name, item.Id, _player.AvailableGold() - goldBefore,
                goldBefore, _player.AvailableGold());

            if (equippedRune != null)
            {
                _logger.LogDebug(
                    "Player {PlayerName} sold equipped rune {RuneName} with item {ItemName}. Rune tier: {RuneTier}, Item ID: {ItemId}",
                    _player.Name, runeName, item.Name, runeTier, item.Id);
            }

            _outputManager.WriteLine($"\n{item.Name} has been sold!", ConsoleColor.Green);
        }
        catch (Exception ex) when (
            ex is InvalidOperationException or ItemNotFoundException)
        {
            if (ex is ItemNotFoundException)
            {
                _logger.LogWarning(ex,
                    "Sale failed because item {ItemName} was not found in the inventory of player {PlayerName}. Item ID: {ItemId}",
                    item.Name, _player.Name, item.Id);
            }
            else
            {
                _logger.LogDebug(ex,
                    "Sale of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                    item.Name, _player.Name, item.Id, ex.Message);
            }

            _outputManager.WriteLine("\nIt seems there was an issue with your sale.", ConsoleColor.Red);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
        }
    }

    private void PurifyItems()
    {
        var items = _player.Inventory.Items
            .Where(i => i is ICursable c && c.IsCursed())
            .ToList();

        _logger.LogTrace(
            "Evaluated items available for purification for player {PlayerName}. Cursed items: {CursedItemCount}",
            _player.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no cursed items available to purify.",
                _player.Name);

            _outputManager.WriteLine("You have no cursed items to purify.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var choice = _inputManager.SelectItem("Select an item to purify", items, purpose: "purify");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item purification selection.",
                _player.Name);

            return;
        }

        if (choice is ICursable cursed)
        {
            var goldBefore = _player.AvailableGold();
            var wasCursed = cursed.IsCursed();

            _logger.LogTrace("Player {PlayerName} is attempting to purify item {ItemName}. Item ID: {ItemId}",
                _player.Name, choice.Name, choice.Id);

            try
            {
                cursed.Purify();

                _logger.LogDebug(
                    "Player {PlayerName} purified item {ItemName}. Item ID: {ItemId}, Previously cursed: {WasCursed}, Currently cursed: {IsCursed}, Gold spent: {GoldSpent}",
                    _player.Name, choice.Name, choice.Id, wasCursed, cursed.IsCursed(),
                    goldBefore - _player.AvailableGold());

                _outputManager.WriteLine($"\n{choice.Name} has been purified!", ConsoleColor.Green);
            }
            catch (ItemPurificationException ex)
            {
                _logger.LogDebug(ex,
                    "Purification of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                    choice.Name, _player.Name, choice.Id, ex.Message);

                _outputManager.WriteLine("\nIt seems there was an issue with your purification.", ConsoleColor.Red);
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }
        }
    }

    private void ReforgeArmor()
    {
        var items = _player.Inventory.Items.Where(i => i is IReforgable).ToList();

        _logger.LogTrace(
            "Evaluated armor available for reforging for player {PlayerName}. Available items: {AvailableItemCount}",
            _player.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no armor available to reforge.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no armor to reforge.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var choice = _inputManager.SelectItem("Select an item to reforge.", items, purpose: "reforge");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled armor reforging selection.",
                _player.Name);

            return;
        }

        if (choice is Armor armor)
        {
            int oldDefense = armor.DefensePower;
            int oldResistance = armor.Resistance;
            var goldBefore = _player.AvailableGold();

            _logger.LogTrace(
                "Player {PlayerName} is attempting to reforge armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Resistance before: {ResistanceBefore}",
                _player.Name, armor.Name, armor.Id, oldDefense, oldResistance);

            try
            {
                armor.Reforge();

                _logger.LogDebug(
                    "Player {PlayerName} reforged armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}",
                    _player.Name, armor.Name, armor.Id, oldDefense, armor.DefensePower,
                    oldResistance, armor.Resistance, goldBefore - _player.AvailableGold());

                _outputManager.WriteLine(
                    $"\nUPDATED [{choice.Name}] LVL: {choice.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
                    ConsoleColor.Blue);
            }
            catch (ItemReforgeException ex)
            {
                _logger.LogDebug(ex,
                    "Reforging of armor {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                    armor.Name, _player.Name, armor.Id, ex.Message);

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

        _logger.LogTrace(
            "Evaluated items available for enchantment for player {PlayerName}. Available items: {AvailableItemCount}, Player level: {PlayerLevel}",
            _player.Name, items.Count, _player.Level);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no items available to enchant.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no items to enchant.", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine();

        var choice = _inputManager.SelectItem("Select an item to enchant", items, purpose: "enchant");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item enchantment selection.",
                _player.Name);

            return;
        }

        _logger.LogTrace(
            "Player {PlayerName} is attempting to enchant item {ItemName}. Item ID: {ItemId}, Required level: {RequiredLevel}",
            _player.Name, choice.Name, choice.Id, choice.RequiredLevel);

        try
        {
            switch (choice)
            {
                case Weapon weapon:
                    EnchantWeapon(weapon);
                    break;

                case Armor armor:
                    EnchantArmor(armor);
                    break;
            }
        }
        catch (ItemEnchantmentException ex)
        {
            _logger.LogDebug(ex,
                "Enchantment of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                choice.Name, _player.Name, choice.Id, ex.Message);

            _outputManager.WriteLine("\nIt seems there was an issue with the enchantment process.", ConsoleColor.Red);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
        }
    }

    private void EnchantWeapon(Weapon weapon)
    {
        var oldLevel = weapon.RequiredLevel;
        var oldAttack = weapon.AttackPower;
        var goldBefore = _player.AvailableGold();

        ((IEnchantable)weapon).Enchant();

        _logger.LogDebug(
            "Player {PlayerName} enchanted weapon {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Attack before: {AttackBefore}, Attack after: {AttackAfter}, Gold spent: {GoldSpent}",
            _player.Name, weapon.Name, weapon.Id, oldLevel, weapon.RequiredLevel,
            oldAttack, weapon.AttackPower, goldBefore - _player.AvailableGold());

        _outputManager.WriteLine(
            $"\n{weapon.Name} | LVL: {oldLevel} --> {weapon.RequiredLevel} | ATK: {oldAttack} --> {weapon.AttackPower}",
            ConsoleColor.Magenta);
    }

    private void EnchantArmor(Armor armor)
    {
        var oldLevel = armor.RequiredLevel;
        var oldDefense = armor.DefensePower;
        var oldResistance = armor.Resistance;
        var goldBefore = _player.AvailableGold();

        ((IEnchantable)armor).Enchant();

        _logger.LogDebug(
            "Player {PlayerName} enchanted armor {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}",
            _player.Name, armor.Name, armor.Id, oldLevel, armor.RequiredLevel,
            oldDefense, armor.DefensePower, oldResistance, armor.Resistance,
            goldBefore - _player.AvailableGold());

        _outputManager.WriteLine(
            $"\n{armor.Name} | LVL: {oldLevel} --> {armor.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
            ConsoleColor.Magenta);
    }

    private void RefreshStock()
    {
        var price = _floor.StockRefreshPrice;
        var goldBefore = _player.AvailableGold();

        _logger.LogTrace(
            "Evaluated merchant stock refresh for player {PlayerName}. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}",
            _player.Name, price, goldBefore);

        if (goldBefore < price)
        {
            _logger.LogDebug(
                "Merchant stock refresh rejected for player {PlayerName} due to insufficient gold. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}",
                _player.Name, price, goldBefore);

            _outputManager.WriteLine("You don't have enough gold to refresh the stock!", ConsoleColor.Red);
            return;
        }

        _player.ConsumeGold(price);

        _logger.LogTrace(
            "Collected merchant stock refresh payment from player {PlayerName}. Payment: {GoldPaid}, Remaining gold: {CurrentGold}",
            _player.Name, price, _player.AvailableGold());

        try
        {
            _floor.RefreshMerchantStock();
        }
        catch
        {
            _player.RefundGold(price);

            _logger.LogDebug(
                "Refunded merchant stock refresh payment to player {PlayerName}. Refund: {GoldRefunded}, Current gold: {CurrentGold}",
                _player.Name, price, _player.AvailableGold());

            throw;
        }

        _logger.LogDebug(
            "Player {PlayerName} successfully refreshed merchant stock. Gold spent: {GoldSpent}, Gold before: {GoldBefore}, Gold after: {GoldAfter}, Next refresh price: {NextRefreshPrice}",
            _player.Name, goldBefore - _player.AvailableGold(), goldBefore,
            _player.AvailableGold(), _floor.StockRefreshPrice);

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