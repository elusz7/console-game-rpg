using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao;

public class ItemDao(GameContext context) : IItemDao
{
    private readonly GameContext _context = context
                                            ?? throw new ArgumentNullException(nameof(context));
    public string SortOrder { get; set; } = "ASC"; // Default sort order

    public void AddItem(Item item)
    {
        SaveItem(item, isNew: true);
    }

    public void UpdateItem(Item item)
    {
        SaveItem(item, isNew: false);
    }

    private void SaveItem(Item item, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(item);

        try
        {
            if (isNew)
            {
                if (item.IsCore)
                    throw new InvalidOperationException(
                        "Core game items cannot be created through administration.");
            }
            else
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item.Id);

                EnsureItemIsNotCore(item.Id, "modified");

                if (item.IsCore)
                    throw new InvalidOperationException(
                        "Custom items cannot be converted into core game items.");
            }

            if ((item.InventoryId.HasValue || item.Inventory != null) &&
                (item.MonsterId.HasValue || item.Monster != null))
            {
                throw new InvalidOperationException(
                    "An item cannot belong to both an inventory and a monster.");
            }

            if (isNew)
                _context.Items.Add(item);
            else
                _context.Items.Update(item);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }
    
    private void EnsureItemIsNotCore(int itemId, string action)
    {
        bool? isCore = _context.Items
            .AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => (bool?)item.IsCore)
            .SingleOrDefault();

        if (!isCore.HasValue)
            throw new InvalidOperationException(
                $"Item {itemId} could not be found.");

        if (isCore.Value)
            throw new InvalidOperationException(
                $"Core game items cannot be {action}.");
    }

    public void DeleteItem(Item item)
{
    ArgumentNullException.ThrowIfNull(item);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item.Id);

    try
    {
        EnsureItemIsNotCore(item.Id, "deleted");

        var dbItem = _context.Items.Find(item.Id)
                     ?? throw new InvalidOperationException(
                         $"Item {item.Id} could not be found.");

        if (dbItem.IsCore)
            throw new InvalidOperationException(
                "Core game items cannot be deleted.");

        // Load the attachment and all copies equipped from its owning stack explicitly.
        var attachments = _context.EquippedRunes
            .Include(e => e.InventoryRune)
            .ThenInclude(ir => ir.EquippedRunes)
            .Where(e => e.WeaponId == dbItem.Id || e.ArmorId == dbItem.Id)
            .ToList();

        if (attachments.Count > 1)
            throw new InvalidOperationException(
                "Item has inconsistent equipped rune ownership.");

        if (attachments.SingleOrDefault() is { } equippedRune)
        {
            var stack = equippedRune.InventoryRune;

            if (dbItem is not IEquippable equipment ||
                dbItem.InventoryId != equippedRune.InventoryId ||
                (dbItem is Weapon && equippedRune.WeaponId != dbItem.Id) ||
                (dbItem is Armor && equippedRune.ArmorId != dbItem.Id) ||
                stack.Quantity < 1 ||
                stack.Quantity < stack.EquippedRunes.Count)
            {
                throw new InvalidOperationException(
                    "Item has inconsistent equipped rune ownership.");
            }

            // Deleting equipment destroys its attached copy; other copies remain.
            stack.RemoveEquippedRune(equippedRune);
            _context.EquippedRunes.Remove(equippedRune);
            equipment.RemoveRune();

            if (stack.Quantity == 0)
                _context.InventoryRunes.Remove(stack);
        }

        _context.Items.Remove(dbItem);

        CoreDefinitionProtection.SaveChanges(_context);
    }
    catch
    {
        _context.ChangeTracker.Clear();
        throw;
    }
}

    public List<Item> GetItemsByName(string name)
    {
        var matchingItems = _context.Items
            .Where(i => EF.Functions.Like(i.Name, $"%{name}%"))
            .Include(i => i.Inventory)
            .ThenInclude(i => i!.Player)
            .ToList();

        return SortOrder switch
        {
            "ASC" => [.. matchingItems.OrderBy(i => i.Name)],
            "DESC" => [.. matchingItems.OrderByDescending(i => i.Name)],
            _ => matchingItems
        };
    }

    public List<Item> GetAllItems()
    {
        var items = _context.Items.Include(i => i.Inventory).ThenInclude(i => i!.Player).ToList();

        return SortOrder switch
        {
            "ASC" => [.. items.OrderBy(i => i.Name)],
            "DESC" => [.. items.OrderByDescending(i => i.Name)],
            _ => items
        };
    }

    public List<Item> GetAllNonCoreItems()
    {
        var query = _context.Items
            .Where(i => !i.IsCore);

        query = SortOrder switch
        {
            "ASC" => query.OrderBy(i => i.Name),
            "DESC" => query.OrderByDescending(i => i.Name),
            _ => query
        };

        return
        [
            .. query
                .Include(i => i.Inventory)
                .ThenInclude(i => i!.Player)
        ];
    }

    public List<Item> GetItemsByType(ItemType type)
    {
        var ascending = SortOrder == "ASC";

        IQueryable<Item> query = type switch
        {
            ItemType.Weapon => ascending
                ? _context.Items.OfType<Weapon>().OrderBy(w => w.AttackPower)
                : _context.Items.OfType<Weapon>().OrderByDescending(w => w.AttackPower),

            ItemType.Armor => ascending
                ? _context.Items.OfType<Armor>().OrderBy(a => a.DefensePower)
                : _context.Items.OfType<Armor>().OrderByDescending(a => a.DefensePower),

            ItemType.Valuable => ascending
                ? _context.Items.OfType<Valuable>().OrderBy(v => v.Value)
                : _context.Items.OfType<Valuable>().OrderByDescending(v => v.Value),

            ItemType.Consumable => ascending
                ? _context.Items.OfType<Consumable>().OrderBy(c => c.Power)
                : _context.Items.OfType<Consumable>().OrderByDescending(c => c.Power),

            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported item type.")
        };

        return
        [
            .. query
                .Include(i => i.Inventory)
                .ThenInclude(inv => inv!.Player)
        ];
    }

    public List<Item> GetItemsAvailableAtLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var coreItems = _context.Items
            .AsNoTracking()
            .Where(item => item.IsCore && item.RequiredLevel >= 1);

        var maximumFunctionalLevel = coreItems
            .Where(item => item is Weapon || item is Armor || item is Consumable)
            .Max(item => (int?)item.RequiredLevel) ?? 1;

        var effectiveLevel = Math.Min(level, maximumFunctionalLevel);

        var minimumItemLevel = Math.Max(1, effectiveLevel - 5);
        var minimumValuableLevel = Math.Max(1, effectiveLevel - 7);

        return
        [
            .. coreItems.Where(item =>
                item.RequiredLevel <= level &&
                ((item is Valuable && item.RequiredLevel >= minimumValuableLevel) ||
                 item.RequiredLevel >= minimumItemLevel))
        ];
    }
}