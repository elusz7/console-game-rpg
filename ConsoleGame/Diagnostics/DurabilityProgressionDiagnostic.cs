using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticDurabilityHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class DurabilityProgressionDiagnostic
{
    public static void DurabilityProgressionDiagnosticLoop(IServiceProvider services, int iterations = 100,
        int maximumLevel = 30, int selectionSeed = 42, int weaponWearPerMonster = 3, int armorWearPerMonster = 2,
        Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        if (maximumLevel is < 1 or > 30) throw new ArgumentOutOfRangeException(nameof(maximumLevel));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weaponWearPerMonster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(armorWearPerMonster);
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var dao = provider.GetRequiredService<IItemDao>();
        var factory = provider.GetRequiredService<IMonsterFactory>();
        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes().Where(a => a.IsCore)
            .OrderBy(a => a.Id).ToList();
        var runes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes().Select(r => r.Rune).DistinctBy(r => r.Id)
            .OrderBy(r => r.Id).ToList();
        if (archetypes.Count == 0) throw new InvalidOperationException("No core archetypes.");
        var random = new System.Random(selectionSeed);

        DurabilityProgressionReporter.PrintHeader(iterations, maximumLevel, selectionSeed, weaponWearPerMonster, armorWearPerMonster);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine("Maintenance demand: Generated population counts multiplied by configured wear per monster.");
        Console.WriteLine("Wear mechanics: Controlled synthetic combat targets.");

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        var reporter = new DiagnosticProgressReporter("DurabilityProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {archetypes.Count} archetypes | {totalIterations:N0} sampling iterations | Weapon wear: {weaponWearPerMonster} | Armor wear: {armorWearPerMonster}");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var scalingProfile = CreateReferenceProfile(archetypes, level);
            scalingProfile.Validate();

            var pool = dao.GetItemsAvailableAtLevel(level);
            var groups = pool.Where(i => i is Weapon or Armor)
                .GroupBy(i => $"{(i is Weapon ? "Weapon" : "Armor")}/{GroupName(i)}").OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.ToList());
            var repairs = pool.OfType<Consumable>().Where(c => c.ConsumableType == ConsumableType.Durability).ToList();
            if (groups.Count == 0 || repairs.Count == 0)
                throw new InvalidOperationException($"Level {level}: missing equipment or repair templates.");
            var maintenance = new Dictionary<string, MaintenanceStats>();
            var wear = new Dictionary<string, DurabilityWearStats>();
            var lifecycle = new Dictionary<string, LifecycleStats>();
            var resale = new Dictionary<string, DiagnosticDecimalMetric>();
            var counts = new Dictionary<string, DiagnosticDecimalMetric>();
            var expectedMaintenance = new HashSet<string>();
            var expectedWear = new HashSet<string>();
            var expectedLifecycle = new HashSet<string>();
            var expectedResale = new HashSet<string>();
            for (var iteration = 0; iteration < iterations; iteration++)
            {
                var populations = new Dictionary<string, int>();
                if (level <= 20) populations["Campaign"] = factory.GenerateMonsters(level, true, level * 5, scalingProfile).Count;
                populations["Adventure"] = factory.GenerateMonsters(level, false, level * 5, scalingProfile).Count;
                foreach (var (mode, count) in populations) Get(counts, mode).Add(count);
                var repair = GenerateConsumable(PickItem(repairs, random, highest: true)!);
                foreach (var (group, candidates) in groups)
                {
                    var item = GenerateItem(PickItem(candidates, random, highest: true)!);
                    if (item.Durability != Item.MAX_DURABILITY || item.GetBuyPrice() <= 0)
                        throw new InvalidOperationException("Invalid fresh equipment.");
                    foreach (var (mode, count) in populations)
                    {
                        var demand = checked(count * (item is Weapon ? weaponWearPerMonster : armorWearPerMonster));
                        foreach (var profile in Enum.GetValues<DurabilityProfile>())
                        foreach (var policy in Enum.GetValues<DurabilityRepairPolicy>())
                        foreach (int? limit in new int?[] { 0, 3, null })
                        {
                            var key = $"{group}/{mode}/{profile}/{policy}/{(limit?.ToString() ?? "Unlimited")}";
                            expectedMaintenance.Add(key);
                            Get(maintenance, key).Add(Simulate(item, repair, profile, policy, demand, limit),
                                item.RequiredLevel, limit);
                        }
                    }

                    var archetype = archetypes.First(a =>
                        item is not Weapon w ||
                        PlayerEquipmentManager.IsWeaponDamageTypeCompatible(
                            a.ArchetypeType, w.DamageType));
                    foreach (var durability in new[] { 1, Item.MAX_DURABILITY })
                    {
                        foreach (var dodge in new[] { false, true })
                        {
                            if (item is Weapon)
                                ObserveWear(item, archetype, level, durability, dodge, null,
                                    $"{group}/Basic/{durability}/{dodge}", wear, expectedWear);
                            else
                                foreach (var type in Enum.GetValues<DamageType>())
                                    ObserveWear(item, archetype, level, durability, dodge, type,
                                        $"{group}/Incoming-{type}/{durability}/{dodge}", wear, expectedWear);
                        }
                    }

                    if (item is Weapon)
                        ObserveOtherWeaponActions(item, archetype, level, group, wear, expectedWear);
                    VerifyBrokenRepair(item, repair);
                    // Upgrade fresh and worn items separately, holding base value constant.
                    foreach (var durability in new[] { 1, Item.MAX_DURABILITY })
                    {
                        var copy = CopyEquipment(item);
                        copy.Durability = durability;
                        var key = $"{group}/Enchant/{durability}";
                        expectedLifecycle.Add(key);
                        EvaluateUpgrade(copy, false, Get(lifecycle, key));
                        if (item is Armor)
                        {
                            key = $"{group}/Reforge/{durability}";
                            expectedLifecycle.Add(key);
                            EvaluateUpgrade(copy, true, Get(lifecycle, key));
                        }
                    }

                    ObserveCurse(item, archetype, level, false, $"{group}/Curse", lifecycle, expectedLifecycle);
                    ObserveCurse(item, archetype, level, true, $"{group}/Purify", lifecycle, expectedLifecycle);
                    var rune = runes.FirstOrDefault(r =>
                        r.Rarity == RarityLevel.Common && (item is Weapon ? r is WeaponRune : r is ArmorRune));
                    if (rune == null) throw new InvalidOperationException($"Missing common rune for {group}.");
                    foreach (var durability in new[] { 0, 1, 10, 25, Item.MAX_DURABILITY })
                        ObserveSale(item, archetype, level, rune, durability, group, resale, expectedResale);
                }

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {iteration + 1}/{iterations} | {groups.Count} equipment groups");
            }

            DurabilityProgressionValidator.Validate(iterations, level, maintenance, wear, lifecycle, resale, counts,
                expectedMaintenance, expectedWear, expectedLifecycle, expectedResale);
            DurabilityProgressionReporter.PrintLevel(level, counts, maintenance, wear, lifecycle, resale);
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Durability progression iteration count mismatch.");

        Console.WriteLine("\n================ END DURABILITY PROGRESSION ================");

        reporter.Report($"All {reporter.Completed:N0} sampling iterations completed and passed validation.");
    }

    private static Player NewPlayer(Archetype template, int level, IRandomProvider random)
    {
        var player = new Player(random)
            { Name = "Durability sample", ArchetypeId = template.Id, Archetype = template.CreateRuntimeArchetype(1) };
        player.Initialize();
        while (player.Level < level) player.LevelUp();
        player.Inventory.Capacity = 1000000M;
        player.Inventory.Gold = 1000000M;
        return player;
    }

    private static void ObserveWear(Item source, Archetype archetype, int level, int durability, bool dodge,
        DamageType? incoming, string key, Dictionary<string, DurabilityWearStats> rows, HashSet<string> expected)
    {
        var random = new WearRandom(dodge);
        var player = NewPlayer(archetype, level, random);
        var item = CopyEquipment(source);
        item.Durability = durability;
        player.Inventory.AddItem(item);
        player.Equip(item);
        AttackResolutionResult result;
        if (incoming is { } type)
        {
            player.DodgeChance = 0.33M;
            result = player.TakeDamage(new AttackDamage(Math.Max(1, level * 3), type, 0, null));
        }
        else
        {
            var target = new Monster(random)
            {
                Name = "Wear target", Level = level, MaxHealth = 1000000, CurrentHealth = 1000000, DodgeChance = 0.33M
            };
            result = player.Attack(target);
        }

        var broken = item.Durability == 0;
        var unequipped = !player.Equipment.Any(e => ReferenceEquals(e, item)) && !((IEquippable)item).IsEquipped();
        var actualWear = durability - item.Durability;
        if (actualWear < 0 || item.Durability < 0 || result.FinalStandardDamage < 0 || result.FinalElementalDamage < 0 ||
            (result.IsDodged && (result.FinalStandardDamage != 0 || result.FinalElementalDamage != 0)))
            throw new InvalidOperationException("Invalid wear or resolved damage observation.");
        if (result.IsDodged != dodge || (item is Weapon && actualWear != 1) ||
            (item is Armor && dodge && actualWear != 0))
            throw new InvalidOperationException("Unexpected wear/dodge behavior.");
        expected.Add(key);
        Get(rows, key).Add(result.IsDodged, actualWear, broken, unequipped,
            (long)result.FinalStandardDamage + result.FinalElementalDamage);
    }

    private static void ObserveOtherWeaponActions(Item source, Archetype archetype, int level, string group,
        Dictionary<string, DurabilityWearStats> rows, HashSet<string> expected)
    {
        var random = new WearRandom(false);
        var player = NewPlayer(archetype, level, random);
        var item = CopyEquipment(source);
        item.Durability = 1;
        player.Inventory.AddItem(item);
        player.Equip(item);
        var target = new Monster(random)
            { Name = "Wear target", Level = level, MaxHealth = 1000000, CurrentHealth = 1000000 };
        // Controlled zero-cost damage skill; tests wear mechanics, not actual skill availability.
        var damageType = archetype.ArchetypeType switch
        {
            ArchetypeType.Martial => DamageType.Martial,
            ArchetypeType.Magical => DamageType.Magical,
            ArchetypeType.Hybrid => DamageType.Hybrid,
            _ => throw new ArgumentOutOfRangeException(nameof(archetype.ArchetypeType))
        };

        DamageSkill skill = damageType == DamageType.Magical
            ? new MagicSkill()
            : new MartialSkill();

        skill.Name = "Diagnostic damage skill";
        skill.RequiredLevel = 1;
        skill.Power = 100;
        skill.Cost = 0;
        skill.Cooldown = 1;
        skill.TargetType = TargetType.SingleEnemy;
        skill.DamageType = damageType;
        skill.InitializeSkill(level);
        var hit = skill.Activate(player, singleEnemy: target).AttackResults.Single();
        if (item.Durability != 1) throw new InvalidOperationException("Damage skill consumed weapon durability.");
        var key = $"{group}/SyntheticDamageSkill/1/False";
        expected.Add(key);
        Get(rows, key).Add(hit.IsDodged, 0, false, false, (long)hit.FinalStandardDamage + hit.FinalElementalDamage);
        var reduction = Math.Max(player.GetStat(StatType.Attack), player.GetStat(StatType.Magic));
        player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted), reduction, 1));
        try
        {
            player.Attack(target);
            throw new InvalidOperationException("Expected suppressed attack rejection.");
        }
        catch (AttackException)
        {
        }

        if (item.Durability != 1) throw new InvalidOperationException("Suppressed attack consumed weapon durability.");
        key = $"{group}/SuppressedBasic/1/False";
        expected.Add(key);
        Get(rows, key).Add(false, 0, false, false, 0);
    }

    private static void VerifyBrokenRepair(Item source, Consumable repair)
    {
        var item = CopyEquipment(source);
        item.Durability = 0;
        var charge = CopyConsumable(repair);
        var before = charge.Durability;
        try
        {
            charge.UseOn(item);
            throw new InvalidOperationException("Broken equipment accepted repair.");
        }
        catch (ItemDurabilityException)
        {
        }

        if (item.Durability != 0 || charge.Durability != before)
            throw new InvalidOperationException("Rejected repair mutated equipment or charges.");
    }

    private static void ObserveCurse(Item source, Archetype archetype, int level, bool purify, string key,
        Dictionary<string, LifecycleStats> rows, HashSet<string> expected)
    {
        var player = NewPlayer(archetype, level, new WearRandom(false));
        var item = CopyEquipment(source);
        var cursed = (ICursable)item;
        player.Inventory.AddItem(item);
        cursed.Curse();
        var before = player.MaxHealth;
        var hp = player.CurrentHealth;
        var gold = player.Inventory.Gold;
        var price = cursed.GetPurificationPrice();
        if (purify) cursed.Purify();
        player.Equip(item);
        var loss = before - player.MaxHealth;
        var cost = gold - player.Inventory.Gold;
        if (cursed.IsCursed() ||
            (purify ? loss != 0 || cost != price : loss != Math.Max(1, (int)Math.Floor(before * 0.10M)) || cost != 0) ||
            hp - player.CurrentHealth != loss)
            throw new InvalidOperationException("Curse or purification does not reconcile.");
        expected.Add(key);
        Get(rows, key).Add(true, cost, 0, 0, 0, 0, 0, 0, loss);
    }

    private static void ObserveSale(Item source, Archetype archetype, int level, Rune rune, int durability,
        string group, Dictionary<string, DiagnosticDecimalMetric> rows, HashSet<string> expected)
    {
        var item = CopyEquipment(source);
        item.Durability = durability;
        var plain = item.GetSellPrice();
        var player = NewPlayer(archetype, level, new WearRandom(false));
        player.Inventory.AddItem(item);
        // Attach while usable, then restore benchmark wear (including broken state).
        item.Durability = Math.Max(1, durability);
        player.AddRune(rune, 1);
        player.AddRune(rune, 1);
        player.EquipRune((IEquippable)item, player.Inventory.Runes.Single());
        item.Durability = durability;
        var withRune = item.GetSellPrice();
        var gold = player.Inventory.Gold;
        player.Sell(item);
        if (player.Inventory.Gold - gold != withRune || player.Inventory.Items.Contains(item) ||
            item.Inventory != null || player.Inventory.Runes.Sum(r => r.Quantity) != 1 ||
            player.Inventory.Runes.Single().GetNumberOfUnequippedCopies() != 1 || withRune < plain)
            throw new InvalidOperationException("Runed sale or ownership does not reconcile.");
        foreach (var (name, value) in new[]
                 {
                     ("Plain", plain), ("Runed", withRune), ("RunePremium", withRune - plain),
                     ("PlainPercent", 100M * plain / source.GetBuyPrice())
                 })
        {
            var key = $"{group}/{durability}/{name}";
            expected.Add(key);
            Get(rows, key).Add(value);
        }
    }

    private sealed class WearRandom(bool dodge) : IRandomProvider
    {
        private readonly System.Random _random = new(42);
        public int Next() => _random.Next();
        public int Next(int maxValue) => _random.Next(maxValue);
        public int Next(int minValue, int maxValue) => _random.Next(minValue, maxValue);
        public double NextDouble() => dodge ? 0.0 : 0.999999;
    }
}