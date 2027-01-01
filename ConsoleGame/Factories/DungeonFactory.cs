using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Factories;

public class DungeonFactory(IMapFactory mapFactory, IMonsterFactory monsterFactory, IItemFactory itemFactory,
    IRandomProvider randomProvider, ILogger<DungeonFactory> logger) : IDungeonFactory
{
    private readonly IMapFactory _mapFactory = mapFactory ?? throw new ArgumentNullException(nameof(mapFactory));
    private readonly IMonsterFactory _monsterFactory = monsterFactory ?? throw new ArgumentNullException(nameof(monsterFactory));
    private readonly IItemFactory _itemFactory = itemFactory ?? throw new ArgumentNullException(nameof(itemFactory));
    private readonly IRandomProvider _randomProvider = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly ILogger<DungeonFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Dungeon CreateDungeon(int level, DungeonSize size, DungeonBalance balance, MonsterScalingProfile profile,
        ArchetypeType archetypeType, MythosType? mythos = null, CreatureFamily? family = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 5);

        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));

        if (!Enum.IsDefined(balance))
            throw new ArgumentOutOfRangeException(nameof(balance));
        
        if (!Enum.IsDefined(archetypeType))
            throw new ArgumentOutOfRangeException(nameof(archetypeType));

        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();

        _logger.LogDebug(
            "Generating dungeon at level {DungeonLevel}. Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
            level, size, balance, mythos, family);

        var dungeon = new Dungeon(_randomProvider);
        dungeon.SetParameters(level, size, balance, mythos, family);

        // Generate dungeon map.
        dungeon.Rooms = _mapFactory.GenerateDungeonMap(size);

        _logger.LogDebug(
            "Generated {RoomCount} rooms for dungeon at level {DungeonLevel}. Requested dungeon size: {DungeonSize}",
            dungeon.Rooms.Count, level, size);

        // Generate dungeon monsters.
        dungeon.Monsters = _monsterFactory.GenerateMonstersForDungeon(level, size, balance, profile, mythos, family);

        _logger.LogDebug(
            "Generated {MonsterCount} monsters for dungeon at level {DungeonLevel}.",
            dungeon.Monsters.Count, level);

        // Assign monsters to rooms.
        dungeon.AssignMonstersToRooms();

        _logger.LogDebug(
            "Completed monster room assignment for dungeon at level {DungeonLevel}.",
            level);
        
        // Generate Dungeon Loot
        var eliteCount = dungeon.Monsters.OfType<EliteMonster>().Count();

        var regularMonsterCount = dungeon.Monsters.Count(
            monster => monster is not BossMonster && monster is not EliteMonster);

        var loot = _itemFactory.GenerateDungeonLoot(
            level, archetypeType, eliteCount, regularMonsterCount);

        dungeon.AssignItemsToMonsters(loot);

        _logger.LogDebug(
            "Assigned {LootCount} loot items to dungeon monsters. Dungeon level: {DungeonLevel}, Elites: {EliteCount}, Regular monsters: {RegularMonsterCount}",
            loot.Count, level, eliteCount, regularMonsterCount);
        

        // Establish merchant and generate initial stock.
        dungeon.Merchant = new Merchant(_itemFactory);
        dungeon.Merchant.UpdateMerchantItems(dungeon.Level);

        _logger.LogDebug(
            "Generated {MerchantItemCount} merchant items for dungeon at level {DungeonLevel}.",
            dungeon.Merchant.GetMerchantItems().Count, level);

        _logger.LogInformation(
            "Created dungeon at level {DungeonLevel} with {RoomCount} rooms and {MonsterCount} monsters. " +
            "Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
            level, dungeon.Rooms.Count, dungeon.Monsters.Count, size, balance, mythos, family);

        return dungeon;
    }

    public List<MythosType> GetEligibleDungeonMythos(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 5);

        return _monsterFactory.GetEligibleDungeonMythos(level);
    }

    public List<CreatureFamily> GetEligibleDungeonFamilies(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 5);

        return _monsterFactory.GetEligibleDungeonFamilies(level);
    }
}