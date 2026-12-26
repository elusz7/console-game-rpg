using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Menus;

public class InventoryMenu(IInputManager inputManager, IOutputManager outputManager, ItemManagement itemManagement, InventoryManagement inventoryManagement, IItemDao itemDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ItemManagement _itemManagement = itemManagement ?? throw new ArgumentNullException(nameof(itemManagement));
    private readonly InventoryManagement _inventoryManagement = inventoryManagement ?? throw new ArgumentNullException(nameof(inventoryManagement));
    private readonly IItemDao _itemDao = itemDao ?? throw new ArgumentNullException(nameof(itemDao));

    public void InventoryMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Inventory Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Browse Items"
                                     + "\n2. Search by Name"
                                     + "\n3. Create Item"
                                     + "\n4. Edit Item"
                                     + "\n5. Delete Item"
                                     + "\n6. Manage Player Inventory"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(6, allowBack: true))
            {
                case 1:
                    BrowseItems();
                    break;
                case 2:
                    SearchByName();
                    break;
                case 3:
                    _itemManagement.CreateItem();
                    break;
                case 4:
                    _itemManagement.EditItem();
                    break;
                case 5:
                    _itemManagement.DeleteItem();
                    break;
                case 6:
                    _inventoryManagement.Menu();
                    break;
                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }
    
    private void BrowseItems()
    {
        DisplayItems(_itemDao.GetAllItems(), "All Items");
    }

    private void SearchByName()
    {
        var name = _inputManager.ReadOptionalString("Enter item name to find");

        if (name == null)
        {
            _outputManager.WriteLine("Item search cancelled.");
            return;
        }

        DisplayItems(_itemDao.GetItemsByName(name), $"Items Matching [{name}]");
    }

    private void DisplayItems(List<Item> items, string heading)
    {
        _outputManager.WriteLine($"\n=== {heading} ===", ConsoleColor.Cyan);

        if (items.Count == 0)
        {
            _outputManager.WriteLine("No items found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Items found: {items.Count}");

        _inputManager.Viewer(items,
            ColorfulToStringHelper.ItemToString, "",
            ColorfulToStringHelper.GetItemColor);
    }
}