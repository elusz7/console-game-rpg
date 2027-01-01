using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Runes;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public class PlayerDao(GameContext context) : IPlayerDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public void AddPlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.Id != 0)
            throw new InvalidOperationException("AddPlayer requires a new player.");

        try
        {
            EnsureCleanCheckpoint();
            PlayerPersistenceValidator.Validate(player);
            var runtimeArchetype = player.Archetype;
            var archetypeId = player.ArchetypeId > 0 ? player.ArchetypeId : runtimeArchetype?.Id ?? 0;
            var existingDefinition = archetypeId > 0;
            var definition = existingDefinition
                ? _context.Archetypes.Include(a => a.Skills).SingleOrDefault(a => a.Id == archetypeId)
                  ?? throw new InvalidOperationException($"Archetype {archetypeId} could not be found.")
                : runtimeArchetype ?? throw new InvalidOperationException("A player must have an archetype.");

            var gameplayArchetype = existingDefinition && runtimeArchetype != null &&
                                    !ReferenceEquals(runtimeArchetype, definition)
                ? runtimeArchetype
                : definition.CreateRuntimeArchetype(player.Level);

            // Never attach the runtime inventory graph or an existing definition clone.
            // Construct the complete new persistence graph and publish IDs only after commit.
            var saved = new Player
            {
                Name = player.Name,
                Level = player.Level,
                MaxHealth = player.MaxHealth,
                Archetype = definition,
                ArchetypeId = definition.Id,
                RoomId = player.RoomId,
                Inventory = new Inventory { Gold = player.Inventory.Gold, Capacity = player.Inventory.Capacity }
            };

            var itemPairs = new List<(Item Current, Item Saved)>();
            foreach (var item in player.Inventory.Items)
            {
                var copy = CreatePersistenceItem(item);
                saved.Inventory.Items.Add(copy);
                itemPairs.Add((item, copy));
            }

            foreach (var stack in player.Inventory.Runes.Where(r => r.Quantity > 0))
            {
                var runeDefinition = ResolveRuneDefinition(stack);
                saved.Inventory.Runes.Add(new InventoryRune
                {
                    Inventory = saved.Inventory, RuneId = stack.RuneId, Rune = runeDefinition, Tier = stack.Tier,
                    Quantity = stack.Quantity
                });
            }

            foreach (var stack in player.Inventory.Ingredients.Where(i => i.Quantity > 0))
                saved.Inventory.Ingredients.Add(new InventoryIngredient
                    { Inventory = saved.Inventory, IngredientId = stack.IngredientId, Quantity = stack.Quantity });

            foreach (var (currentItem, savedItem) in itemPairs)
            {
                if (currentItem is IEquippable currentEquipment && savedItem is IEquippable savedEquipment)
                    SyncEquippedRune(currentEquipment, savedEquipment, saved.Inventory);
            }

            _context.Players.Add(saved);
            _context.SaveChanges();

            player.Id = saved.Id;
            player.Inventory.Id = saved.Inventory.Id;
            player.Inventory.PlayerId = saved.Id;
            player.Inventory.Player = player;
            foreach (var stack in player.Inventory.Runes)
            {
                stack.InventoryId = saved.Inventory.Id;
                stack.Inventory = player.Inventory;
            }

            foreach (var stack in player.Inventory.Ingredients)
            {
                stack.InventoryId = saved.Inventory.Id;
                stack.Inventory = player.Inventory;
            }

            SynchronizeRuntimeItems(itemPairs, player.Inventory);
            gameplayArchetype.Id = definition.Id;
            player.Archetype = gameplayArchetype;
            player.ArchetypeId = definition.Id;
            DetachPlayerGraph(saved);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private void EnsureCleanCheckpoint()
    {
        if (_context.ChangeTracker.HasChanges())
            throw new InvalidOperationException(
                "A player checkpoint cannot include unrelated pending tracked changes.");
    }

    private Rune ResolveRuneDefinition(InventoryRune stack)
    {
        var definition = _context.Runes.Find(stack.RuneId)
                         ?? throw new RuneNotFoundException("The rune definition could not be found.");

        if (stack.Rune != null && (stack.Rune is WeaponRune) != (definition is WeaponRune))
            throw new InventoryException("The rune stack does not match its persisted definition type.");

        return definition;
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
            .ThenInclude(e => e.Weapon)
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Runes)
            .ThenInclude(ir => ir.EquippedRunes)
            .ThenInclude(e => e.Armor)
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Ingredients)
            .ThenInclude(ii => ii.Ingredient)
            .Include(p => p.Archetype)
            .ThenInclude(a => a.Skills);
    }

    // Legacy tracked-entity update.
