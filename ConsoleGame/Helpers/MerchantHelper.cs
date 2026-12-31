using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class MerchantHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    IRandomProvider randomProvider,
    IRecipeDao recipeDao,
    ILogger<MerchantHelper> logger) : IMerchantHelper
{
    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly IRecipeDao _recipeDao = recipeDao ?? throw new ArgumentNullException(nameof(recipeDao));
    private readonly ILogger<MerchantHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private enum MerchantOptions
    {
        Buy = 0,
        Sell = 1,
        Enchant = 2,
        Reforge = 3,
        Purify = 4,
        Refresh = 5,
        Exit = 6
    }

    private Merchant _merchant = null!;
    private int _merchantLevel;
    private IPlayer _player = null!;
    
    private const decimal DungeonBaseGoldValue = 100M;
    private const decimal DungeonGoldValuePerLevel = 50M;
    private const int DungeonStartingLevel = 10;

    public void Meeting(Floor floor, IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(floor);

        Meeting(floor.Merchant, floor.Level, player, isDungeon: false);
    }

    public void Meeting(IDungeon dungeon, IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(dungeon);

        Meeting(dungeon.Merchant, dungeon.Level, player, isDungeon: true);
    }

    private void Meeting(Merchant merchant, int level, IPlayer player, bool isDungeon)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        ArgumentNullException.ThrowIfNull(player);

        _merchant = merchant;
        _merchantLevel = level;
        _player = player;

        _logger.LogDebug(
            "Player {PlayerName} entered merchant encounter with {MerchantName}. First meeting: {IsFirstMeeting}, Current gold: {CurrentGold}, Player level: {PlayerLevel}",
            player.Name, merchant.GetMerchantName(), !merchant.HasMetMerchant, player.AvailableGold(), player.Level);

        if (merchant.HasMetMerchant)
            StandardMerchantMeeting();
        else if (isDungeon)
            FirstDungeonMeeting();
        else
            FirstMerchantMeeting();

        _logger.LogDebug(
            "Player {PlayerName} completed merchant encounter with {MerchantName}. Remaining gold: {CurrentGold}",
            player.Name, merchant.GetMerchantName(), player.AvailableGold());
    }

    private void FirstMerchantMeeting()
    {
        _outputManager.WriteLine("\nYou approach the stranger and she greets you with a smile.");
        _outputManager.WriteLine($"Hello, {_player.Name}. I am {Merchant.MerchantName}.");

        Gift();

        _merchant.HasMetMerchant = true;

        _logger.LogInformation(
            "Player {PlayerName} completed their first meeting with merchant {MerchantName}. Starter pack marked received: {HasReceivedStarterPack}",
            _player.Name, _merchant.GetMerchantName(), _merchant.HasReceivedStarterPack);

        _outputManager.WriteLine("\nI also have some other services you might be interested in. Come back soon.");
        _outputManager.WriteLine($"{_merchant.GetMerchantName()} smiles and waves goodbye as you leave.");
    }

    private void Gift()
    {
        _outputManager.WriteLine("Take these items as a token of our new friendship.\n");

        _logger.LogDebug(
            "Distributing merchant gifts to player {PlayerName}. Starter pack previously received: {HasReceivedStarterPack}",
            _player.Name, _merchant.HasReceivedStarterPack);

        if (!_merchant.HasReceivedStarterPack)
        {
            _merchant.HasReceivedStarterPack = GiftRuneStarterPack();
        }
        else
        {
            _logger.LogTrace(
                "Skipped rune starter pack for player {PlayerName} because it was previously received.",
                _player.Name);
        }

        GiftItems();
    }

    private void GiftItems()
    {
        var items = _merchant.GetMerchantGifts(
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

                _logger.LogDebug(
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

    private bool GiftRuneStarterPack(RarityLevel rarity = RarityLevel.Common)
    {
        var eligibleRecipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Rune.Rarity == rarity)
            .ToList();

        _logger.LogTrace(
            "Evaluated recipes for merchant rune starter pack for player {PlayerName}. Rarity: {RuneRarity}, Eligible recipes: {RecipeCount}",
            _player.Name, rarity, eligibleRecipes.Count);

        if (eligibleRecipes.Count == 0)
        {
            _logger.LogWarning(
                "Unable to generate rune starter pack for player {PlayerName} because no {RuneRarity} recipes are available.",
                _player.Name, rarity);

            return false;
        }

        var runeRecipe = eligibleRecipes[_randomProvider.Next(eligibleRecipes.Count)];
        var rune = runeRecipe.Rune;

        _logger.LogTrace(
            "Selected starter pack rune {RuneName} for player {PlayerName}. Rune ID: {RuneId}, Rarity: {RuneRarity}, Tier: {RuneTier}",
            rune.Name, _player.Name, rune.Id, rune.Rarity, 1);

        var availableRecipes = eligibleRecipes.ToList();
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

        return true;
    }

    private void FirstDungeonMeeting()
    {
        _outputManager.WriteLine("\nYou approach the stranger and she greets you with a smile.");
        _outputManager.WriteLine($"Hello, {_player.Name}. I am {Merchant.MerchantName}.");
        _outputManager.WriteLine("Let us make sure you are prepared for the challenges ahead.");

        var hasItemsInInventory = _player.Inventory.Items.Count > 1;
        var hasRareOrBetterRune = _player.Inventory.Runes.Any(r => r.Rune.Rarity >= RarityLevel.Rare);
        
        _logger.LogDebug(
            "Evaluated dungeon merchant gift eligibility for player {PlayerName}. Dungeon level: {DungeonLevel}, Inventory item count: {ItemCount}, Eligible for item gifts: {EligibleForItemGifts}, Has Rare or higher rune: {HasRareOrBetterRune}, Starter pack previously received: {HasReceivedStarterPack}",
            _player.Name, _merchantLevel, _player.Inventory.Items.Count,
            !hasItemsInInventory, hasRareOrBetterRune, _merchant.HasReceivedStarterPack);

        if (!hasItemsInInventory)
            GiftItems();
        

        var targetDungeonValue = DungeonBaseGoldValue +
                                 Math.Max(0, _merchantLevel - DungeonStartingLevel) * DungeonGoldValuePerLevel;
        var existingInventoryValue = _player.Inventory.Items.Sum(i => i.Value) + _player.AvailableGold();
        var goldGift = Math.Max(0M, targetDungeonValue - existingInventoryValue);

        if (goldGift > 0M)
        {
            _player.RefundGold(goldGift);

            _outputManager.WriteLine($"{goldGift:F2} gold has been gifted to you!", ConsoleColor.Green);
        }

        if (!hasRareOrBetterRune && !_merchant.HasReceivedStarterPack)
        {
            _merchant.HasReceivedStarterPack = GiftRuneStarterPack(RarityLevel.Rare);
        }

        _merchant.HasMetMerchant = true;

        _logger.LogInformation(
            "Player {PlayerName} completed their first dungeon meeting with merchant {MerchantName}. Dungeon level: {DungeonLevel}, Target inventory value: {TargetInventoryValue}, Existing inventory value: {ExistingInventoryValue}, Gold awarded: {GoldAwarded}, Starter pack marked received: {HasReceivedStarterPack}",
            _player.Name, _merchant.GetMerchantName(), _merchantLevel, targetDungeonValue,
            existingInventoryValue, goldGift, _merchant.HasReceivedStarterPack);

        _outputManager.WriteLine("\nI also have some other services you might be interested in. Come back soon.");
        _outputManager.WriteLine($"{_merchant.GetMerchantName()} smiles and waves goodbye as you leave.");
    }

    private void StandardMerchantMeeting()
    {
        while (true)
        {
            var options = GetMenuOptions();

            _logger.LogTrace(
                "Generated merchant menu for player {PlayerName}. Available options: {OptionCount}, Current gold: {CurrentGold}",
                _player.Name, options.Count + 1, _player.AvailableGold());

            _outputManager.WriteLine("\n=== Merchant ===", ConsoleColor.Cyan);
            _outputManager.WriteLine(_merchant.GetMerchantName(), ConsoleColor.Yellow);

            _outputManager.WriteLine(
                $"\nAvailable Gold: {_player.AvailableGold():F2}\n",
                ConsoleColor.DarkYellow);

            for (var i = 0; i < options.Count; i++)
            {
                _outputManager.WriteLine($"{i + 1}. {options[i].Label}", ConsoleColor.Yellow);
            }

            _outputManager.WriteLine("0. Leave Merchant", ConsoleColor.Yellow);

            var selection = _inputManager.ReadMenuChoice(options.Count, allowBack: true);

            var choice = selection == 0
                ? MerchantOptions.Exit
                : options[selection - 1].Option;

            _logger.LogTrace(
                "Player {PlayerName} selected merchant option {MerchantOption}. Current gold: {CurrentGold}",
                _player.Name, choice, _player.AvailableGold());

            switch (choice)
            {
                case MerchantOptions.Buy:
                    BuyItems();
                    break;

                case MerchantOptions.Sell:
                    SellItems();
                    break;

                case MerchantOptions.Purify:
                    PurifyItems();
                    break;

                case MerchantOptions.Reforge:
                    ReforgeArmor();
                    break;

                case MerchantOptions.Enchant:
                    EnchantItems();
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
        var items = _merchant.GetMerchantItems().ToList();

        _logger.LogTrace(
            "Evaluated merchant stock for player {PlayerName}. Available items: {StockCount}, Current gold: {CurrentGold}",
            _player.Name, items.Count, _player.AvailableGold());

        if (items.Count == 0)
        {
            _logger.LogDebug("Merchant stock is empty for player {PlayerName}.",
                _player.Name);

            _outputManager.WriteLine("\nMy stock is currently empty. Come back later.", ConsoleColor.Yellow);
            return;
        }

        var item = _inputManager.SelectItem("Select an item to purchase", items, purpose: "buy");

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled merchant purchase selection.",
                _player.Name);

            _outputManager.WriteLine("\nPurchase cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmItemTransaction(item, items, MerchantOptions.Buy))
            return;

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
            _logger.LogDebug(
                "Purchase of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                item.Name, _player.Name, item.Id, ex.Message);

            _outputManager.WriteLine($"\nUnable to purchase item: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _logger.LogDebug(
            "Player {PlayerName} purchased item {ItemName}. Item ID: {ItemId}, Gold spent: {GoldSpent}, Gold before: {GoldBefore}, Gold after: {GoldAfter}",
            _player.Name, item.Name, item.Id, goldBefore - _player.AvailableGold(),
            goldBefore, _player.AvailableGold());

        _merchant.RemoveMerchantItem(item);

        _logger.LogTrace("Removed purchased item {ItemName} from merchant stock. Item ID: {ItemId}",
            item.Name, item.Id);

        var restockFailed = false;

        try
        {
            _merchant.RestockPurchasedItem(item, _merchantLevel);
        }
        catch (Exception ex)
        {
            restockFailed = true;

            _logger.LogWarning(ex,
                "Merchant restocking failed after successful purchase of item {ItemName} by player {PlayerName}. Item ID: {ItemId}",
                item.Name, _player.Name, item.Id);
        }

        if (!restockFailed)
        {
            _logger.LogDebug("Completed merchant restocking after purchase of item {ItemName}. Item ID: {ItemId}",
                item.Name, item.Id);
        }

        _outputManager.WriteLine($"\n{item.Name} has been purchased!", ConsoleColor.Green);

        if (restockFailed)
        {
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

            _outputManager.WriteLine("\nYou have no items to sell.", ConsoleColor.Yellow);
            return;
        }

        var item = _inputManager.SelectItem("Select an item to sell", items, purpose: "sell");

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled merchant sale selection.",
                _player.Name);

            _outputManager.WriteLine("\nSale cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmItemTransaction(item, items, MerchantOptions.Sell))
            return;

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
                _logger.LogDebug(
                    "Sale of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                    item.Name, _player.Name, item.Id, ex.Message);
            }

            _outputManager.WriteLine($"\nUnable to sell item: {ex.Message}", ConsoleColor.Red);
            return;
        }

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

    private void PurifyItems()
    {
        var items = _player.Inventory.Items
            .Where(CanPurify)
            .ToList();

        _logger.LogTrace(
            "Evaluated items available for purification for player {PlayerName}. Cursed items: {CursedItemCount}",
            _player.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no cursed items available to purify.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no cursed items to purify.", ConsoleColor.Yellow);
            return;
        }

        var choice = _inputManager.SelectItem("Select an item to purify", items, purpose: "purify");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item purification selection.",
                _player.Name);

            _outputManager.WriteLine("\nPurification cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmItemTransaction(choice, items, MerchantOptions.Purify))
            return;

        var cursed = (ICursable)choice;
        var goldBefore = _player.AvailableGold();
        var wasCursed = cursed.IsCursed();

        _logger.LogTrace("Player {PlayerName} is attempting to purify item {ItemName}. Item ID: {ItemId}",
            _player.Name, choice.Name, choice.Id);

        try
        {
            cursed.Purify();
        }
        catch (ItemPurificationException ex)
        {
            _logger.LogDebug(
                "Purification of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                choice.Name, _player.Name, choice.Id, ex.Message);

            _outputManager.WriteLine($"\nUnable to purify item: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _logger.LogDebug(
            "Player {PlayerName} purified item {ItemName}. Item ID: {ItemId}, Previously cursed: {WasCursed}, Currently cursed: {IsCursed}, Gold spent: {GoldSpent}",
            _player.Name, choice.Name, choice.Id, wasCursed, cursed.IsCursed(),
            goldBefore - _player.AvailableGold());

        _outputManager.WriteLine($"\n{choice.Name} has been purified!", ConsoleColor.Green);
    }

    private void ReforgeArmor()
    {
        var items = _player.Inventory.Items
            .Where(CanReforge)
            .ToList();

        _logger.LogTrace(
            "Evaluated armor available for reforging for player {PlayerName}. Available items: {AvailableItemCount}",
            _player.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no armor available to reforge.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no armor to reforge.", ConsoleColor.Yellow);
            return;
        }

        var choice = _inputManager.SelectItem("Select armor to reforge", items, purpose: "reforge");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled armor reforging selection.",
                _player.Name);

            _outputManager.WriteLine("\nReforging cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmItemTransaction(choice, items, MerchantOptions.Reforge))
            return;

        var armor = (Armor)choice;

        var oldDefense = armor.DefensePower;
        var oldResistance = armor.Resistance;
        var goldBefore = _player.AvailableGold();

        _logger.LogTrace(
            "Player {PlayerName} is attempting to reforge armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Resistance before: {ResistanceBefore}",
            _player.Name, armor.Name, armor.Id, oldDefense, oldResistance);

        try
        {
            armor.Reforge();
        }
        catch (ItemReforgeException ex)
        {
            _logger.LogDebug(
                "Reforging of armor {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                armor.Name, _player.Name, armor.Id, ex.Message);

            _outputManager.WriteLine($"\nUnable to reforge armor: {ex.Message}", ConsoleColor.Red);

            DisplayFailedServiceCost(goldBefore);
            return;
        }

        _logger.LogDebug(
            "Player {PlayerName} reforged armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}",
            _player.Name, armor.Name, armor.Id, oldDefense, armor.DefensePower,
            oldResistance, armor.Resistance, goldBefore - _player.AvailableGold());

        _outputManager.WriteLine(
            $"\n{armor.Name} has been reforged!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            $"LVL: {armor.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
            ConsoleColor.Green);
    }

    private void EnchantItems()
    {
        var items = _player.Inventory.Items
            .Where(CanEnchant)
            .ToList();

        _logger.LogTrace(
            "Evaluated items available for enchantment for player {PlayerName}. Available items: {AvailableItemCount}, Player level: {PlayerLevel}",
            _player.Name, items.Count, _player.Level);

        if (items.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no items available to enchant.",
                _player.Name);

            _outputManager.WriteLine("\nYou have no items to enchant.", ConsoleColor.Yellow);
            return;
        }

        var choice = _inputManager.SelectItem("Select an item to enchant", items, purpose: "enchant");

        if (choice == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item enchantment selection.",
                _player.Name);

            _outputManager.WriteLine("\nEnchantment cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmItemTransaction(choice, items, MerchantOptions.Enchant))
            return;

        _logger.LogTrace(
            "Player {PlayerName} is attempting to enchant item {ItemName}. Item ID: {ItemId}, Required level: {RequiredLevel}",
            _player.Name, choice.Name, choice.Id, choice.RequiredLevel);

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

    private void EnchantWeapon(Weapon weapon)
    {
        var oldLevel = weapon.RequiredLevel;
        var oldAttack = weapon.AttackPower;
        var goldBefore = _player.AvailableGold();

        if (!TryEnchant(weapon, goldBefore))
            return;

        _logger.LogDebug(
            "Player {PlayerName} enchanted weapon {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Attack before: {AttackBefore}, Attack after: {AttackAfter}, Gold spent: {GoldSpent}",
            _player.Name, weapon.Name, weapon.Id, oldLevel, weapon.RequiredLevel,
            oldAttack, weapon.AttackPower, goldBefore - _player.AvailableGold());

        _outputManager.WriteLine($"\n{weapon.Name} has been enchanted!", ConsoleColor.Green);

        _outputManager.WriteLine(
            $"LVL: {oldLevel} --> {weapon.RequiredLevel} | ATK: {oldAttack} --> {weapon.AttackPower}",
            ConsoleColor.Green);
    }

    private void EnchantArmor(Armor armor)
    {
        var oldLevel = armor.RequiredLevel;
        var oldDefense = armor.DefensePower;
        var oldResistance = armor.Resistance;
        var goldBefore = _player.AvailableGold();

        if (!TryEnchant(armor, goldBefore))
            return;

        _logger.LogDebug(
            "Player {PlayerName} enchanted armor {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}",
            _player.Name, armor.Name, armor.Id, oldLevel, armor.RequiredLevel,
            oldDefense, armor.DefensePower, oldResistance, armor.Resistance,
            goldBefore - _player.AvailableGold());

        _outputManager.WriteLine($"\n{armor.Name} has been enchanted!", ConsoleColor.Green);

        _outputManager.WriteLine(
            $"LVL: {oldLevel} --> {armor.RequiredLevel} | DEF: {oldDefense} --> {armor.DefensePower} | RES: {oldResistance} --> {armor.Resistance}",
            ConsoleColor.Green);
    }

    private bool TryEnchant(Item item, decimal goldBefore)
    {
        try
        {
            ((IEnchantable)item).Enchant();
            return true;
        }
        catch (ItemEnchantmentException ex)
        {
            _logger.LogDebug(
                "Enchantment of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                item.Name, _player.Name, item.Id, ex.Message);

            _outputManager.WriteLine($"\nUnable to enchant item: {ex.Message}", ConsoleColor.Red);

            DisplayFailedServiceCost(goldBefore);
            return false;
        }
    }

    private void DisplayFailedServiceCost(decimal goldBefore)
    {
        var goldSpent = goldBefore - _player.AvailableGold();

        _outputManager.WriteLine(
            goldSpent > 0 ? $"The unsuccessful attempt cost {goldSpent:F2} gold." : "No gold was charged.",
            ConsoleColor.Yellow);
    }


    private void RefreshStock()
    {
        var price = _merchant.StockRefreshPrice(_merchantLevel);

        _logger.LogTrace(
            "Evaluated merchant stock refresh for player {PlayerName}. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}",
            _player.Name, price, _player.AvailableGold());

        if (!CanAffordStockRefresh(price))
            return;

        if (!_inputManager.ConfirmAction($"refreshing merchant stock for {price:F2} gold"))
        {
            _logger.LogTrace(
                "Player {PlayerName} cancelled merchant stock refresh. Refresh price: {RefreshPrice}",
                _player.Name, price);

            _outputManager.WriteLine("\nStock refresh cancelled.", ConsoleColor.Yellow);
            return;
        }

        // Ensure the player is not charged a different price
        // from the one presented during confirmation.
        if (_merchant.StockRefreshPrice(_merchantLevel) != price)
        {
            _logger.LogDebug(
                "Merchant stock refresh price changed before confirmation for player {PlayerName}. Previous price: {PreviousPrice}, Current price: {CurrentPrice}",
                _player.Name, price, _merchant.StockRefreshPrice(_merchantLevel));

            _outputManager.WriteLine(
                "\nThe stock refresh price has changed. Please select Refresh Stock again.",
                ConsoleColor.Yellow);

            return;
        }

        // Revalidate affordability after confirmation.
        if (!CanAffordStockRefresh(price))
            return;

        var goldBefore = _player.AvailableGold();

        _player.ConsumeGold(price);

        _logger.LogTrace(
            "Collected merchant stock refresh payment from player {PlayerName}. Payment: {GoldPaid}, Remaining gold: {CurrentGold}",
            _player.Name, price, _player.AvailableGold());

        try
        {
            _merchant.RefreshMerchantStock(_merchantLevel);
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
            _player.AvailableGold(), _merchant.StockRefreshPrice(_merchantLevel));

        _outputManager.WriteLine(
            $"\nMerchant stock refreshed for {price:F2} gold!",
            ConsoleColor.Green);
    }

    private bool CanAffordStockRefresh(decimal price)
    {
        var availableGold = _player.AvailableGold();

        if (availableGold >= price)
            return true;

        _logger.LogDebug(
            "Merchant stock refresh rejected for player {PlayerName} due to insufficient gold. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}",
            _player.Name, price, availableGold);

        _outputManager.WriteLine(
            $"\nYou are short by {price - availableGold:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red);

        return false;
    }

    private bool ConfirmItemTransaction(
        Item item,
        IReadOnlyList<Item> offeredItems,
        MerchantOptions option)
    {
        if (!ValidateItemSelection(item, offeredItems, option))
            return false;

        var price = GetTransactionPrice(item, option);

        var action = option switch
        {
            MerchantOptions.Buy => "purchasing",
            MerchantOptions.Sell => "selling",
            MerchantOptions.Purify => "purifying",
            MerchantOptions.Reforge => "reforging",
            MerchantOptions.Enchant => "enchanting",
            _ => throw new ArgumentOutOfRangeException(nameof(option))
        };

        if (option == MerchantOptions.Sell &&
            item is IEquippable { EquippedRune: not null } equippable)
        {
            var rune = equippable.EquippedRune.InventoryRune;

            _outputManager.WriteLine(
                $"\nThe attached {rune.Rune.Name} (Tier {rune.Tier}) will also be sold.",
                ConsoleColor.Yellow);
        }

        if (option is MerchantOptions.Reforge or MerchantOptions.Enchant)
        {
            _outputManager.WriteLine(
                "\nThis service may fail and still consume gold.",
                ConsoleColor.Yellow);
        }

        var confirmed = _inputManager.ConfirmAction(
            $"{action} {item.Name} for {price:F2} gold");

        _logger.LogTrace(
            "Player {PlayerName} responded to merchant transaction confirmation. Merchant option: {MerchantOption}, Item: {ItemName}, Item ID: {ItemId}, Price: {Price}, Confirmed: {IsConfirmed}",
            _player.Name, option, item.Name, item.Id, price, confirmed);

        if (!confirmed)
        {
            _outputManager.WriteLine("\nTransaction cancelled.", ConsoleColor.Yellow);
            return false;
        }

        // The selected item must still be available and eligible
        // after confirmation.
        if (!ValidateItemSelection(item, offeredItems, option))
            return false;

        var currentPrice = GetTransactionPrice(item, option);

        if (currentPrice != price)
        {
            _logger.LogDebug(
                "Merchant transaction price changed before execution for player {PlayerName}. Merchant option: {MerchantOption}, Item: {ItemName}, Previous price: {PreviousPrice}, Current price: {CurrentPrice}",
                _player.Name, option, item.Name, price, currentPrice);

            _outputManager.WriteLine(
                "\nThe transaction price has changed. Please select the item again.",
                ConsoleColor.Yellow);

            return false;
        }

        return true;
    }

    private bool ValidateItemSelection(
        Item item,
        IReadOnlyList<Item> offeredItems,
        MerchantOptions option)
    {
        var wasOffered = ContainsItem(offeredItems, item);
        var owned = ContainsItem(_player.Inventory.Items, item);

        var hasValidInventory = owned &&
                                ReferenceEquals(item.Inventory, _player.Inventory);

        var isAvailable = option switch
        {
            MerchantOptions.Buy =>
                ContainsItem(_merchant.GetMerchantItems(), item) && !owned,

            MerchantOptions.Sell =>
                owned,

            MerchantOptions.Purify =>
                hasValidInventory && CanPurify(item),

            MerchantOptions.Reforge =>
                hasValidInventory && CanReforge(item),

            MerchantOptions.Enchant =>
                hasValidInventory && CanEnchant(item),

            _ => false
        };

        if (wasOffered && isAvailable)
            return true;

        if (option == MerchantOptions.Sell && !owned)
        {
            var exception = new ItemNotFoundException(
                $"You do not have {item.Name} in your inventory.");

            _logger.LogWarning(exception,
                "Sale failed because item {ItemName} was not found in the inventory of player {PlayerName}. Item ID: {ItemId}",
                item.Name, _player.Name, item.Id);
        }
        else
        {
            _logger.LogDebug(
                "Merchant item selection is no longer available for player {PlayerName}. Merchant option: {MerchantOption}, Item: {ItemName}, Item ID: {ItemId}",
                _player.Name, option, item.Name, item.Id);
        }

        _outputManager.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow);

        return false;
    }

    private static bool ContainsItem(IEnumerable<Item> items, Item selectedItem)
    {
        return items.Any(item => ReferenceEquals(item, selectedItem));
    }

    private static decimal GetTransactionPrice(Item item, MerchantOptions option)
    {
        return option switch
        {
            MerchantOptions.Buy => item.GetBuyPrice(),
            MerchantOptions.Sell => item.GetSellPrice(),
            MerchantOptions.Purify => ((ICursable)item).GetPurificationPrice(),
            MerchantOptions.Reforge => ((IReforgable)item).GetReforgePrice(),
            MerchantOptions.Enchant => ((IEnchantable)item).GetEnchantmentPrice(),
            _ => throw new ArgumentOutOfRangeException(nameof(option))
        };
    }

    private List<(string Label, MerchantOptions Option)> GetMenuOptions()
    {
        var options = new List<(string Label, MerchantOptions Option)>
        {
            ("Buy Items", MerchantOptions.Buy),
            ("Sell Items", MerchantOptions.Sell)
        };

        if (_player.Inventory.Items.Any(CanPurify))
        {
            options.Add(("Purify Items", MerchantOptions.Purify));
        }

        if (_player.Inventory.Items.Any(CanReforge))
        {
            options.Add(("Reforge Armor", MerchantOptions.Reforge));
        }

        if (_player.Inventory.Items.Any(CanEnchant))
        {
            options.Add(("Enchant Items", MerchantOptions.Enchant));
        }

        options.Add(
            ($"Refresh Stock ({_merchant.StockRefreshPrice(_merchantLevel):F2} Gold)", MerchantOptions.Refresh));

        return options;
    }

    private static bool CanPurify(Item item)
    {
        return item is ICursable cursed && cursed.IsCursed();
    }

    private static bool CanReforge(Item item)
    {
        return item is Armor;
    }

    private bool CanEnchant(Item item)
    {
        return (item is (Weapon or Armor) and IEnchantable) &&
               item.RequiredLevel < _player.Level;
    }
}