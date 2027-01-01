using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public class InventoryDao(GameContext context) : IInventoryDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    // Legacy scalar updates only. Ownership changes use explicit operations below.
    public void UpdateInventory(Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inventory.Id);

        try
        {
            PlayerPersistenceValidator.ValidateBalances(inventory);
            // Read the persisted capacity and contents, even when the supplied
            // inventory is already tracked and contains staged scalar changes.
            var persisted = _context.Inventories.AsNoTracking()
                .Include(i => i.Items)
                .SingleOrDefault(i => i.Id == inventory.Id)
                ?? throw new InvalidOperationException($"Inventory {inventory.Id} could not be found.");

            InventoryCapacityRules.ValidateCapacityChange(persisted, inventory.Capacity);

            var saved = _context.Inventories.Find(inventory.Id)
                        ?? throw new InvalidOperationException($"Inventory {inventory.Id} could not be found.");
            saved.Gold = inventory.Gold;
            saved.Capacity = inventory.Capacity;
            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public List<Item> GetAvailableItems(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(player.Id);

        // Use the persisted inventory rather than a potentially stale or
        // partially loaded Player navigation supplied by the menu.
        var inventory = _context.Inventories.AsNoTracking()
            .Include(i => i.Items)
            .SingleOrDefault(i => i.PlayerId == player.Id)
            ?? throw new InvalidOperationException($"Inventory for player {player.Id} could not be found.");

        // Apply database ownership/protection filters first. Evaluate domain
        // rules in memory because subtype and per-type capacity checks are
        // not a simple SQL weight predicate.
        return AvailableItems().AsNoTracking()
            .ToList()
            .Where(item => InventoryCapacityRules.CanAddItem(inventory, item))
            .ToList();
    }

    private IQueryable<Item> AvailableItems() => _context.Items
        .Where(i => !i.IsCore && i.InventoryId == null && i.MonsterId == null)
        .Where(i => !_context.EquippedRunes.Any(e => e.WeaponId == i.Id || e.ArmorId == i.Id));

    public void AddItemToInventory(int playerId, int itemId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemId);

        try
        {
            var inventory = LoadInventory(playerId);
            var item = AvailableItems().SingleOrDefault(i => i.Id == itemId)
                       ?? throw new InventoryException("The item is protected, owned, runed, or no longer available.");

            inventory.AddItem(item);

            // An older unowned equipment record may still carry an equipped flag.
            if (item is IEquippable equipment)
                equipment.Unequip();

            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void RemoveItemFromInventory(int playerId, int itemId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemId);

        try
        {
            var inventory = LoadInventory(playerId);
            var item = inventory.Items.SingleOrDefault(i => i.Id == itemId)
                       ?? throw new ItemNotFoundException("The item does not belong to this inventory.");

            // Explicitly load the attachment, its stack and all other attached copies.
            var attachments = _context.EquippedRunes
                .Include(e => e.InventoryRune)
                .ThenInclude(ir => ir.EquippedRunes)
                .Where(e => e.WeaponId == itemId || e.ArmorId == itemId)
                .ToList();

            if (attachments.Count > 1)
                throw new InventoryException("The item has inconsistent equipped rune ownership.");

            if (attachments.SingleOrDefault() is { } attachment)
            {
                var stack = attachment.InventoryRune;
                if (item is not IEquippable equipment ||
                    attachment.InventoryId != inventory.Id ||
                    (item is Weapon && attachment.WeaponId != item.Id) ||
                    (item is Armor && attachment.ArmorId != item.Id) ||
                    stack.Quantity < 1 || stack.Quantity < stack.EquippedRunes.Count)
                {
                    throw new InventoryException("The item has inconsistent equipped rune ownership.");
                }

                stack.RemoveEquippedRune(attachment);
                _context.EquippedRunes.Remove(attachment);
                equipment.RemoveRune();

                if (stack.Quantity == 0)
                    _context.InventoryRunes.Remove(stack);
            }

            if (item is IEquippable equippedItem)
                equippedItem.Unequip();

            // Administrative removal releases the physical item, not a sale.
            inventory.RemoveItem(item);
            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private Inventory LoadInventory(int playerId) => _context.Inventories
        .Include(i => i.Items)
        .SingleOrDefault(i => i.PlayerId == playerId)
        ?? throw new InvalidOperationException($"Inventory for player {playerId} could not be found.");
}