//
// Administrative definition changes must use UpdatePlayerDefinition.
// Detached gameplay checkpoints must use SavePlayerState.
    public void UpdatePlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        try
        {
            if (_context.Entry(player).State == EntityState.Detached)
                return;

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(player.Level);

            if (player.Inventory != null)
                PlayerPersistenceValidator.ValidateBalances(player.Inventory);

            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void UpdatePlayerDefinition(int playerId, PlayerDefinitionValues original, PlayerDefinitionValues proposed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(proposed);

        PlayerDefinitionRules.Validate(proposed);

        // Reject unrelated pending changes without discarding them.
        EnsureCleanCheckpoint();

        try
        {
            // Administrative changes require a fresh persistence graph.
            _context.ChangeTracker.Clear();

            var player = _context.Players
                             .Include(p => p.Inventory)
                             .ThenInclude(i => i.Items)
                             .SingleOrDefault(p => p.Id == playerId)
                         ?? throw new InvalidOperationException(
                             $"Player {playerId} could not be found.");

            if (player.Inventory == null)
                throw new InventoryException(
                    "The persisted player is missing an inventory.");

            // Protect against changes made after the administrative edit began.
            if (PlayerDefinitionValues.From(player) != original)
            {
                throw new InvalidOperationException(
                    "The player has changed since editing began. Reload the player before editing again.");
            }

            InventoryCapacityRules.ValidateCapacityChange(
                player.Inventory, proposed.Capacity);

            var archetype = _context.Archetypes
                                .Include(a => a.Skills)
                                .SingleOrDefault(a => a.Id == proposed.ArchetypeId)
                            ?? throw new InvalidOperationException(
                                $"Archetype {proposed.ArchetypeId} could not be found.");

            // Verify that the proposed runtime progression can be reconstructed.
            // CreateRuntimeArchetype operates on a clone.
            if (original.ArchetypeId != proposed.ArchetypeId ||
                original.Level != proposed.Level)
            {
                _ = archetype.CreateRuntimeArchetype(proposed.Level);
            }

            // Apply only explicitly editable administrative values.
            player.Name = proposed.Name;
            player.MaxHealth = proposed.MaxHealth;
            player.Level = proposed.Level;
            player.ArchetypeId = archetype.Id;
            player.Archetype = archetype;

            player.Inventory.Gold = proposed.Gold;
            player.Inventory.Capacity = proposed.Capacity;

            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void DeletePlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(player.Id);

        // Do not accidentally persist or discard unrelated pending changes.
        EnsureCleanCheckpoint();

        try
        {
            _context.ChangeTracker.Clear();

            var dbPlayer = _context.Players
                               .Include(p => p.Inventory)
                               .ThenInclude(i => i.Items)
                               .Include(p => p.Inventory)
                               .ThenInclude(i => i.Runes)
                               .AsSplitQuery()
                               .SingleOrDefault(p => p.Id == player.Id)
                           ?? throw new InvalidOperationException(
                               $"Player with ID {player.Id} could not be found.");

            if (dbPlayer.Inventory is { } inventory)
            {
                int inventoryId = inventory.Id;

                var ownedItems = inventory.Items.ToDictionary(i => i.Id);
                var itemIds = ownedItems.Keys.ToList();

                // Resolve attachments by both inventory and equipment ownership.
                var equippedRunes = _context.EquippedRunes
                    .Where(e => e.InventoryId == inventoryId ||
                                (e.WeaponId.HasValue && itemIds.Contains(e.WeaponId.Value)) ||
                                (e.ArmorId.HasValue && itemIds.Contains(e.ArmorId.Value)))
                    .ToList();

                foreach (var attachment in equippedRunes)
                {
                    bool validWeaponOwner =
                        attachment.WeaponId is int weaponId &&
                        !attachment.ArmorId.HasValue &&
                        ownedItems.TryGetValue(weaponId, out var weapon) &&
                        weapon is Weapon;

                    bool validArmorOwner =
                        attachment.ArmorId is int armorId &&
                        !attachment.WeaponId.HasValue &&
                        ownedItems.TryGetValue(armorId, out var armor) &&
                        armor is Armor;

                    if (attachment.InventoryId != inventoryId ||
                        !(validWeaponOwner || validArmorOwner))
                    {
                        throw new InvalidOperationException(
                            "Cannot delete a player with inconsistent equipped rune ownership.");
                    }
                }

                // Remove restricted dependents before the inventory rune
                // stacks are cascade deleted.
                _context.EquippedRunes.RemoveRange(equippedRunes);

                // Physical items survive player deletion, but their equipment
                // state and rune attachments must be removed.
                foreach (var equipment in inventory.Items.OfType<IEquippable>())
                {
                    equipment.RemoveRune();
                    equipment.Unequip();
                }
            }

            _context.Players.Remove(dbPlayer);

            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public Player? GetPlayerByName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedName = name.ToUpperInvariant();

        var player = PlayerGraph().FirstOrDefault(p => p.Name.ToUpper() == normalizedName);

        if (player != null)
        {
            if (player.Inventory == null)
                throw new InventoryException("The persisted player is missing an inventory.");
            player.RebuildEquipment();
        }

        return player;
    }

    public Player? GetPlayerById(int id)
    {
        var player = PlayerGraph()
            .FirstOrDefault(p => p.Id == id);

        if (player != null)
        {
            if (player.Inventory == null)
                throw new InventoryException("The persisted player is missing an inventory.");
            player.RebuildEquipment();
        }

        return player;
    }

    public Player? GetPlayerByIdNoTracking(int playerId)
    {
        var player = PlayerGraph()
            .AsNoTrackingWithIdentityResolution()
            .FirstOrDefault(p => p.Id == playerId);

        if (player == null)
            return null;

        if (player.Inventory == null)
            throw new InventoryException("The persisted player is missing an inventory.");

        // Reconstruct progression from the original
        // archetype definition and persisted player level.
        player.Archetype = player.Archetype.CreateRuntimeArchetype(player.Level);

        player.RebuildEquipment();

        return player;
    }

    public List<Player> GetAllPlayers(string name)
    {
        return
        [
            .. _context.Players
                .AsNoTrackingWithIdentityResolution()
                .Include(p => p.Archetype)
                .Include(p => p.Inventory)
                .ThenInclude(i => i.Items)
                .Where(p => EF.Functions.Like(p.Name, $"%{name}%"))
        ];
    }

    public List<Player> GetAllPlayers()
    {
        return
        [
            .. _context.Players
                .AsNoTrackingWithIdentityResolution()
                .Include(p => p.Archetype)
                .Include(p => p.Inventory)
                .ThenInclude(i => i.Items)
        ];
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
        // Gameplay saves must use a complete detached snapshot. Do not let already
        // tracked mutations bypass ownership/identity checks.
        if (_context.Entry(player).State != EntityState.Detached)
            throw new InvalidOperationException("SavePlayerState requires a detached gameplay player.");

        EnsureCleanCheckpoint();
        PlayerPersistenceValidator.Validate(player);

        var dbPlayer = PlayerGraph().SingleOrDefault(p => p.Id == player.Id)
                       ?? throw new InvalidOperationException($"Player with ID {player.Id} could not be found.");

        ValidatePersistedOwnership(player, dbPlayer);

        // Copy the player's current progression and stats.
        dbPlayer.Level = player.Level;
        dbPlayer.MaxHealth = player.MaxHealth;

        // Synchronize inventory properties.
        dbPlayer.Inventory.Capacity = player.Inventory.Capacity;
        dbPlayer.Inventory.Gold = player.Inventory.Gold;

        // Remove saved items that are no longer in the current inventory.
        var itemsToRemove = dbPlayer.Inventory.Items
            .Where(savedItem => player.Inventory.Items.All(currentItem => currentItem.Id != savedItem.Id))
            .ToList();

        foreach (var item in itemsToRemove)
        {
            if (item is IEquippable equipment &&
                equipment.EquippedRune is { } equippedRune)
            {
                RemoveSavedAttachment(equipment, equippedRune);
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
                // ValidatePersistedOwnership already rejected every unknown positive ID.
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


        // Release replaced or removed attachments before deleting a depleted stack.
        foreach (var (currentItem, savedItem) in itemPairs)
        {
            if (currentItem is IEquippable currentEquipment && savedItem is IEquippable savedEquipment &&
                savedEquipment.EquippedRune is { } savedRune &&
                !SameAttachment(currentEquipment.EquippedRune, savedRune))
                RemoveSavedAttachment(savedEquipment, savedRune);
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
                var runeDefinition = ResolveRuneDefinition(currentRune);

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


        // Persist the updated tracked player graph in one SaveChanges call.
        _context.SaveChanges();
        SynchronizeRuntimeItems(itemPairs, player.Inventory);
        DetachPlayerGraph(dbPlayer);
    }

    private static void SynchronizeRuntimeItems(List<(Item Current, Item Saved)> itemPairs, Inventory inventory)
    {
        // Publish generated identities and item ownership only after a successful commit.
        foreach (var (currentItem, savedItem) in itemPairs)
        {
            if (currentItem.Id == 0)
                currentItem.Id = savedItem.Id;

            // Read the canonical discriminator back from the tracked entity.
            currentItem.ItemType = savedItem.ItemType;
            currentItem.Inventory = inventory;
            currentItem.InventoryId = inventory.Id;

            if (currentItem is IEquippable currentEquipment &&
                savedItem is IEquippable savedEquipment &&
                currentEquipment.EquippedRune is { } currentRune &&
                savedEquipment.EquippedRune is { } savedRune)
            {
                currentRune.Id = savedRune.Id;
            }
        }
    }


    private void ValidatePersistedOwnership(Player player, Player saved)
    {
        if (saved.Inventory == null || player.Inventory.Id != saved.Inventory.Id)
            throw new InventoryException("The checkpoint inventory does not belong to the persisted player.");

        var savedItems = saved.Inventory.Items.ToDictionary(i => i.Id);
        if (savedItems.Values.Any(i => i.MonsterId.HasValue))
            throw new InventoryException("A persisted inventory item is also owned by a monster.");

        var inventoryId = saved.Inventory.Id;
        var itemIds = savedItems.Keys.ToList();

        // A corrupt cross-inventory attachment might not be present in the included
        // inventory graph. Read both sides before staging any mutation.
        var persistedAttachments = _context.EquippedRunes.AsNoTracking()
            .Where(e => e.InventoryId == inventoryId ||
                        (e.WeaponId.HasValue && itemIds.Contains(e.WeaponId.Value)) ||
                        (e.ArmorId.HasValue && itemIds.Contains(e.ArmorId.Value)))
            .ToList();

        foreach (var attachment in persistedAttachments)
        {
            if (attachment.InventoryId != inventoryId ||
                !((attachment.WeaponId is int weaponId && !attachment.ArmorId.HasValue &&
                   savedItems.TryGetValue(weaponId, out var weapon) && weapon is Weapon) ||
                  (attachment.ArmorId is int armorId && !attachment.WeaponId.HasValue &&
                   savedItems.TryGetValue(armorId, out var armor) && armor is Armor)))
                throw new InventoryException("Persisted equipment has inconsistent rune ownership.");
        }

        var persistedById = persistedAttachments.ToDictionary(e => e.Id);
        foreach (var current in player.Inventory.Items)
        {
            if (current.Id > 0 &&
                (!savedItems.TryGetValue(current.Id, out var existing) || ItemKind(existing) != ItemKind(current) ||
                 existing.MonsterId.HasValue))
                throw new InventoryException(
                    "A persisted item identity does not match an owned item of the same type.");

            if (current is IEquippable equipment && equipment.EquippedRune is { Id: > 0 } rune)
            {
                if (!persistedById.TryGetValue(rune.Id, out var persisted) ||
                    persisted.RuneId != rune.RuneId || persisted.Tier != rune.Tier ||
                    (current is Weapon && persisted.WeaponId != current.Id) ||
                    (current is Armor && persisted.ArmorId != current.Id))
                    throw new InventoryException(
                        "A persisted equipped rune identity does not match its equipment owner.");
            }
        }

        foreach (var stack in player.Inventory.Runes.Where(r => r.Quantity > 0))
            ResolveRuneDefinition(stack);
    }

    private static Type ItemKind(Item item) => item switch
    {
        Weapon => typeof(Weapon),
        Armor => typeof(Armor),
        Consumable => typeof(Consumable),
        Valuable => typeof(Valuable),
        _ when IsBaseItem(item) => typeof(Item),
        _ => throw new NotSupportedException($"Unsupported item type: {item.GetType().Name}")
    };

    private static bool IsBaseItem(Item item) =>
        item.GetType() == typeof(Item) ||
        (item.GetType().Assembly.IsDynamic && item.GetType().BaseType == typeof(Item));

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
            _ when IsBaseItem(source) => new Item(),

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

        if (savedRune != null && SameAttachment(currentRune, savedRune))
            return;

        // Remove the old equipped rune.
        if (savedRune != null)
        {
            RemoveSavedAttachment(savedEquipment, savedRune);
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
        savedInventoryRune.EquippedRunes.Add(replacement);
    }

    private static bool SameAttachment(EquippedRune? current, EquippedRune saved) =>
        current != null && current.Id > 0 && current.Id == saved.Id &&
        current.RuneId == saved.RuneId && current.Tier == saved.Tier;

    private void RemoveSavedAttachment(IEquippable equipment, EquippedRune attachment)
    {
        equipment.RemoveRune();
        attachment.InventoryRune.EquippedRunes.Remove(attachment);
        _context.EquippedRunes.Remove(attachment);
    }
}