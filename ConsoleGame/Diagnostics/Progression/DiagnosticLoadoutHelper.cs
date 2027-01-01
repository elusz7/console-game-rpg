
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Random;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticLoadoutHelper
{
    public enum GearProfile
    {
        Progression,
        Current,
        Lagged,
        Scheduled,
        Enchanted,
        Runed,
        FullProgression
    }

    public const int GEAR_LAG = 3;
    private static readonly ElementType[] Elements = Enum.GetValues<ElementType>();
    private static readonly RarityLevel[] Rarities = Enum.GetValues<RarityLevel>().OrderBy(r => (int)r).ToArray();

    public sealed class Loadout
    {
        public readonly List<Item> Items = [];
        public readonly List<InventoryRune> Runes = [];
        public Weapon Weapon => Items.OfType<Weapon>().Single();
        public int SourceWeaponLevel, EnchantedCount;
        public decimal EnchantCost;
    }

    public static int AcquisitionLevel(int level) => (level - 1) / 2 * 2 + 1;

    public static (RarityLevel Rarity, int Tier) RuneAt(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        const int levelsPerUpgrade = 2;
        const int tiersPerRarity = 3;

        var maximumStep = Rarities.Length * tiersPerRarity - 1;
        var step = Math.Min((level - 1) / levelsPerUpgrade, maximumStep);

        return (Rarities[step / tiersPerRarity], 1 + step % tiersPerRarity);
    }

    public static Loadout BuildLoadout(Player p, GearProfile profile, int level, int iteration, int archetype, int seed,
        Dictionary<int, List<Item>> pools, Dictionary<(bool, ElementType, RarityLevel), Rune> runes)
        => BuildLoadout(p, profile, level, iteration, archetype, seed, pools, runes, null, null);

    public static Loadout BuildLoadout(Player p, GearProfile profile, int level, int iteration, int archetype, int seed,
        Dictionary<int, List<Item>> pools, Dictionary<(bool, ElementType, RarityLevel), Rune> runes, DiagnosticWorldSeedContext? world,
        IRandomProvider? runtimeRandom)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutBuild);

        if (world != null && runtimeRandom == null)
            throw new ArgumentNullException(nameof(runtimeRandom));

        ClearLoadout(p);

        var scheduled = Scheduled(profile);
        var acquisition = scheduled ? AcquisitionLevel(level) :
            profile == GearProfile.Lagged ? Math.Max(1, level - GEAR_LAG) : level;

        var highest = scheduled || profile == GearProfile.Current;
        var enchant = (profile is GearProfile.Enchanted or GearProfile.FullProgression) && level % 2 == 0;
        var runed = profile is GearProfile.Runed or GearProfile.FullProgression;
        var channel = scheduled ? 0 : 10 + (int)profile;

        // Preserve the scheduled odd/even acquisition pairing; omit threat and archetype
        // from shared loadout inputs. Combat randomness is attached after preparation.
        var loadoutScenario = world == null ? null : new DiagnosticScenarioKey(world.Scenario.BaseSeed,
            world.Scenario.DiagnosticFamily + "-loadout", world.Scenario.AdventureMode, world.Scenario.IterationIndex, acquisition);

        int SelectionSeed(DiagnosticRandomDomain domain, int legacyChannel, params int[] key) => loadoutScenario == null
            ? Seed(seed, iteration, archetype, acquisition, legacyChannel)
            : DiagnosticSeedGenerator.GenerateEvent(loadoutScenario, domain, key);

        var selection = new System.Random(SelectionSeed(DiagnosticRandomDomain.WeaponSelection, channel, channel));
        var pool = pools[acquisition];
        var gear = new Loadout();

        var compatibleWeapons = pool.OfType<Weapon>()
            .Where(w => PlayerEquipmentManager.IsWeaponDamageTypeCompatible(
                p.Archetype.ArchetypeType, w.DamageType));

        var weaponTemplate = Pick(compatibleWeapons, highest, selection);

        if (weaponTemplate == null)
            throw new InvalidOperationException($"No compatible weapon: {p.Archetype.Name}, acquisition {acquisition}.");

        gear.SourceWeaponLevel = weaponTemplate.RequiredLevel;

        var weaponRandom = new EnchantmentSuccessRandom(SelectionSeed(DiagnosticRandomDomain.ItemStatRoll, channel + 100, channel, 0));

        var weapon = new Weapon(weaponRandom)
        {
            Name = weaponTemplate.Name, Description = weaponTemplate.Description,
            RequiredLevel = weaponTemplate.RequiredLevel, Weight = weaponTemplate.Weight,
            ItemType = weaponTemplate.ItemType, DamageType = weaponTemplate.DamageType
        };

        PrepareItem(p, gear, weapon, weaponRandom, enchant);

        if (runtimeRandom != null)
            weaponRandom.UseRuntimeRandom(runtimeRandom);

        if (world != null)
            selection = new System.Random(SelectionSeed(DiagnosticRandomDomain.ArmorSelection, channel, channel, 0));

        // Stable slot ordering across the paired odd/even levels and all scheduled profiles.
        List<IGrouping<ArmorType, Armor>> armorGroups;

        using (DiagnosticProfiler.Measure(ProfileArea.LoadoutTemplateSelection))
        {
            armorGroups = pool.OfType<Armor>().GroupBy(a => a.ArmorType).OrderBy(g => g.Key)
                .OrderBy(_ => selection.Next()).ToList();
        }

        var count = profile == GearProfile.Current ? armorGroups.Count : Math.Min(level, armorGroups.Count);

        for (var slot = 0; slot < count; slot++)
        {
            var armorSelection = world == null ? selection : new System.Random(SelectionSeed(DiagnosticRandomDomain.ArmorSelection, channel, channel, 1, (int)armorGroups[slot].Key));

            var armorTemplate = Pick(armorGroups[slot], highest, armorSelection)!;

            var armorRandom = new EnchantmentSuccessRandom(SelectionSeed(DiagnosticRandomDomain.ItemStatRoll, channel + 200 + slot, channel, 1, (int)armorGroups[slot].Key));

            var armor = new Armor(armorRandom)
            {
                Name = armorTemplate.Name, Description = armorTemplate.Description,
                RequiredLevel = armorTemplate.RequiredLevel, Weight = armorTemplate.Weight,
                ItemType = armorTemplate.ItemType, ArmorType = armorTemplate.ArmorType
            };

            PrepareItem(p, gear, armor, armorRandom, enchant);

            if (runtimeRandom != null)
                armorRandom.UseRuntimeRandom(runtimeRandom);
        }

        if (runed)
        {
            var (rarity, tier) = RuneAt(level);
            var runeRandom = new System.Random(SelectionSeed(DiagnosticRandomDomain.RuneSelection, 500, 0));

            AttachRune(p, weapon, runes[(true, Elements[runeRandom.Next(Elements.Length)], rarity)], tier);

            // Armor coverage ramps up independently: one slot at L3, then L7, L11, L15.
            var armorCount = level < 3 ? 0 : 1 + (level - 3) / 4;

            foreach (var armor in gear.Items.OfType<Armor>().Take(armorCount))
                AttachRune(p, armor, runes[(false, Elements[runeRandom.Next(Elements.Length)], rarity)], tier);
        }

        gear.Runes.AddRange(p.Inventory.Runes);

        ValidateLoadout(p, gear);

        p.ClearActionItems();

        return gear;
    }

    private static void PrepareItem(Player p, Loadout gear, Item item, EnchantmentSuccessRandom random, bool enchant)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutItemPreparation);

        item.CalculateStatsByLevel();
        item.CalculateValue();
        p.Inventory.AddItem(item);

        if (enchant && item.RequiredLevel < p.Level)
        {
            using var enchantmentTiming = DiagnosticProfiler.Measure(ProfileArea.LoadoutItemEnchantment);

            var previousGold = p.Inventory.Gold;

            var price = item switch
            {
                Weapon w => w.GetEnchantmentPrice(),
                Armor a => a.GetEnchantmentPrice(),
                _ => throw new InvalidOperationException()
            };

            p.Inventory.Gold = price + 1M;

            try
            {
                random.ForceNextEnchantSuccess();

                if (item is Weapon w) w.Enchant();
                else if (item is Armor a) a.Enchant();

                gear.EnchantedCount++;
                gear.EnchantCost += price + 1M - p.Inventory.Gold;
            }
            finally
            {
                p.Inventory.Gold = previousGold;
            }
        }

        p.Equip(item);
        gear.Items.Add(item);
    }

    private static void AttachRune(Player p, IEquippable item, Rune definition, int tier)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutRuneAttachment);

        p.AddRune(definition, tier);

        var owned = p.Inventory.Runes.Single(r => r.RuneId == definition.Id && r.Tier == tier);

        p.EquipRune(item, owned);
    }

    private static void ClearLoadout(Player p)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutClear);

        foreach (var item in p.Equipment.OfType<Item>().ToList())
            p.Unequip(item);

        foreach (var item in p.Inventory.Items.ToList())
            p.Inventory.RemoveItem(item);

        // Diagnostic-only detached loadouts retain their own rune records for boss replay.
        p.Inventory.Runes.Clear();
    }

    public static void RestoreLoadout(Player p, Loadout gear)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutRestore);

        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(gear);

        ClearLoadout(p);

        p.Inventory.Runes.AddRange(gear.Runes);

        foreach (var item in gear.Items)
        {
            p.Inventory.AddItem(item);
            p.Equip(item);
        }

        ValidateLoadout(p, gear);

        p.ClearActionItems();
    }

    private static void ValidateLoadout(Player p, Loadout gear)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutValidation);

        foreach (var item in gear.Items)
        {
            if (!p.Inventory.Items.Any(i => ReferenceEquals(i, item)))
                throw new InvalidOperationException($"Loadout item missing from inventory: {item.Name}.");

            if (item is IEquippable equipment)
            {
                if (!equipment.IsEquipped())
                    throw new InvalidOperationException($"Loadout item is not equipped: {item.Name}.");

                if (equipment.EquippedRune is { } rune &&
                    !p.Inventory.Runes.Any(r => ReferenceEquals(r, rune.InventoryRune)))
                {
                    throw new InvalidOperationException($"Loadout rune missing from inventory: {item.Name}.");
                }
            }
        }

        foreach (var rune in p.Inventory.Runes)
        {
            var available = rune.GetNumberOfUnequippedCopies();

            if (available < 0 || available > rune.Quantity)
                throw new InvalidOperationException($"Invalid loadout rune quantity: {rune.Rune.Name}.");
        }
    }

    private static int Seed(int seed, int iteration, int archetype, int level, int channel) =>
        unchecked(seed * 397 ^ iteration * 7919 ^ archetype * 104729 ^ level * 1009 ^ channel * 48611);

    private static bool Scheduled(GearProfile profile) => profile is GearProfile.Scheduled or GearProfile.Enchanted
        or GearProfile.Runed or GearProfile.FullProgression;

    private static T? Pick<T>(IEnumerable<T> source, bool highest, System.Random random) where T : Item
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.LoadoutTemplateSelection);

        var list = source.OrderBy(i => i.RequiredLevel).ThenBy(i => i.Id).ToList();

        if (list.Count == 0) return null;

        if (highest)
        {
            var max = list.Max(i => i.RequiredLevel);
            list = list.Where(i => i.RequiredLevel == max).ToList();
        }

        return list[random.Next(list.Count)];
    }
}