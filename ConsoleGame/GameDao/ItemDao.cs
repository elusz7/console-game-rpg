using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Items;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao;

public class ItemDao(GameContext context) : IItemDao
{
    private readonly GameContext _context = context;
    public string SortOrder { get; set; } = "ASC"; // Default sort order

    public void AddItem(Item item)
    {
        _context.Items.Add(item);
        _context.SaveChanges();
    }

    public void UpdateItem(Item item)
    {
        _context.Items.Update(item);
        _context.SaveChanges();
    }

    public void DeleteItem(Item item)
    {
        if (item.IsCore)
            throw new InvalidOperationException("Core game items cannot be deleted.");

        _context.Items.Remove(item);
        _context.SaveChanges();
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