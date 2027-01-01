using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Models;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Random;

// Shared infrastructure for isolated diagnostic battle scenarios.
// Each sample owns its world; each battle owns fresh preparation observations.
// Shared world identity is independent of archetype-specific monster scaling.
internal sealed class DiagnosticSharedBattleScenario : IDisposable
{
    internal DiagnosticWorldSeedContext World { get; }
    internal DiagnosticWorldFingerprintHelper Events { get; }
    internal IRandomProvider RuntimeRandom { get; }

    private readonly DiagnosticSharedBattleValidation _validation;
    private readonly int _archetypeId;
    private readonly string _configuration;
    private readonly decimal _scalingWeight;

    internal decimal ScalingWeight => _scalingWeight;
    internal bool UsesNormalizedScaling => _scalingWeight == 0M;

    internal bool AllowsPopulationVariation =>
        !UsesNormalizedScaling && World.Scenario.AdventureMode == AdventureMode.Adventure;

    internal DiagnosticSharedBattleScenario(IServiceProvider provider, DiagnosticScenarioKey scenario, int archetypeId,
        CombatPolicy policy, string configuration, DiagnosticSharedBattleValidation validation, decimal? scalingWeightOverride = null)
    {
        RuntimeRandom = provider.GetRequiredService<IRandomProvider>();

        if (RuntimeRandom is not DiagnosticRandomProvider)
            throw new InvalidOperationException("Shared battles require the diagnostic random provider.");

        _validation = validation;
        _archetypeId = archetypeId;
        _configuration = configuration;
        _scalingWeight = scalingWeightOverride ?? provider.GetRequiredService<MonsterScalingOptions>().ArchetypeWeight;

        if (_scalingWeight < 0M || _scalingWeight > 1M)
            throw new ArgumentOutOfRangeException(nameof(scalingWeightOverride));

        World = new DiagnosticWorldSeedContext(provider.GetRequiredService<DiagnosticRandomContext>(), scenario, archetypeId, policy);
        Events = new DiagnosticWorldFingerprintHelper(scenario);

        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
        {
            Console.WriteLine($"SHARED SAMPLE START | Family={scenario.DiagnosticFamily} | Mode={scenario.AdventureMode} | Level={scenario.Level} | Iteration={scenario.IterationIndex} | ArchetypeId={archetypeId} | Policy={policy} | ScalingWeight={_scalingWeight.ToString("G29", System.Globalization.CultureInfo.InvariantCulture)} | PopulationVariation={AllowsPopulationVariation} | {configuration} | ScenarioSeed={World.ScenarioSeed} | SimulationSeed={World.SimulationSeed}");
        }
    }

    internal static void ValidateOptions(IServiceProvider services, DiagnosticRandomOptions options, decimal scalingWeight)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        options.Validate();

        if (scalingWeight < 0M || scalingWeight > 1M)
            throw new ArgumentOutOfRangeException(nameof(scalingWeight));

        if (options.Enabled && !options.IsSharedWorld)
            throw new ArgumentException("This diagnostic has no isolated deterministic contract.");

