using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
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

    /// <summary>
    /// Collects outstanding rewards from a defeated monster on a floor.
    /// </summary>
    public void LootMonster(GameSession session, IMonster monster, bool collectTreasure = true)
    {
        ArgumentNullException.ThrowIfNull(session);

        LootMonster(
            session.Player,
            monster,
            session.CurrentFloor.Monsters,
            session.CurrentFloor.Level,
            bossOnlyFloor: session.CurrentFloor.IsBossOnlyFloor,
            isDungeon: false,
            collectTreasure: collectTreasure);
    }

    /// <summary>
    /// Collects outstanding rewards from a defeated monster in a dungeon.
    /// </summary>
    public void LootMonster(DungeonSession session, IMonster monster, bool collectTreasure = true)
    {
        ArgumentNullException.ThrowIfNull(session);

        LootMonster(
            (Player)session.Player,
            monster,
            session.Dungeon.Monsters,
            session.Dungeon.Level,
            bossOnlyFloor: false,
            isDungeon: true,
            collectTreasure: collectTreasure);
    }

    /// <summary>
    /// Collects outstanding rewards from a defeated monster in a dungeon.
    /// </summary>
    /// <summary>
    /// Collects applicable monster rewards using the shared exploration loot rules.
    /// Fully looted monsters are removed from their room and exploration collection.
    /// </summary>
    private void LootMonster(
        Player player,
        IMonster monster,
        List<Monster> explorationMonsters,
        int explorationLevel,
        bool bossOnlyFloor,
        bool isDungeon,
        bool collectTreasure)
    {
        ValidateLootRequest(monster);

        if (isDungeon)
        {
            _logger.LogDebug(
                "Collecting loot from monster {MonsterName} for player {PlayerName} in dungeon {DungeonLevel}. Collect treasure: {CollectTreasure}",
                monster.Name, player.Name, explorationLevel, collectTreasure);
        }
        else
        {
            _logger.LogDebug(
                "Collecting loot from monster {MonsterName} for player {PlayerName} on floor {FloorLevel}. Collect treasure: {CollectTreasure}",
                monster.Name, player.Name, explorationLevel, collectTreasure);
        }

        try
        {
            CollectMonsterRewards(player, monster, bossOnlyFloor);

            if (collectTreasure && !monster.TreasureLooted)
            {
                if (monster.Treasure is not null)
                {
                    var treasure = monster.Treasure;

                    player.Loot(monster);

                    _logger.LogDebug(
                        "Player {PlayerName} collected treasure {ItemName} from monster {MonsterName}.",
                        player.Name, treasure.Name, monster.Name);
                }
                else
                {
                    _logger.LogTrace(
                        "Monster {MonsterName} has no physical treasure to collect.",
                        monster.Name);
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
                _logger.LogTrace(
                    "Physical treasure collection deferred for monster {MonsterName}.",
                    monster.Name);
            }
        }
        finally
        {
            RemoveMonsterIfFullyLooted(
                explorationMonsters, explorationLevel, monster, isDungeon);
        }

        _logger.LogDebug(
            "Completed loot collection for monster {MonsterName}. Ingredients looted: {IngredientsLooted}, Treasure looted: {TreasureLooted}, Gold loot complete: {GoldLootComplete}",
            monster.Name, monster.IngredientsLooted, monster.TreasureLooted,
            monster is not BossMonster boss || boss.GoldLooted);
    }

    private void ValidateLootRequest(IMonster monster)
    {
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

    private void CollectMonsterRewards(Player player, IMonster monster, bool bossOnlyFloor)
    {
        if (monster is BossMonster boss)
        {
            LootGoldFromBoss(boss, player, bossOnlyFloor);
        }

        if (!monster.IngredientsLooted)
        {
            LootIngredientsFromMonster(monster, player);

            monster.IngredientsLooted = true;
        }
        else
        {
            _logger.LogTrace(
                "Skipping ingredient collection for monster {MonsterName}: Ingredients already looted.",
                monster.Name);
        }
    }

    private void LootIngredientsFromMonster(IMonster monster, Player player)
    {
        // if (monster.Affinity is not { } element)
        // {
        //     _logger.LogTrace("Skipping ingredient drops for monster {MonsterName}: Monster has no elemental affinity.",
        //         monster.Name);
        //     return;
        // }
        var element = monster.Affinity;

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

        foreach (var drop in monsterDrops)
        {
            var result =
                IngredientDropCalculator.EvaluateDrop((double)drop.DropRate, monster.Level, _random.NextDouble());

            _logger.LogTrace(
                "Ingredient drop roll for monster {MonsterName} and ingredient {IngredientName}. Base chance: {BaseDropChance}, Effective chance: {EffectiveDropChance}, Roll: {DropRoll}, Successful: {Successful}",
                monster.Name, drop.Ingredient.Name, drop.DropRate, result.EffectiveChance, result.RollPercentage,
                result.Successful);

            if (result.Successful)
                ingredientsToAward.Add(drop.Ingredient);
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
                _ = checked(existingIngredient.Quantity + award.Quantity);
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

    private void RemoveMonsterIfFullyLooted(
        List<Monster> explorationMonsters,
        int explorationLevel,
        IMonster monster,
        bool isDungeon)
    {
        var goldLootComplete = monster is not BossMonster boss || boss.GoldLooted;
        var treasureLootComplete = monster.TreasureLooted || monster.Treasure is null;

        if (!monster.IngredientsLooted || !treasureLootComplete || !goldLootComplete)
        {
            if (isDungeon)
            {
                _logger.LogTrace(
                    "Monster {MonsterName} remains in dungeon {DungeonLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}",
                    monster.Name, explorationLevel, monster.IngredientsLooted,
                    treasureLootComplete, goldLootComplete);
            }
            else
            {
                _logger.LogTrace(
                    "Monster {MonsterName} remains on floor {FloorLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}",
                    monster.Name, explorationLevel, monster.IngredientsLooted,
                    treasureLootComplete, goldLootComplete);
            }

            return;
        }

        monster.TreasureLooted = true;

        var room = monster.Room;

        var roomRemovalCount =
            room?.Monsters.RemoveAll(existingMonster => ReferenceEquals(existingMonster, monster)) ?? 0;

        var explorationRemovalCount =
            explorationMonsters.RemoveAll(existingMonster => ReferenceEquals(existingMonster, monster));

        if (roomRemovalCount > 0 || explorationRemovalCount > 0)
        {
            if (isDungeon)
            {
                _logger.LogDebug(
                    "Removed fully looted monster {MonsterName} from dungeon {DungeonLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Dungeon removals: {DungeonRemovalCount}",
                    monster.Name, explorationLevel, room?.Name,
                    roomRemovalCount, explorationRemovalCount);
            }
            else
            {
                _logger.LogDebug(
                    "Removed fully looted monster {MonsterName} from floor {FloorLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Floor removals: {FloorRemovalCount}",
                    monster.Name, explorationLevel, room?.Name,
                    roomRemovalCount, explorationRemovalCount);
            }
        }
        else
        {
            if (isDungeon)
            {
                _logger.LogTrace(
                    "Fully looted monster {MonsterName} was not present in the room or dungeon monster collections.",
                    monster.Name);
            }
            else
            {
                _logger.LogTrace(
                    "Fully looted monster {MonsterName} was not present in the room or floor monster collections.",
                    monster.Name);
            }
        }
    }

    /// <summary>
    /// Collects outstanding gold and ingredients from defeated monsters
    /// before advancing from the current floor.
    /// Physical treasure is not collected.
    /// </summary>
    public void CollectRemainingRewards(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        CollectRemainingRewards(
            session.Player,
            session.CurrentFloor.Monsters,
            session.CurrentFloor.Level,
            false,
            monster => LootMonster(session, monster, collectTreasure: false));
    }

    /// <summary>
    /// Collects outstanding gold and ingredients from defeated monsters
    /// before completing the current dungeon.
    /// Physical treasure is not collected.
    /// </summary>
    public void CollectRemainingRewards(DungeonSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        CollectRemainingRewards(
            session.Player,
            session.Dungeon.Monsters,
            session.Dungeon.Level,
            true,
            monster => LootMonster(session, monster, collectTreasure: false));
    }

    private void CollectRemainingRewards(
        IPlayer player,
        List<Monster> explorationMonsters,
        int explorationLevel,
        bool isDungeon,
        Action<IMonster> collectRewards)
    {
        // Snapshot the collection because loot processing may remove monsters.
        var monsters = explorationMonsters.ToList();

        if (monsters.Any(monster => monster.CurrentHealth > 0))
            throw new InvalidOperationException(
                "All monsters must be defeated before collecting remaining rewards.");

        if (isDungeon)
        {
            _logger.LogDebug(
                "Collecting remaining rewards for player {PlayerName} in dungeon {DungeonLevel}. Monsters to process: {MonsterCount}",
                player.Name, explorationLevel, monsters.Count);
        }
        else
        {
            _logger.LogDebug(
                "Collecting remaining rewards for player {PlayerName} on floor {FloorLevel}. Monsters to process: {MonsterCount}",
                player.Name, explorationLevel, monsters.Count);
        }

        foreach (var monster in monsters)
        {
            collectRewards(monster);
        }

        if (isDungeon)
        {
            _logger.LogDebug(
                "Completed remaining reward collection for player {PlayerName} in dungeon {DungeonLevel}. Monsters processed: {MonsterCount}",
                player.Name, explorationLevel, monsters.Count);
        }
        else
        {
            _logger.LogDebug(
                "Completed remaining reward collection for player {PlayerName} on floor {FloorLevel}. Monsters processed: {MonsterCount}",
                player.Name, explorationLevel, monsters.Count);
        }
    }
}