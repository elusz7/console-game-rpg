using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.Rules;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.GameDao;

public class ItemDao(GameContext context) : IItemDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));
    public string SortOrder { get; set; } = "ASC"; // Default sort order

    public void AddItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        // EF normally assigns the discriminator. Set it explicitly only when
        // omitted on a new draft; never replace an incorrect discriminator.
        var originalDiscriminator = item.ItemType;

        try
        {
            if (item.IsCore)
                throw new InvalidOperationException("Core game items cannot be created through administration.");

            if (item.Id != 0)
                throw new InvalidOperationException("Item creation requires a new item.");

            if (string.IsNullOrEmpty(item.ItemType))
                item.ItemType = ItemDefinitionRules.GetDiscriminator(item);

            ItemDefinitionRules.ValidateForCreation(item, requireUsable: true);

            if (item is Consumable && item.Durability > Consumable.MAX_USES)
                throw new InvalidOperationException($"A consumable cannot have more than {Consumable.MAX_USES} uses.");

            _context.Items.Add(item);
            EnsureOnlyTargetChanges(item, isNew: true);
            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            item.ItemType = originalDiscriminator;
            throw;
        }
    }

    public void UpdateItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        try
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item.Id);

            // Tracked entities may already contain staged edits. Read the actual
            // persisted row without tracking to obtain the original values.
            var persisted = _context.Items.AsNoTracking()
                .SingleOrDefault(i => i.Id == item.Id)
                ?? throw new InvalidOperationException($"Item {item.Id} could not be found.");

            if (persisted.IsCore)
                throw new InvalidOperationException("Core game items cannot be modified.");

            if (item.IsCore)
                throw new InvalidOperationException("Custom items cannot be converted into core game items.");

            ItemDefinitionRules.ValidateForPersistence(item);
            EnsureRuntimeStateUnchanged(persisted, item);
            ValidateOwnedItemEdit(persisted, item);

            var saved = _context.Items.Find(item.Id)
                ?? throw new InvalidOperationException($"Item {item.Id} could not be found.");

            if (!ReferenceEquals(saved, item))
            {
                // Do not attach the supplied graph. Use the authoritative tracked
                // entity, and guard against a second, already-mutated instance.
                EnsureRuntimeStateUnchanged(persisted, saved);
            }

            ApplyDefinition(item, saved);

            // SaveChanges also sees other tracked entities. Fail closed if a
            // relationship, runtime field or unrelated entity has pending edits.
            EnsureOnlyTargetChanges(saved, isNew: false);
            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private void EnsureRuntimeStateUnchanged(Item persisted, Item proposed)
    {
        if (ItemDefinitionRules.GetDiscriminator(persisted) != ItemDefinitionRules.GetDiscriminator(proposed) ||
            persisted.ItemType != proposed.ItemType)
            throw new InvalidOperationException("An item's concrete type cannot be changed.");

        if (persisted.IsCore != proposed.IsCore)
            throw new InvalidOperationException("An item's core status cannot be changed.");

        if (persisted.InventoryId != proposed.InventoryId || persisted.MonsterId != proposed.MonsterId)
            throw new InvalidOperationException("Item ownership must be changed through the appropriate ownership operation.");

        if (proposed.Inventory != null && proposed.Inventory.Id != persisted.InventoryId ||
            proposed.Monster != null && proposed.Monster.Id != persisted.MonsterId)
            throw new InvalidOperationException("The supplied item owner does not match the persisted owner.");

        if (persisted.Durability != proposed.Durability)
            throw new InvalidOperationException("Item durability cannot be changed through definition management.");

        if (persisted is ICursable originalCurse && proposed is ICursable proposedCurse &&
            originalCurse.IsCursed() != proposedCurse.IsCursed())
            throw new InvalidOperationException("Item curse state cannot be changed through definition management.");

        if (persisted is IEquippable originalEquipment && proposed is IEquippable proposedEquipment)
        {
            if (originalEquipment.IsEquipped() != proposedEquipment.IsEquipped())
                throw new InvalidOperationException("Item equipped state cannot be changed through definition management.");

            // An unloaded attachment reference is allowed. A supplied reference
            // must describe the same persisted attachment; it is never attached
            // from the proposed graph.
            if (proposedEquipment.EquippedRune is { } rune &&
                !_context.EquippedRunes.AsNoTracking().Any(e =>
                    e.Id == rune.Id &&
                    e.InventoryId == rune.InventoryId &&
                    e.RuneId == rune.RuneId &&
                    e.Tier == rune.Tier &&
                    e.WeaponId == rune.WeaponId &&
                    e.ArmorId == rune.ArmorId &&
                    (e.WeaponId == persisted.Id || e.ArmorId == persisted.Id)))
                throw new InvalidOperationException("An item's equipped rune cannot be changed through definition management.");
        }

        if (persisted is Armor originalArmor && proposed is Armor proposedArmor &&
            originalArmor.IsEquipped() && originalArmor.ArmorType != proposedArmor.ArmorType)
            throw new InvalidOperationException("Unequip this armor before changing its armor type.");
    }

    private void ValidateOwnedItemEdit(Item persisted, Item proposed)
    {
        if (persisted.InventoryId is not int inventoryId)
            return;

        // The caller may have no owner navigation or only a partial collection.
        // Never validate against that graph or against already-edited tracked rows.
        var inventory = _context.Inventories.AsNoTracking()
            .Include(i => i.Items)
            .SingleOrDefault(i => i.Id == inventoryId)
            ?? throw new InvalidOperationException($"Inventory {inventoryId} could not be found.");

        var original = inventory.Items.SingleOrDefault(i => i.Id == persisted.Id)
            ?? throw new InvalidOperationException("The item does not belong to its persisted inventory.");

        InventoryCapacityRules.ValidateItemEdit(inventory, original, proposed.Weight,
            (proposed as Consumable)?.ConsumableType);
    }

    private static void ApplyDefinition(Item source, Item destination)
    {
        destination.Name = source.Name;
        destination.Description = source.Description;
        destination.RequiredLevel = source.RequiredLevel;
        destination.Value = source.Value;
        destination.Weight = source.Weight;

        switch (source)
        {
            case Weapon weapon when destination is Weapon savedWeapon:
                savedWeapon.DamageType = weapon.DamageType;
                savedWeapon.AttackPower = weapon.AttackPower;
                break;

            case Armor armor when destination is Armor savedArmor:
                savedArmor.ArmorType = armor.ArmorType;
                savedArmor.DefensePower = armor.DefensePower;
                savedArmor.Resistance = armor.Resistance;
                break;

            case Consumable consumable when destination is Consumable savedConsumable:
                savedConsumable.ConsumableType = consumable.ConsumableType;
                savedConsumable.Power = consumable.Power;
                break;
        }
    }

    private void EnsureOnlyTargetChanges(Item target, bool isNew)
    {
        _context.ChangeTracker.DetectChanges();

        foreach (var entry in _context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
                continue;

            if (!ReferenceEquals(entry.Entity, target))
                throw new InvalidOperationException("Item definition writes cannot include other pending entity changes.");

            if (isNew)
            {
                if (entry.State != EntityState.Added)
                    throw new InvalidOperationException("A new item must be inserted.");
                continue;
            }

            if (entry.State != EntityState.Modified ||
                entry.Properties.Any(p => p.IsModified && !IsEditableProperty(target, p.Metadata.Name)))
                throw new InvalidOperationException("Item definition writes cannot modify runtime or ownership state.");
        }
    }

    private static bool IsEditableProperty(Item item, string property)
    {
        if (property is nameof(Item.Name) or nameof(Item.Description) or nameof(Item.RequiredLevel) or
            nameof(Item.Value) or nameof(Item.Weight))
            return true;

        return item switch
        {
            Weapon => property is nameof(Weapon.AttackPower) or nameof(Weapon.DamageType),
            Armor => property is nameof(Armor.DefensePower) or nameof(Armor.Resistance) or nameof(Armor.ArmorType),
            Consumable => property is nameof(Consumable.Power) or nameof(Consumable.ConsumableType),
            _ => false
        };
    }

    private void EnsureItemIsNotCore(int itemId, string action)
    {
        bool? isCore = _context.Items
            .AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => (bool?)item.IsCore)
            .SingleOrDefault();

        if (!isCore.HasValue)
            throw new InvalidOperationException($"Item {itemId} could not be found.");

        if (isCore.Value)
            throw new InvalidOperationException($"Core game items cannot be {action}.");
    }

    public void DeleteItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item.Id);

        try
        {
            EnsureItemIsNotCore(item.Id, "deleted");

            var dbItem = _context.Items.Find(item.Id)
                         ?? throw new InvalidOperationException($"Item {item.Id} could not be found.");

            if (dbItem.IsCore)
                throw new InvalidOperationException("Core game items cannot be deleted.");

            // Load the attachment and all copies equipped from its owning stack explicitly.
            var attachments = _context.EquippedRunes
                .Include(e => e.InventoryRune)
                .ThenInclude(ir => ir.EquippedRunes)
                .Where(e => e.WeaponId == dbItem.Id || e.ArmorId == dbItem.Id)
                .ToList();

            if (attachments.Count > 1)
                throw new InvalidOperationException("Item has inconsistent equipped rune ownership.");

            if (attachments.SingleOrDefault() is { } equippedRune)
            {
                var stack = equippedRune.InventoryRune;

                if (dbItem is not IEquippable equipment ||
                    dbItem.InventoryId != equippedRune.InventoryId ||
                    (dbItem is Weapon && equippedRune.WeaponId != dbItem.Id) ||
                    (dbItem is Armor && equippedRune.ArmorId != dbItem.Id) ||
                    stack.Quantity < 1 || stack.Quantity < stack.EquippedRunes.Count)
                {
                    throw new InvalidOperationException("Item has inconsistent equipped rune ownership.");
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
    
    public List<Item> GetDungeonReward(int level, ArchetypeType archetypeType)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (!Enum.IsDefined(archetypeType))
            throw new ArgumentOutOfRangeException(nameof(archetypeType));

        var rewardLevel = level == int.MaxValue ? int.MaxValue : level + 1;

        var availableItems = _context.Items
            .AsNoTracking()
            .Where(item =>
                item.IsCore &&
                item.RequiredLevel >= 1 &&
                item.RequiredLevel <= rewardLevel &&
                (item is Weapon || item is Armor))
            .OrderBy(item => item.Id)
            .ToList();

        var compatibleItems = availableItems
            .Where(item => item switch
            {
                Weapon weapon => PlayerEquipmentManager.IsWeaponDamageTypeCompatible(
                    archetypeType, weapon.DamageType),

                Armor => true,

                _ => false
            })
            .ToList();

        if (compatibleItems.Count == 0)
            return [];

        var maximumAvailableLevel = compatibleItems.Max(item => item.RequiredLevel);

        return
        [
            .. compatibleItems.Where(item => item.RequiredLevel == maximumAvailableLevel)
        ];
    }
    
    public List<Item> GetHealingConsumablesAtLevel(int level)
    {
        return GetItemsAvailableAtLevel(level)
            .OfType<Consumable>()
            .Where(item => item.ConsumableType == ConsumableType.Health)
            .OrderBy(item => item.Id)
            .Cast<Item>()
            .ToList();
    }
    
    public List<Item> GetValuablesAvailableAtLevel(int level)
    {
        return GetItemsAvailableAtLevel(level)
            .OfType<Valuable>()
            .OrderBy(item => item.Id)
            .Cast<Item>()
            .ToList();
    }
}