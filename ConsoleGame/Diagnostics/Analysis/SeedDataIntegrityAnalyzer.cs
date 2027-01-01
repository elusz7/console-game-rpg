using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Analysis;

public static class SeedDataIntegrityAnalyzer
{
    public static SeedDataIntegrityResults Analyze(List<Archetype> archetypes, List<Skill> skills, List<Monster> monsters,
        IReadOnlyDictionary<int, List<Item>> itemPools, List<Ingredient> ingredients, List<Recipe> recipes, List<MonsterDrop> drops, List<Room> rooms, int max)
    {
        var archetypeCoverage = archetypes.Select(c => new ArchetypeSeedCoverage(c.Id, c.Name, skills.Count(s => s.ArchetypeId == c.Id), c.MaxResource, c.RecoveryRate)).ToList();
        var unassigned = skills.Where(s => s.ArchetypeId == null && s.MonsterId == null).ToList();
        var eligible = unassigned.Where(s => monsters.Any(m => m.Level <= max && s.RequiredLevel <= max &&
            (s.MinimumThreatLevel == null || s.MinimumThreatLevel <= m.ThreatLevel) &&
            (s is not BossSkill || m.ThreatLevel == ThreatLevel.Boss) &&
            (s is not UltimateSkill || m.ThreatLevel >= ThreatLevel.Elite))).Select(s => s.Id).ToHashSet();
        var (ingredientCoverage, dropCoverage, recipeCoverage) = AnalyzeCrafting(ingredients, recipes, drops, monsters, max);
        return new SeedDataIntegrityResults(archetypeCoverage, AnalyzeMonsters(monsters, unassigned, max), eligible,
            AnalyzeItems(itemPools), ingredientCoverage, dropCoverage, recipeCoverage, AnalyzeMap(rooms));
    }

    private static List<MonsterSeedCoverage> AnalyzeMonsters(List<Monster> monsters, List<Skill> unassigned, int max)
    {
        var rows = new List<MonsterSeedCoverage>();
        for (var level = 1; level <= max; level++)
        foreach (var threat in Enum.GetValues<ThreatLevel>())
        {
            var pool = unassigned.Where(s => s.RequiredLevel <= level && (s.MinimumThreatLevel == null || s.MinimumThreatLevel <= threat)).ToList();
            rows.Add(new MonsterSeedCoverage(level, threat, monsters.Count(m => m.Level <= level && m.ThreatLevel == threat),
                pool.Count(s => s is DamageSkill && s is not (BossSkill or UltimateSkill)), pool.Count(s => s is SupportSkill),
                threat >= ThreatLevel.Elite ? pool.Count(s => s is UltimateSkill) : 0,
                threat == ThreatLevel.Boss ? pool.Count(s => s is BossSkill) : 0));
        }
        return rows;
    }

    private static List<ItemSeedCoverage> AnalyzeItems(IReadOnlyDictionary<int, List<Item>> itemPools)
    {
        var rows = new List<ItemSeedCoverage>();
        foreach (var (level, pool) in itemPools.OrderBy(p => p.Key))
        {
            void Add(string category, string type, IEnumerable<Item> matches)
            {
                var items = matches.ToList();
                rows.Add(new ItemSeedCoverage(level, category, type, items.Count, items.Select(i => i.RequiredLevel).DefaultIfEmpty(0).Max()));
            }
            foreach (var type in new[] { DamageType.Martial, DamageType.Magical })
                Add("Weapon", type.ToString(), pool.OfType<Weapon>().Where(w => w.DamageType == type || w.DamageType == DamageType.Hybrid));
            foreach (var slot in Enum.GetValues<ArmorType>())
                Add("Armor", slot.ToString(), pool.OfType<Armor>().Where(i => i.ArmorType == slot));
            foreach (var type in Enum.GetValues<ConsumableType>())
                Add("Consumable", type.ToString(), pool.OfType<Consumable>().Where(i => i.ConsumableType == type));
            Add("Valuable", "", pool.OfType<Valuable>());
        }
        return rows;
    }

    private static (List<IngredientSeedCoverage>, List<DropSeedCoverage>, Dictionary<int, RecipeSeedCoverage>) AnalyzeCrafting(
        List<Ingredient> ingredients, List<Recipe> recipes, List<MonsterDrop> drops, List<Monster> monsters, int max)
    {
        // Zero base rates can still yield drops with the positive production level bonus.
        var direct = drops.Where(d => Enum.IsDefined(d.Element) && Enum.IsDefined(d.ThreatLevel) && d.DropRate >= 0M && d.DropRate <= 100M &&
            monsters.Any(m => m.Level <= max && m.ThreatLevel == d.ThreatLevel)).Select(d => d.IngredientId).ToHashSet();
        var reachable = direct.ToHashSet();
        foreach (var rarity in Enum.GetValues<RarityLevel>().OrderBy(r => r))
        {
            var essence = ingredients.Where(i => i.ComponentType == ComponentType.Essence && i.EssenceRarity == rarity).ToList();
            if (essence.Count == 1 && ingredients.Any(i => i.ComponentType == ComponentType.Essence && i.EssenceRarity < rarity && reachable.Contains(i.Id)))
                reachable.Add(essence[0].Id);
        }
        var ingredientCoverage = ingredients.OrderBy(i => i.Id).Select(i => new IngredientSeedCoverage(i, drops.Count(d => d.IngredientId == i.Id),
            recipes.Count(r => r.Ingredients.Any(ri => ri.IngredientId == i.Id)),
            direct.Contains(i.Id) ? IngredientSource.Direct : reachable.Contains(i.Id) ? IngredientSource.Transmutation : IngredientSource.None)).ToList();
        var dropCoverage = new List<DropSeedCoverage>();
        foreach (var element in Enum.GetValues<ElementType>())
        foreach (var threat in Enum.GetValues<ThreatLevel>())
        {
            var pool = drops.Where(d => d.Element == element && d.ThreatLevel == threat).ToList();
            dropCoverage.Add(new DropSeedCoverage(element, threat, pool.Count, pool.Sum(d => d.DropRate), pool.Select(d => d.IngredientId).ToHashSet()));
        }
        var recipeCoverage = recipes.OrderBy(r => r.Id).ToDictionary(r => r.Id, r => new RecipeSeedCoverage(r.Id, r.Name, r.RuneId,
            r.Ingredients.Count, r.Ingredients.Sum(i => (long)i.Quantity), r.Ingredients.Where(i => !reachable.Contains(i.IngredientId)).Select(i => i.IngredientId).ToList()));
        return (ingredientCoverage, dropCoverage, recipeCoverage);
    }

    private static MapSeedCoverage AnalyzeMap(List<Room> rooms)
    {
        var entrances = rooms.Where(r => string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase)).ToList();
        var visited = new HashSet<int>();
        if (entrances.Count != 1) return new MapSeedCoverage(false, rooms.Count, visited);
        var byId = rooms.ToDictionary(r => r.Id);
        var queue = new Queue<int>();
        queue.Enqueue(entrances[0].Id);
        while (queue.TryDequeue(out var id))
        {
            if (!byId.TryGetValue(id, out var room) || !visited.Add(id)) continue;
            foreach (var link in new[] { room.NorthId, room.SouthId, room.EastId, room.WestId })
                if (link.HasValue && !visited.Contains(link.Value)) queue.Enqueue(link.Value);
        }
        return new MapSeedCoverage(true, rooms.Count, visited);
    }
}
