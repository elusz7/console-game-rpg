using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public class PlayerDao(GameContext context) : IPlayerDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public void AddPlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            player.Level);

        var runtimeArchetype = player.Archetype;
        var originalArchetypeId = player.ArchetypeId;

        // Resolve the original archetype definition.
        var archetypeId = player.ArchetypeId > 0
            ? player.ArchetypeId
            : runtimeArchetype?.Id ?? 0;

        var existingDefinition = archetypeId > 0;

        Archetype definition;

        if (existingDefinition)
        {
            definition = _context.Archetypes
                             .Include(a => a.Skills)
                             .SingleOrDefault(a => a.Id == archetypeId)
                         ?? throw new InvalidOperationException($"Archetype {archetypeId} could not be found.");
        }
        else
        {
            definition = runtimeArchetype
                         ?? throw new InvalidOperationException("A player must have an archetype.");
        }

        // Prepare the independent runtime archetype before
        // committing anything to the database.
        var gameplayArchetype =
            existingDefinition &&
            runtimeArchetype != null &&
            !ReferenceEquals(runtimeArchetype, definition)
                ? runtimeArchetype
                : definition.CreateRuntimeArchetype(player.Level);

        try
        {
            // Only persist the original archetype definition.
            player.Archetype = definition;
            player.ArchetypeId = definition.Id;

            _context.Players.Add(player);
            _context.SaveChanges();
        }
        finally
        {
            DetachPlayerGraph(player);

            // Restore the original runtime reference.
            player.Archetype = runtimeArchetype ?? definition;
            player.ArchetypeId = originalArchetypeId;
        }

        // Synchronize the generated definition ID if necessary.
        gameplayArchetype.Id = definition.Id;

        player.Archetype = gameplayArchetype;
        player.ArchetypeId = definition.Id;
    }
    
    private void DetachPlayerGraph(Player player)
    {
        var inventory = player.Inventory;

        var entries = _context.ChangeTracker
            .Entries()
            .Where(entry =>
                ReferenceEquals(entry.Entity, player) ||
                ReferenceEquals(entry.Entity, inventory) ||
                (
                    entry.Entity is Item item &&
                    (
                        ReferenceEquals(item.Inventory, inventory) ||
                        inventory.Id > 0 &&
                        item.InventoryId == inventory.Id
                    ) ||
                    entry.Entity is InventoryRune rune &&
                    inventory.Runes.Any(r =>
                        ReferenceEquals(r, rune)) ||
                    entry.Entity is InventoryIngredient ingredient &&
                    inventory.Ingredients.Any(i =>
                        ReferenceEquals(i, ingredient)) ||
                    entry.Entity is EquippedRune equippedRune &&
                    inventory.Runes.Any(r =>
                        r.EquippedRunes.Any(e =>
                            ReferenceEquals(e, equippedRune)))
                ))
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }
    
    private IQueryable<Player> PlayerGraph()
    {
        return _context.Players
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Items)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.EquippedRunes)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Ingredients)
                    .ThenInclude(ii => ii.Ingredient)
            .Include(p => p.Archetype)
                .ThenInclude(a => a.Skills);
    }

    public void UpdatePlayer(Player player)
    {
        // Save changes to the player and related entities already tracked by EF Core.
        _context.SaveChanges();
    }

    public void DeletePlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(player.Id);

        // Resolve the tracked database entity rather than
        // attaching the detached gameplay graph.
        var dbPlayer = _context.Players.Find(player.Id)
                       ?? throw new InvalidOperationException($"Player with ID {player.Id} could not be found.");

        _context.Players.Remove(dbPlayer);
        _context.SaveChanges();
    }

    public Player? GetPlayerByName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedName = name.ToUpperInvariant();

        var player = PlayerGraph().FirstOrDefault(p => p.Name.ToUpper() == normalizedName);

        player?.RebuildEquipment();

        return player;
    }
    
    public Player? GetPlayerById(int id)
    {
        var player = PlayerGraph()
            .FirstOrDefault(p => p.Id == id);

        player?.RebuildEquipment();

        return player;
    }

    public Player? GetPlayerByIdNoTracking(int playerId)
    {
        var player = PlayerGraph()
            .AsNoTrackingWithIdentityResolution()
            .FirstOrDefault(p => p.Id == playerId);

        if (player == null)
            return null;

        // Reconstruct progression from the original
        // archetype definition and persisted player level.
        player.Archetype = player.Archetype.CreateRuntimeArchetype(player.Level);

        player.RebuildEquipment();

        return player;
    }

    public List<Player> GetAllPlayers(string name)
    {
        return _context.Players
            .Include(p => p.Archetype)
            .Include(p => p.Inventory)
            .Where(p => EF.Functions.Like(
                p.Name,
                $"%{name}%"))
            .ToList();
    }

    public List<Player> GetAllPlayers()
    {
        return _context.Players
            .Include(p => p.Archetype)
            .Include(p => p.Inventory)
            .ToList();
    }

    public List<Archetype> GetDistinctPlayerArchetypes()
    {
        return
        [
            .. _context.Players
                .Select(p => p.Archetype)
                .Distinct()
        ];
    }

    public List<Player> GetPlayersByArchetypeId(int archetypeId)
    {
        return
        [
            .. _context.Players
                .Where(p => p.ArchetypeId == archetypeId)
        ];
    }

    public List<Player> GetPlayersByLevel(int level)
    {
        return
        [
            .. _context.Players
                .Where(p => p.Level == level)
        ];
    }

    public void SavePlayerState(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        ArgumentOutOfRangeException.ThrowIfNegative(player.Id);

        try
        {
            // A genuinely new player has not received a database ID.
            if (player.Id == 0)
            {
                AddPlayer(player);
                return;
            }

            SaveExistingPlayerState(player);
        }
        catch
        {
            // SaveChanges rolls back relational writes on failure, but it does
            // not reset the in-memory change tracker. Discard the failed unit
            // of work, including changes staged before SaveChanges was reached.
            // Gameplay uses a detached runtime graph, so a retry can rebuild
            // the persistence graph from the last committed database state.
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private void SaveExistingPlayerState(Player player)
    {
        // Load the tracked persistence representation.
        var dbPlayer = GetPlayerById(player.Id)
                       ?? throw new InvalidOperationException($"Player with ID {player.Id} could not be found.");

        // Copy the player's current progression and stats.
        dbPlayer.Level = player.Level;
        dbPlayer.MaxHealth = player.MaxHealth;

        // Synchronize inventory properties.
        dbPlayer.Inventory.Capacity = player.Inventory.Capacity;
        dbPlayer.Inventory.Gold = player.Inventory.Gold;

        // Continue with your existing inventory synchronization.

        // Remove saved items that are no longer in the current inventory.
        var itemsToRemove = dbPlayer.Inventory.Items
            .Where(savedItem => player.Inventory.Items.All(currentItem => currentItem.Id != savedItem.Id))
            .ToList();
        
        foreach (var item in itemsToRemove)
        {
            if (item is IEquippable equipment &&
                equipment.EquippedRune is { } equippedRune)
            {
                _context.EquippedRunes.Remove(equippedRune);
            }

            // Sold items should be deleted, not merely orphaned.
            _context.Items.Remove(item);
        }

        // Add new items and retain existing items.
        var itemPairs = new List<(Item Current, Item Saved)>();

        foreach (var currentItem in player.Inventory.Items)
        {
            var savedItem = currentItem.Id > 0
                ? dbPlayer.Inventory.Items
                    .FirstOrDefault(i => i.Id == currentItem.Id)
                : null;

            if (savedItem == null)
            {
                savedItem = CreatePersistenceItem(currentItem);
                savedItem.Inventory = dbPlayer.Inventory;
                savedItem.InventoryId = dbPlayer.Inventory.Id;

                dbPlayer.Inventory.Items.Add(savedItem);
            }
            else
            {
                savedItem.Name = currentItem.Name;
                savedItem.Value = currentItem.Value;
                savedItem.Description = currentItem.Description;
                savedItem.Durability = currentItem.Durability;
                savedItem.Weight = currentItem.Weight;
                savedItem.RequiredLevel = currentItem.RequiredLevel;
                // ItemType is the EF Core discriminator, not an editable item property.
                savedItem.IsCore = currentItem.IsCore;

                switch (currentItem)
                {
                    case Weapon currentWeapon
                        when savedItem is Weapon savedWeapon:
                        savedWeapon.AttackPower = currentWeapon.AttackPower;
                        savedWeapon.DamageType = currentWeapon.DamageType;
                        break;

                    case Armor currentArmor
                        when savedItem is Armor savedArmor:
                        savedArmor.DefensePower = currentArmor.DefensePower;
                        savedArmor.Resistance = currentArmor.Resistance;
                        savedArmor.ArmorType = currentArmor.ArmorType;
                        break;

                    case Consumable currentConsumable
                        when savedItem is Consumable savedConsumable:
                        savedConsumable.Power = currentConsumable.Power;
                        savedConsumable.ConsumableType =
                            currentConsumable.ConsumableType;
                        break;
                }

                CopyEquipped(currentItem, savedItem);
                CopyCursed(currentItem, savedItem);
            }

            itemPairs.Add((currentItem, savedItem));
        }


        //remove ingredients that aren't in the player's stash anymore
        var ingredientsToRemove = dbPlayer.Inventory.Ingredients
            .Where(savedIngredient => !player.Inventory.Ingredients.Any(currentIngredient =>
                currentIngredient.IngredientId == savedIngredient.IngredientId &&
                currentIngredient.Quantity > 0))
            .ToList();

        foreach (var ingredient in ingredientsToRemove)
        {
            dbPlayer.Inventory.Ingredients.Remove(ingredient);
        }

        //add/update current player ingredient quantities
        foreach (var currentIngredient in player.Inventory.Ingredients.Where(i => i.Quantity > 0))
        {
            var savedIngredient =
                dbPlayer.Inventory.Ingredients.SingleOrDefault(ii => ii.IngredientId == currentIngredient.IngredientId);

            if (savedIngredient == null)
            {
                dbPlayer.Inventory.Ingredients.Add(new InventoryIngredient
                {
                    InventoryId = dbPlayer.Inventory.Id,
                    IngredientId = currentIngredient.IngredientId,
                    Quantity = currentIngredient.Quantity
                });
            }
            else
            {
                savedIngredient.Quantity = currentIngredient.Quantity;
            }
        }


        var runesToRemove = dbPlayer.Inventory.Runes
            .Where(savedRune => !player.Inventory.Runes.Any(currentRune =>
                currentRune.RuneId == savedRune.RuneId &&
                currentRune.Tier == savedRune.Tier &&
                currentRune.Quantity > 0))
            .ToList();

        foreach (var rune in runesToRemove)
        {
            dbPlayer.Inventory.Runes.Remove(rune);
        }

        foreach (var currentRune in player.Inventory.Runes.Where(r => r.Quantity > 0))
        {
            var savedRune =
                dbPlayer.Inventory.Runes.SingleOrDefault(ii =>
                    ii.RuneId == currentRune.RuneId && ii.Tier == currentRune.Tier);


            if (savedRune == null)
            {
                // Resolve the rune definition using this DbContext.
                var runeDefinition = _context.Runes.Find(currentRune.RuneId)
                                     ?? throw new RuneNotFoundException(
                                         "The rune definition could not be found.");

                dbPlayer.Inventory.Runes.Add(new InventoryRune
                {
                    InventoryId = dbPlayer.Inventory.Id,
                    RuneId = currentRune.RuneId,
                    Rune = runeDefinition,
                    Tier = currentRune.Tier,
                    Quantity = currentRune.Quantity
                });
            }

            else
            {
                savedRune.Quantity = currentRune.Quantity;
            }
        }

        foreach (var (currentItem, savedItem) in itemPairs)
        {
            if (currentItem is not IEquippable currentEquipment ||
                savedItem is not IEquippable savedEquipment)
                continue;

            SyncEquippedRune(
                currentEquipment,
                savedEquipment,
                dbPlayer.Inventory);
        }


        // Persist the updated tracked player graph.
        UpdatePlayer(dbPlayer);

        // Synchronize generated identities only after a successful commit.
        // Otherwise a failed checkpoint would leave runtime objects referring
        // to database rows that were never saved.
        foreach (var (currentItem, savedItem) in itemPairs)
        {
            if (currentItem.Id == 0)
                currentItem.Id = savedItem.Id;

            // Read the canonical discriminator back from the tracked entity.
            currentItem.ItemType = savedItem.ItemType;

            if (currentItem is IEquippable currentEquipment &&
                savedItem is IEquippable savedEquipment &&
                currentEquipment.EquippedRune is { } currentRune &&
                savedEquipment.EquippedRune is { } savedRune)
            {
                currentRune.Id = savedRune.Id;
            }
        }
    }


    private static Item CreatePersistenceItem(Item source)
    {
        Item copy = source switch
        {
            Weapon weapon => new Weapon
            {
                AttackPower = weapon.AttackPower,
                DamageType = weapon.DamageType
            },

            Armor armor => new Armor
            {
                DefensePower = armor.DefensePower,
                Resistance = armor.Resistance,
                ArmorType = armor.ArmorType
            },

            Consumable consumable => new Consumable
            {
                Power = consumable.Power,
                ConsumableType = consumable.ConsumableType
            },

            Valuable => new Valuable(),

            _ => throw new NotSupportedException(
                $"Unsupported item type: {source.GetType().Name}")
        };

        copy.Name = source.Name;
        copy.Description = source.Description;
        copy.Value = source.Value;
        copy.Durability = source.Durability;
        copy.Weight = source.Weight;
        copy.RequiredLevel = source.RequiredLevel;
        // EF Core determines ItemType from the concrete entity type when added.
        copy.IsCore = source.IsCore;

        CopyEquipped(source, copy);
        CopyCursed(source, copy);

        return copy;
    }
    
    private static void CopyEquipped(Item source, Item destination)
    {
        if (source is not IEquippable sourceEquipment ||
            destination is not IEquippable destinationEquipment)
        {
            return;
        }

        if (sourceEquipment.IsEquipped())
            destinationEquipment.Equip();
        else
            destinationEquipment.Unequip();
    }

    private static void CopyCursed(Item source, Item destination)
    {
        if (source is not ICursable sourceCursable ||
            destination is not ICursable destinationCursable)
        {
            return;
        }

        if (sourceCursable.IsCursed())
            destinationCursable.Curse();
        else
            destinationCursable.TargetCursed();
    }

    private void SyncEquippedRune(
        IEquippable currentEquipment,
        IEquippable savedEquipment,
        Inventory savedInventory)
    {
        var currentRune = currentEquipment.EquippedRune;
        var savedRune = savedEquipment.EquippedRune;

        // No change needed for the same persisted instance.
        if (currentRune == null && savedRune == null)
            return;

        if (currentRune != null &&
            savedRune != null &&
            currentRune.Id > 0 &&
            currentRune.Id == savedRune.Id &&
            currentRune.RuneId == savedRune.RuneId &&
            currentRune.Tier == savedRune.Tier)
            return;

        // Remove the old equipped rune.
        if (savedRune != null)
        {
            savedEquipment.RemoveRune();
            savedRune.InventoryRune.EquippedRunes.Remove(savedRune);
            _context.EquippedRunes.Remove(savedRune);
        }

        if (currentRune == null)
            return;

        // Resolve ownership against the SAVED inventory.
        var savedInventoryRune = savedInventory.Runes.Single(ir => ir.RuneId == currentRune.RuneId &&
                                                                   ir.Tier == currentRune.Tier);

        var replacement = new EquippedRune
        {
            InventoryId = savedInventory.Id,
            RuneId = savedInventoryRune.RuneId,
            Tier = savedInventoryRune.Tier,
            InventoryRune = savedInventoryRune
        };

        switch (savedEquipment)
        {
            case Weapon weapon:
                replacement.Weapon = weapon;
                break;

            case Armor armor:
                replacement.Armor = armor;
                break;
        }

        savedEquipment.EquipRune(replacement);
    }
}