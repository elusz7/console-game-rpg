using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Factories;

public class FloorFactory(IMapFactory mapFactory, IMonsterFactory monsterFactory, IItemFactory itemFactory,
    IRandomProvider randomProvider, ILogger<FloorFactory> logger) : IFloorFactory
{
    private readonly IMapFactory _mapFactory = mapFactory ?? throw new ArgumentNullException(nameof(mapFactory));
    private readonly IMonsterFactory _monsterFactory = monsterFactory ?? throw new ArgumentNullException(nameof(monsterFactory));
    private readonly IItemFactory _itemFactory = itemFactory ?? throw new ArgumentNullException(nameof(itemFactory));
    private readonly IRandomProvider _randomProvider = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly ILogger<FloorFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));


    public Floor CreateFloor(int level, bool campaign, bool randomMap, MonsterScalingProfile profile)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (campaign && level > 20)
            throw new ArgumentOutOfRangeException(
                nameof(level), "Campaign levels cannot exceed 20.");

        _logger.LogDebug(
            "Generating floor {FloorLevel}. Campaign: {Campaign}, Random map: {RandomMap}",
            level, campaign, randomMap);

        var rooms = _mapFactory.GenerateMap(level, campaign, randomMap);

        _logger.LogDebug(
            "Generated {RoomCount} rooms for floor {FloorLevel}.",
            rooms.Count, level);

        var monsters = _monsterFactory.GenerateMonsters(
            level, campaign, rooms.Count, profile);

        _logger.LogDebug(
            "Generated {MonsterCount} monsters for floor {FloorLevel}.",
            monsters.Count, level);

        var loot = _itemFactory.GenerateLoot(
            level, monsters.Count, campaign);

        _logger.LogDebug(
            "Generated {LootCount} loot items for floor {FloorLevel}.",
            loot.Count, level);

        var floor = new Floor(_randomProvider, new Merchant(_itemFactory))
        {
            Level = level,
            Rooms = rooms,
            Monsters = monsters,
            Loot = loot,
            IsBossOnlyFloor = monsters is [BossMonster]
        };

        floor.AssignItemsToMonsters();
        floor.AssignMonstersToRooms();
        floor.Merchant.UpdateMerchantItems(floor.Level);

        _logger.LogInformation(
            "Created floor {FloorLevel} with {RoomCount} rooms, " +
            "{MonsterCount} monsters and {LootCount} loot items. " +
            "Campaign: {Campaign}, Boss-only floor: {IsBossOnlyFloor}",
            level,
            rooms.Count,
            monsters.Count,
            loot.Count,
            campaign,
            floor.IsBossOnlyFloor);

        return floor;
    }
}