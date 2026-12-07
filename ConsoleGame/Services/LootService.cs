using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class LootService(
    IMonsterDropDao monsterDropDao,
    IRandomProvider randomProvider,
    ILogger<LootService> logger) : ILootService
{
    private readonly IMonsterDropDao _monsterDropDao =
        monsterDropDao ?? throw new ArgumentNullException(nameof(monsterDropDao));

    private readonly IRandomProvider
        _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly ILogger<LootService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private const double IngredientDropLevelDivisor = 3.0;


    /// <summary>
    /// Collects outstanding rewards from a defeated monster.
    /// Physical treasure is collected only when requested.
    /// Fully looted monsters are removed from their room and floor.
    /// </summary>
    /// <param name="session">The current game session.</param>
    /// <param name="monster">The defeated monster to loot.</param>
    /// <param name="collectTreasure">
    /// Whether to collect physical treasure in addition to
    /// gold and crafting ingredients.
    /// </param>
    public void LootMonster(GameSession session, IMonster monster, bool collectTreasure = true)
    {
        ValidateLootRequest(session, monster);

        _logger.LogDebug(
            "Collecting loot from monster {MonsterName} for player {PlayerName} on floor {FloorLevel}. Collect treasure: {CollectTreasure}",
            monster.Name, session.Player.Name, session.CurrentFloor.Level, collectTreasure);

        try
        {
            CollectMonsterRewards(session, monster);

            if (collectTreasure && !monster.TreasureLooted)
            {
                if (monster.Treasure is not null)
                {
                    var treasure = monster.Treasure;

                    session.Player.Loot(monster);

                    _logger.LogDebug("Player {PlayerName} collected treasure {ItemName} from monster {MonsterName}.",
                        session.Player.Name, treasure.Name, monster.Name);
                }
                else
                {
                    _logger.LogTrace("Monster {MonsterName} has no physical treasure to collect.", monster.Name);
                }

                monster.TreasureLooted = true;
            }
            else if (monster.TreasureLooted)
            {
                _logger.LogTrace(
                    "Skipping physical treasure collection for monster {MonsterName}: Treasure already collected.",
                    monster.Name);
            }
            else
            {
                _logger.LogTrace("Physical treasure collection deferred for monster {MonsterName}.", monster.Name);
            }
        }
        finally
        {
            RemoveMonsterIfFullyLooted(session, monster);
        }

        _logger.LogDebug(
            "Completed loot collection for monster {MonsterName}. Ingredients looted: {IngredientsLooted}, Treasure looted: {TreasureLooted}, Gold loot complete: {GoldLootComplete}",
            monster.Name, monster.IngredientsLooted, monster.TreasureLooted,
            monster is not BossMonster boss || boss.GoldLooted);
    }

    private void ValidateLootRequest(GameSession session, IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(monster);

        if (monster.CurrentHealth > 0)
        {
            _logger.LogDebug(
                "Loot collection rejected for monster {MonsterName}: Monster is still alive. Current health: {CurrentHealth}",
                monster.Name, monster.CurrentHealth);

            throw new TreasureException(
                $"You think it might be better to defeat {monster.Name} before trying to take its treasure.");
        }
    }

    private void CollectMonsterRewards(GameSession session, IMonster monster)
    {
        if (monster is BossMonster boss)
        {
            LootGoldFromBoss(boss, session.Player, session.CurrentFloor.IsBossOnlyFloor);
        }

        if (!monster.IngredientsLooted)
        {
            LootIngredientsFromMonster(monster, session.Player);
            monster.IngredientsLooted = true;
        }
        else
        {
            _logger.LogTrace("Skipping ingredient collection for monster {MonsterName}: Ingredients already looted.",
                monster.Name);
        }
    }

    private void LootIngredientsFromMonster(IMonster monster, Player player)
    {
        if (monster.Affinity is not { } element)
        {
            _logger.LogTrace("Skipping ingredient drops for monster {MonsterName}: Monster has no elemental affinity.",
                monster.Name);
            return;
        }

        var monsterDrops = _monsterDropDao.GetDropsByElementTypeAndThreatLevel(element, monster.ThreatLevel);

        _logger.LogDebug(
            "Retrieved {DropTemplateCount} ingredient drop templates for monster {MonsterName}. Element: {ElementType}, Threat level: {ThreatLevel}, Monster level: {MonsterLevel}",
            monsterDrops.Count, monster.Name, element, monster.ThreatLevel, monster.Level);

        if (monsterDrops.Count == 0)
        {
            _logger.LogTrace("No matching ingredient drop templates found for monster {MonsterName}.", monster.Name);
            return;
        }

        // Determine all successful drops before modifying inventory.
        var ingredientsToAward = new List<Ingredient>();
        var levelBonus = monster.Level / IngredientDropLevelDivisor;

        foreach (var drop in monsterDrops)
        {
            var dropChance = Math.Clamp((double)drop.DropRate + levelBonus, 0.0, 100.0);
            var roll = _random.NextDouble() * 100;
            var successful = roll < dropChance;

            _logger.LogTrace(
                "Ingredient drop roll for monster {MonsterName} and ingredient {IngredientName}. Base chance: {BaseDropChance}, Effective chance: {EffectiveDropChance}, Roll: {DropRoll}, Successful: {Successful}",
                monster.Name, drop.Ingredient.Name, drop.DropRate, dropChance, roll, successful);

            if (successful)
            {
                ingredientsToAward.Add(drop.Ingredient);
            }
        }

        // Aggregate awards so repeated ingredient IDs are handled together.
        var awards = ingredientsToAward
            .GroupBy(i => i.Id)
            .Select(g => new
            {
                Ingredient = g.First(),
                Quantity = g.Count()
            })
            .ToList();

        // Validate every award before changing the inventory.
        foreach (var award in awards)
        {
            var existingIngredient = player.Inventory.Ingredients
                .SingleOrDefault(i => i.IngredientId == award.Ingredient.Id);

            if (existingIngredient != null)
            {
                _ = checked(existingIngredient.Quantity + award.Quantity);
            }
        }

        // Commit the validated ingredient awards.
        foreach (var award in awards)
        {
            player.AddIngredient(award.Ingredient, award.Quantity);

            _logger.LogDebug(
                "Awarded {Quantity} of ingredient {IngredientName} to player {PlayerName} from monster {MonsterName}. Ingredient ID: {IngredientId}",
                award.Quantity, award.Ingredient.Name, player.Name, monster.Name, award.Ingredient.Id);
        }

        _logger.LogDebug(
            "Completed ingredient collection for monster {MonsterName}. Drop templates: {DropTemplateCount}, Successful drops: {SuccessfulDropCount}, Unique ingredients: {UniqueIngredientCount}",
            monster.Name, monsterDrops.Count, ingredientsToAward.Count, awards.Count);
    }

    private void LootGoldFromBoss(BossMonster boss, Player player, bool bossOnlyFloor)
    {
        if (boss.GoldLooted)
        {
            _logger.LogTrace("Skipping gold reward for boss {BossName}: Gold already looted.", boss.Name);
            return;
        }

        var reward = boss.CalculateGoldReward(bossOnlyFloor);
        var previousGold = player.AvailableGold();
        var newGold = checked(previousGold + reward);

        // Commit the reward after validation succeeds.
        player.Inventory.Gold = newGold;
        boss.GoldLooted = true;

        player.AddActionItem($"You collected {reward} gold from {boss.Name}!");

        _logger.LogInformation(
            "Player {PlayerName} collected {GoldReward} gold from boss {BossName}. Boss-only floor: {BossOnlyFloor}, Previous gold: {PreviousGold}, Current gold: {CurrentGold}",
            player.Name, reward, boss.Name, bossOnlyFloor, previousGold, newGold);
    }

    private void RemoveMonsterIfFullyLooted(GameSession session, IMonster monster)
    {
        var goldLootComplete = monster is not BossMonster boss || boss.GoldLooted;
        var treasureLootComplete = monster.TreasureLooted || monster.Treasure is null;

        if (!monster.IngredientsLooted || !treasureLootComplete || !goldLootComplete)
        {
            _logger.LogTrace(
                "Monster {MonsterName} remains on floor {FloorLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}",
                monster.Name, session.CurrentFloor.Level, monster.IngredientsLooted, treasureLootComplete,
                goldLootComplete);

            return;
        }

        monster.TreasureLooted = true;

        var room = monster.Room;

        var roomRemovalCount =
            room?.Monsters.RemoveAll(existingMonster => ReferenceEquals(existingMonster, monster)) ?? 0;

        var floorRemovalCount =
            session.CurrentFloor.Monsters.RemoveAll(existingMonster => ReferenceEquals(existingMonster, monster));

        if (roomRemovalCount > 0 || floorRemovalCount > 0)
        {
            _logger.LogDebug(
                "Removed fully looted monster {MonsterName} from floor {FloorLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Floor removals: {FloorRemovalCount}",
                monster.Name, session.CurrentFloor.Level, room?.Name, roomRemovalCount, floorRemovalCount);
        }
        else
        {
            _logger.LogTrace(
                "Fully looted monster {MonsterName} was not present in the room or floor monster collections.",
                monster.Name);
        }
    }
}