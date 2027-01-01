using ConsoleGame.Diagnostics.Models;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public sealed class DiagnosticArchetypeProfileHelper
{
    private const int SelectionSeed = 42;

    private readonly int _maximumLevel;

    private readonly Dictionary<int, List<Item>> _pools;
    private readonly Dictionary<(bool, ElementType, RarityLevel), Rune> _runes = new();
    private readonly Dictionary<(int ArchetypeId, int Level), Player> _players = new();

    private readonly Monster _target = new()
    {
        Name = "Diagnostic Target",
        DefensePower = 0M,
        Resistance = 0M,
        DodgeChance = 0M
    };

    public DiagnosticArchetypeProfileHelper(IItemDao itemDao, int maximumLevel)
        : this(LoadItemPools(itemDao, maximumLevel), maximumLevel)
    {
    }

    public DiagnosticArchetypeProfileHelper(IReadOnlyDictionary<int, List<Item>> itemPools, int maximumLevel)
    {
        ArgumentNullException.ThrowIfNull(itemPools);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        _maximumLevel = maximumLevel;

        _pools = new Dictionary<int, List<Item>>();

        for (var level = 1; level <= maximumLevel; level++)
        {
            if (!itemPools.TryGetValue(level, out var items))
                throw new ArgumentException($"Missing diagnostic item pool for level {level}.", nameof(itemPools));

            _pools.Add(level, items.Where(i => i is Weapon or Armor).ToList());
        }
    }

    #region Production Combat Profiles

    public CombatProfile GetProductionCombatProfile(Archetype archetype, int level)
    {
        var player = GetPlayer(archetype, level);

        var basicAttackDamage = DiagnosticDamagePreviewHelper.EstimateBasicAttackDamage(player, _target);

        return new CombatProfile(
            player.Archetype.MaxResource,
            player.Archetype.RecoveryRate,
            basicAttackDamage);
    }

    public decimal GetProductionSkillDamage(Archetype archetype, int level, DamageSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        var player = GetPlayer(archetype, level);

        return DiagnosticDamagePreviewHelper.EstimateSkillDamage(player, skill, _target);
    }

    #endregion

    #region Cached Diagnostic Players

    private Player GetPlayer(Archetype archetype, int level)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (level > _maximumLevel)
            throw new ArgumentOutOfRangeException(nameof(level), level, $"Diagnostic level cannot exceed {_maximumLevel}.");

        var key = (archetype.Id, level);

        if (_players.TryGetValue(key, out var existing))
            return existing;

        var player = CreatePlayer(archetype, level);

        _players.Add(key, player);

        return player;
    }

    private Player CreatePlayer(Archetype archetype, int level)
    {
        var player = new Player
        {
            Name = $"Diagnostic {archetype.Name}",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        while (player.Level < level)
            player.LevelUp();

        player.Inventory.Capacity = decimal.MaxValue;

        BuildLoadout(
            player,
            GearProfile.Scheduled,
            level,
            iteration: 0,
            archetype: archetype.Id,
            seed: SelectionSeed,
            pools: _pools,
            runes: _runes);

        player.ActiveEffectManager.ClearAll();
        player.ClearActionItems();

        return player;
    }

    #endregion

    #region Item Pool Initialization

    private static Dictionary<int, List<Item>> LoadItemPools(IItemDao itemDao, int maximumLevel)
    {
        ArgumentNullException.ThrowIfNull(itemDao);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        return Enumerable.Range(1, maximumLevel).ToDictionary(
            level => level,
            level => itemDao.GetItemsAvailableAtLevel(level).ToList());
    }

    #endregion
}