        if (options.IsSharedWorld && services.GetRequiredService<IRandomProvider>() is not DiagnosticRandomProvider)
            throw new InvalidOperationException("Shared battles require the diagnostic random provider.");
    }

    internal System.Random Selection(DiagnosticRandomDomain domain, params int[] key)
        => new(DiagnosticSeedGenerator.GenerateEvent(World.Scenario, domain, key));

    internal DiagnosticWorldFingerprintHelper CreatePreparation()
        => new(World.CreateRelatedScenario(World.Scenario.Level, "preparation"));

    internal Player CreatePlayer(Archetype archetype, int level, string name)
    {
        using var growth = new DiagnosticWorldFingerprintHelper(World.CreateRelatedScenario(0, "player-growth"));

        var player = new Player(RuntimeRandom);

        using (World.BeginEvent(growth.Scenario, DiagnosticRandomDomain.PlayerInitialization, 1))
        {
            player.Name = name;
            player.ArchetypeId = archetype.Id;
            player.Archetype = archetype.CreateRuntimeArchetype(1, RuntimeRandom);
            player.Initialize();
        }

        growth.Record(DiagnosticRandomDomain.PlayerInitialization, new { player.Inventory.Gold, player.Inventory.Capacity }, 1);

        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticPlayerGrowth))
        {
            while (player.Level < level)
            {
                var gold = player.Inventory.Gold;

                using (World.BeginEvent(growth.Scenario, DiagnosticRandomDomain.PlayerLevelUp, player.Level + 1))
                    player.LevelUp();

                growth.Record(DiagnosticRandomDomain.PlayerLevelUp, new { Gold = player.Inventory.Gold - gold }, player.Level);
            }
        }

        growth.RecordArchetypeSpecific(DiagnosticRandomDomain.PlayerLevelUp, new
        {
            player.MaxHealth,
            player.Archetype.MaxResource,
            player.Archetype.RecoveryRate,
            player.Archetype.AttackBonus,
            player.Archetype.MagicBonus,
            player.Archetype.DefenseBonus,
            player.Archetype.ResistanceBonus,
            player.Archetype.Speed,
            player.Inventory.Capacity
        }, archetype.Id, _scalingWeight, level, archetype.Id);

        Observe(growth);

        return player;
    }

    internal void RecordLoadout(DiagnosticWorldFingerprintHelper preparation, Player player, GearProfile profile, Loadout gear)
    {
        preparation.Record(DiagnosticRandomDomain.ArmorSelection, gear.Items.OfType<Armor>().Select(DescribeEquipment).ToArray(), (int)profile);

        preparation.RecordArchetypeSpecific(DiagnosticRandomDomain.WeaponSelection, DescribeEquipment(gear.Weapon),
            _archetypeId, _scalingWeight, (int)profile, (int)player.Archetype.ArchetypeType);
    }

    internal Consumable GenerateSupply(IEnumerable<Consumable> pool, ConsumableType type, int index, DiagnosticWorldFingerprintHelper preparation)
    {
        var selection = new System.Random(DiagnosticSeedGenerator.GenerateEvent(preparation.Scenario, DiagnosticRandomDomain.SupplySelection, (int)type, index));

        var template = PickItem(pool.Where(item => item.ConsumableType == type), selection, highest: true)
            ?? throw new InvalidOperationException($"Missing shared {type} consumable.");

        Consumable item;

        using (World.BeginEvent(preparation.Scenario, DiagnosticRandomDomain.ItemStatRoll, 2, (int)type, index))
        {
            item = new Consumable(RuntimeRandom)
            {
                Name = template.Name,
                Description = template.Description,
                ItemType = template.ItemType,
                RequiredLevel = template.RequiredLevel,
                Weight = template.Weight,
                ConsumableType = template.ConsumableType,
                IsCore = false
            };

            item.CalculateStatsByLevel();
            item.CalculateValue();
        }

        preparation.Record(DiagnosticRandomDomain.SupplySelection, new
        {
            item.Name,
            item.RequiredLevel,
            item.ConsumableType,
            item.Power,
            item.Durability,
            item.Value,
            item.Weight
        }, (int)type, index);

        return item;
    }

    internal void RecordGeneration<TShared, TComplete>(DiagnosticRandomDomain domain, TShared sharedObservation, TComplete completeObservation, bool allowPopulationVariation, params int[] eventKey)
    {
        if (UsesNormalizedScaling)
        {
            Events.Record(domain, completeObservation, eventKey);
            return;
        }

        if (!allowPopulationVariation)
            Events.Record(domain, sharedObservation, eventKey);

        Events.RecordArchetypeSpecific(domain, completeObservation, _archetypeId, _scalingWeight, eventKey);
    }

    internal void RecordOpponent(Monster monster, params int[] eventKey)
    {
        ArgumentNullException.ThrowIfNull(monster);

        var complete = DescribeOpponent(monster);

        if (UsesNormalizedScaling)
        {
            Events.Record(DiagnosticRandomDomain.OpponentGeneration, complete, eventKey);
            return;
        }

        RecordGeneration(DiagnosticRandomDomain.OpponentGeneration, DescribeOpponentIdentity(monster), complete, false, eventKey);
    }

    internal void RecordOpponents(IEnumerable<Monster> monsters, bool allowPopulationVariation, params int[] eventKey)
    {
        ArgumentNullException.ThrowIfNull(monsters);

        var population = monsters.ToArray();
        var complete = population.Select(DescribeOpponent).ToArray();

        if (UsesNormalizedScaling)
        {
            Events.Record(DiagnosticRandomDomain.OpponentGeneration, complete, eventKey);
            return;
        }

        if (allowPopulationVariation)
        {
            Events.RecordArchetypeSpecific(DiagnosticRandomDomain.OpponentGeneration, complete, _archetypeId, _scalingWeight, eventKey);
            return;
        }

        var identity = population.Select(DescribeOpponentIdentity).ToArray();

        RecordGeneration(DiagnosticRandomDomain.OpponentGeneration, identity, complete, false, eventKey);
    }

    internal void RecordFloor(Floor floor, DiagnosticRandomDomain domain, params int[] eventKey)
    {
        ArgumentNullException.ThrowIfNull(floor);

        if (domain is not (DiagnosticRandomDomain.FloorGeneration or DiagnosticRandomDomain.SupplementalFloorGeneration))
            throw new ArgumentOutOfRangeException(nameof(domain));

        var complete = DescribeFloor(floor);

        if (UsesNormalizedScaling)
        {
            Events.Record(domain, complete, eventKey);
            return;
        }

        if (AllowsPopulationVariation)
        {
            Events.RecordArchetypeSpecific(domain, complete, _archetypeId, _scalingWeight, eventKey);
            return;
        }

        RecordGeneration(domain, DescribeFloor(floor, includeScaledStats: false), complete, false, eventKey);
    }

    internal void Observe(DiagnosticWorldFingerprintHelper fingerprints)
    {
        foreach (var observation in fingerprints.GetResults())
        {
            using (DiagnosticProfiler.Measure(ProfileArea.Validation))
                _validation.Observe(observation, _archetypeId, _configuration, _scalingWeight);

            using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
                DiagnosticWorldFingerprintHelper.WriteResult(Console.Out, observation);
        }
    }

    internal void Complete(int expectedOpponents, int expectedFloors, int expectedSupplementalFloors)
    {
        var observations = Events.GetResults();

        using (DiagnosticProfiler.Measure(ProfileArea.Validation))
        {
            ValidateGenerationCoverage(observations, DiagnosticRandomDomain.OpponentGeneration, expectedOpponents);
            ValidateGenerationCoverage(observations, DiagnosticRandomDomain.FloorGeneration, expectedFloors);
            ValidateGenerationCoverage(observations, DiagnosticRandomDomain.SupplementalFloorGeneration, expectedSupplementalFloors);

            _validation.CompleteSample(World.Scenario, observations, _archetypeId, _configuration, _scalingWeight, AllowsPopulationVariation);
        }

        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
        {
            foreach (var observation in observations)
                DiagnosticWorldFingerprintHelper.WriteResult(Console.Out, observation);

            var sharedObservations = observations.Count(e => e.Scope == DiagnosticWorldFingerprintScope.SharedWorld);
            var archetypeObservations = observations.Count(e => e.Scope == DiagnosticWorldFingerprintScope.ArchetypeSpecific);
            var uniqueEvents = observations.Select(e => e.EventIdentity).Distinct(StringComparer.Ordinal).Count();

            Console.WriteLine($"SHARED SAMPLE END | Family={World.Scenario.DiagnosticFamily} | Level={World.Scenario.Level} | Iteration={World.Scenario.IterationIndex} | ArchetypeId={_archetypeId} | Opponents={expectedOpponents} | Events={uniqueEvents} | SharedObservations={sharedObservations} | ArchetypeSpecificObservations={archetypeObservations} | ScopedDraws={World.DrawCount}");
        }
    }

    private void ValidateGenerationCoverage(IReadOnlyList<DiagnosticWorldFingerprintResult> observations, DiagnosticRandomDomain domain, int expectedCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedCount);

        var events = observations.Where(e => e.Domain == domain)
            .GroupBy(e => e.EventIdentity, StringComparer.Ordinal)
            .ToArray();

        if (events.Length != expectedCount)
            throw new InvalidOperationException($"Shared sample generation coverage mismatch for {domain}: expected={expectedCount}, actual={events.Length}.");

        foreach (var generation in events)
        {
            var sharedCount = generation.Count(e => e.Scope == DiagnosticWorldFingerprintScope.SharedWorld);
            var archetypeCount = generation.Count(e => e.Scope == DiagnosticWorldFingerprintScope.ArchetypeSpecific);

            if (UsesNormalizedScaling)
            {
                if (sharedCount != 1 || archetypeCount != 0)
                    throw new InvalidOperationException($"Invalid normalized generation coverage for event '{generation.Key}'.");

                continue;
            }

            if (archetypeCount != 1 || sharedCount > 1)
                throw new InvalidOperationException($"Invalid scaled generation coverage for event '{generation.Key}'.");

            if (sharedCount == 0 && !AllowsPopulationVariation)
                throw new InvalidOperationException($"Missing shared generation observation for event '{generation.Key}'.");
        }
    }

    internal static object DescribeFloor(Floor floor, bool includeScaledStats = true)
    {
        var roomIndices = floor.Rooms.Select((room, index) => (room, index))
            .ToDictionary(entry => entry.room, entry => entry.index, (IEqualityComparer<Room>)ReferenceEqualityComparer.Instance);

        var monsterIndices = floor.Monsters.Select((monster, index) => (monster, index))
            .ToDictionary(entry => entry.monster, entry => entry.index, (IEqualityComparer<Monster>)ReferenceEqualityComparer.Instance);

        int? RoomIndex(Room? room) => room == null ? null : roomIndices[room];

        return new
        {
            floor.Level,
            floor.IsBossOnlyFloor,
            Rooms = floor.Rooms.Select(room => new
            {
                room.Id,
                room.Name,
                room.Description,
                North = RoomIndex(room.North),
                South = RoomIndex(room.South),
                East = RoomIndex(room.East),
                West = RoomIndex(room.West),
                Monsters = room.Monsters.Select(monster => monsterIndices[monster]).ToArray()
            }).ToArray(),
            Monsters = floor.Monsters.Select(monster => new
            {
                Opponent = includeScaledStats ? DescribeOpponent(monster) : DescribeOpponentIdentity(monster),
                Treasure = CombatEnduranceRunState.DescribeItem(monster.Treasure)
            }).ToArray(),
            Loot = floor.Loot.Select(CombatEnduranceRunState.DescribeItem).ToArray(),
            Merchant = floor.Merchant.GetMerchantItems().Select(CombatEnduranceRunState.DescribeItem).ToArray()
        };
    }

    internal static object DescribeEquipment(Item item) => new
    {
        item.Name,
        item.Description,
        item.ItemType,
        item.RequiredLevel,
        item.Durability,
        item.Value,
        item.Weight,
        Weapon = item is Weapon w ? new { w.AttackPower, w.DamageType, Cursed = w.IsCursed() } : null,
        Armor = item is Armor a ? new { a.DefensePower, a.Resistance, a.ArmorType, Cursed = a.IsCursed() } : null,
        Rune = item is IEquippable { EquippedRune: { } rune } ? new { rune.InventoryRune.RuneId, rune.InventoryRune.Tier } : null
    };

    internal static object DescribeOpponent(Monster monster) => new
    {
        monster.Name,
        monster.Description,
        monster.MonsterType,
        monster.Mythos,
        monster.CreatureFamily,
        monster.Level,
        monster.ThreatLevel,
        monster.DamageType,
        monster.BehaviorType,
        monster.Affinity,
        monster.AttackElement,
        monster.Vulnerability,
        monster.Resilience,
        monster.ElementalPower,
        monster.MaxHealth,
        monster.CurrentHealth,
        monster.AttackPower,
        monster.DefensePower,
        monster.Resistance,
        monster.AggressionLevel,
        monster.DodgeChance,
        Speed = monster.GetBaseStat(StatType.Speed),
        Phase = monster is BossMonster bossMonster ? (int?)bossMonster.CurrentPhase : null,
        Skills = monster.Skills.Select(skill => new
        {
            skill.Id,
            skill.Name,
            skill.RequiredLevel,
            skill.Cost,
            skill.Power,
            skill.Cooldown,
            skill.ElapsedTime,
            skill.TargetType,
            skill.SkillType,
            skill.SkillCategory,
            DamageType = skill is DamageSkill damage ? (DamageType?)damage.DamageType : null,
            Phase = skill is BossSkill boss ? (int?)boss.Phase : null,
            Support = skill is SupportSkill support ? new { support.Duration, support.StatAffected, support.SupportEffect } : null
        }).ToArray()
    };

    internal static object DescribeOpponentIdentity(Monster monster) => new
    {
        monster.Name,
        monster.Description,
        monster.MonsterType,
        monster.Mythos,
        monster.CreatureFamily,
        monster.Level,
        monster.ThreatLevel,
        monster.DamageType,
        monster.BehaviorType,
        monster.Affinity,
        monster.AttackElement,
        monster.Vulnerability,
        monster.Resilience,
        monster.DefensePower,
        monster.Resistance,
        monster.AggressionLevel,
        monster.DodgeChance,
        Speed = monster.GetBaseStat(StatType.Speed),
        Phase = monster is BossMonster bossMonster ? (int?)bossMonster.CurrentPhase : null,
        Skills = monster.Skills.Select(skill => new
        {
            skill.Id,
            skill.Name,
            skill.RequiredLevel,
            skill.Cost,
            skill.Power,
            skill.Cooldown,
            skill.ElapsedTime,
            skill.TargetType,
            skill.SkillType,
            skill.SkillCategory,
            DamageType = skill is DamageSkill damage ? (DamageType?)damage.DamageType : null,
            Phase = skill is BossSkill boss ? (int?)boss.Phase : null,
            Support = skill is SupportSkill support ? new { support.Duration, support.StatAffected, support.SupportEffect } : null
        }).ToArray()
    };

    public void Dispose()
    {
        Events.Dispose();
        World.Dispose();
    }
}