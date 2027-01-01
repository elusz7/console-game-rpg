using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class SeedDataIntegrityValidator
{
    private const int MinimumMonsterUltimateLevel = 7;

    public static void ValidateMigrations(SeedDataAudit audit, IEnumerable<string> pendingMigrations)
    {
        foreach (var migration in pendingMigrations)
            audit.Warn(false, "Migrations", migration, "Migration not applied.");
    }

    private static string Key(int id, string name) => $"#{id} {name}";
    private static bool Defined<T>(T? value) where T : struct, Enum => !value.HasValue || Enum.IsDefined(value.Value);
    private static void Names<T>(SeedDataAudit a, string section, IEnumerable<T> rows, Func<T, int> id, Func<T, string> name)
    {
        foreach (var row in rows) a.Require(id(row) > 0 && !string.IsNullOrWhiteSpace(name(row)), section, Key(id(row), name(row)), "Missing name or invalid ID.");
        foreach (var group in rows.GroupBy(name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            a.Warn(false, section, group.Key ?? "(null)", $"Duplicate name: IDs {string.Join(", ", group.Select(id))}.");
    }

    public static void ValidateCharacters(SeedDataAudit a, List<Archetype> archetypes, List<Skill> skills, List<Monster> monsters, SeedDataIntegrityResults analysis)
    {
        Names(a, "Archetype", archetypes, x => x.Id, x => x.Name);
        Names(a, "Skill", skills, x => x.Id, x => x.Name);
        Names(a, "Monster", monsters, x => x.Id, x => x.Name);
        var archetypeIds = archetypes.Select(x => x.Id).ToHashSet();
        var monsterIds = monsters.Select(x => x.Id).ToHashSet();
        a.Require(archetypes.Any(x => x.IsCore), "Archetype", "Core", "No core archetypes.");
        foreach (var c in archetypes)
        {
            var k = Key(c.Id, c.Name);
            a.Require(Enum.IsDefined(c.ArchetypeType) && c.HealthBase > 0 && c.MaxResource >= 0 && c.RecoveryRate >= 0, "Archetype", k, "Invalid type, health or resource configuration.");
            a.Require(c.AttackBonus >= 0M && c.MagicBonus >= 0M && c.DefenseBonus >= 0M && c.ResistanceBonus >= 0M && c.Speed >= 0M, "Archetype", k, "Negative base stat.");
            a.Require(new[] { c.AttackMultiplier, c.MagicMultiplier, c.DefenseMultiplier, c.ResistanceMultiplier, c.SpeedMultiplier, c.ResourceMultiplier, c.RecoveryGrowth }.All(n => n >= 0M), "Archetype", k, "Negative growth multiplier.");
            var owned = skills.Where(s => s.ArchetypeId == c.Id).ToList();
            if (c.IsCore) a.Warn(owned.Any(s => s.RequiredLevel == 1 && s is DamageSkill), "Archetype", k, "No level-one damage skill.");
        }
        foreach (var m in monsters)
        {
            var k = Key(m.Id, m.Name);

            a.Require(m.Level > 0, "Monster", k, "Invalid minimum level.");

            a.Require(Enum.IsDefined(m.ThreatLevel) && Enum.IsDefined(m.DamageType),
                "Monster", k, "Invalid threat or damage type.");

            a.Require(
                (m is BossMonster) == (m.ThreatLevel == ThreatLevel.Boss) &&
                (m is EliteMonster) == (m.ThreatLevel == ThreatLevel.Elite),
                "Monster", k, "Runtime subtype does not match threat.");

            var expectedMonsterType = m.ThreatLevel switch
            {
                ThreatLevel.Elite => "EliteMonster",
                ThreatLevel.Boss => "BossMonster",
                _ => "Monster"
            };

            a.Require(m.MonsterType == expectedMonsterType,
                "Monster", k, $"Invalid monster discriminator. Expected {expectedMonsterType}.");
            a.Require(Enum.IsDefined(m.CreatureFamily), "Monster", k, "Invalid creature family.");
            a.Warn(m.CreatureFamily != CreatureFamily.Unclassified, "Monster", k, "Monster has no assigned creature family.");
        }
        foreach (var s in skills)
        {
            var k = Key(s.Id, s.Name);
            bool player = s.ArchetypeId.HasValue;
            bool monster = s.MonsterId.HasValue || !player; // Unassigned pool is consumed by MonsterFactory.
            a.Require(!(player && s.MonsterId.HasValue) && (!player || archetypeIds.Contains(s.ArchetypeId!.Value)) && (!s.MonsterId.HasValue || monsterIds.Contains(s.MonsterId.Value)), "Skill", k, "Invalid or ambiguous owner.");
            a.Require(s.RequiredLevel > 0 && s.Power >= 0 && s.Cost >= 0 && s.Cooldown >= 0 && Enum.IsDefined(s.TargetType) && Enum.IsDefined(s.SkillCategory) && Defined(s.MinimumThreatLevel), "Skill", k, "Invalid level, power, cost, cooldown or enum.");
            a.Warn(!player || s.MinimumThreatLevel == null, "Skill", k, "Player skill has monster threat restriction.");
            a.Warn(!monster || s.Cost == 0, "Skill", k, "Monster resource cost is informational.");
            var category = s is SupportSkill ? SkillCategory.Support : s is UltimateSkill or BossSkill ? SkillCategory.Ultimate : SkillCategory.Basic;
            a.Require(s.SkillCategory == category, "Skill", k, "Category does not agree with subtype.");
            if (s is DamageSkill damage)
            {
                a.Require(Enum.IsDefined(damage.DamageType), "Skill", k, "Invalid damage type.");
                a.Require(s.TargetType == TargetType.SingleEnemy || (player && s.TargetType == TargetType.AllEnemies), "Skill", k, "Damage skill has unsupported target.");
                a.Require(s is not BossSkill || !player && s.TargetType == TargetType.SingleEnemy, "Skill", k, "Boss signature cannot be used by a player or target a group.");
            }
            else if (s is SupportSkill support)
            {
                bool enemy = s.TargetType is TargetType.SingleEnemy or TargetType.AllEnemies;
                bool ally = s.TargetType is TargetType.SingleAlly or TargetType.AllAllies;
                a.Require(Enum.IsDefined(support.StatAffected) && Enum.IsDefined(support.SupportEffect), "Skill", k, "Invalid support stat or direction.");
                a.Require(support.SupportEffect == (enemy ? SupportEffectType.Reduce : SupportEffectType.Boost), "Skill", k, "Support direction conflicts with target.");
                a.Require(!(player && ally) && !(monster && s.TargetType == TargetType.AllEnemies), "Skill", k, "Unsupported caster/target combination.");
                a.Require(support.StatAffected == StatType.Health ? support.Duration == 0 && !enemy : support.Duration > 0 && support.Duration < s.Cooldown, "Skill", k, "Invalid healing or modifier duration.");
            }
            else a.Require(false, "Skill", k, "Unsupported skill subtype.");
        }
        foreach (var skill in skills.Where(s => s.ArchetypeId == null && s.MonsterId == null))
            a.Warn(analysis.EligibleUnassignedSkillIds.Contains(skill.Id), "Skill pool", Key(skill.Id, skill.Name), "No eligible monster template within tested level range (ignores behavior-specific restrictions).");
        foreach (var level in analysis.MonsterCoverage.GroupBy(row => row.Level))
            a.Require(level.Any(row => row.Threat != ThreatLevel.Boss && row.TemplateCount > 0), "Adventure", $"L{level.Key}", "No eligible non-boss monster template.");
        foreach (var row in analysis.MonsterCoverage)
        {
            var (level, threat, count, regular, support, ultimate, signature) = row;
            bool required = level <= 20 && (level == 10 ? threat == ThreatLevel.Boss : threat switch { ThreatLevel.Low => true, ThreatLevel.Medium => level >= 2, ThreatLevel.High => level >= 3, ThreatLevel.Elite => level >= 11, ThreatLevel.Boss => level is 15 or 20, _ => false });
            a.Require(!required || count > 0, "Campaign", $"L{level}/{threat}", "Required campaign threat has no eligible monster template.");
            if (count > 0 && threat >= ThreatLevel.Medium) a.Warn(regular > 0, "Skill pool", $"L{level}/{threat}", "No eligible ordinary damage skill.");
            if (count > 0 && threat >= ThreatLevel.Elite && level >= MinimumMonsterUltimateLevel) a.Warn(ultimate > 0, "Skill pool", $"L{level}/{threat}", "No eligible ultimate.");
            if (count > 0 && threat == ThreatLevel.Boss) a.Warn(signature > 0, "Skill pool", $"L{level}/{threat}", "No eligible boss signature.");
        }
    }

    public static void ValidateItems(SeedDataAudit a, List<Item> items, SeedDataIntegrityResults analysis)
    {
        Names(a, "Item", items, x => x.Id, x => x.Name);
        foreach (var item in items)
        {
            var k = Key(item.Id, item.Name);
            a.Require(item.RequiredLevel > 0 && item.Value >= 0 && item.Weight >= 0 && item.Durability >= 0, "Item", k, "Invalid level, value, weight or durability.");
            switch (item)
            {
                case Weapon w: a.Require(w.AttackPower > 0 && Enum.IsDefined(w.DamageType), "Item", k, "Invalid weapon attack or type."); break;
                case Armor armor: a.Require(armor.DefensePower >= 0 && armor.Resistance >= 0 && Enum.IsDefined(armor.ArmorType), "Item", k, "Invalid armor stats or slot."); break;
                case Consumable c: a.Require(c.Power > 0 && c.Durability > 0 && Enum.IsDefined(c.ConsumableType), "Item", k, "Invalid consumable power, charges or type."); break;
                case Valuable: break;
                default: a.Require(false, "Item", k, "Unsupported item subtype."); break;
            }
        }
        foreach (var row in analysis.ItemCoverage)
        {
            var key = $"L{row.Level}/{row.Type}";
            switch (row.Category)
            {
                case "Weapon":
                    a.Require(row.Level != 1 || row.Count > 0, "Item pool", key, "No compatible starter-level weapon.");
                    a.Warn(row.Count > 0 || row.Level == 1, "Item pool", key, "No compatible weapon.");
                    break;
                case "Armor": a.Warn(row.Count > 0, "Item pool", key, "No armor template in production pool."); break;
                case "Consumable": a.Warn(row.Count > 0, "Item pool", key, "No consumable template in production pool."); break;
                case "Valuable": a.Warn(row.Count > 0, "Item pool", $"L{row.Level}", "No valuables."); break;
            }
        }
    }

    public static void ValidateRunes(SeedDataAudit a, List<Rune> runes, List<Ingredient> ingredients, List<Recipe> recipes, List<MonsterDrop> drops, SeedDataIntegrityResults analysis)
    {
        Names(a, "Weapon rune", runes.OfType<WeaponRune>(), x => x.Id, x => x.Name);
        Names(a, "Armor rune", runes.OfType<ArmorRune>(), x => x.Id, x => x.Name);
        Names(a, "Ingredient", ingredients, x => x.Id, x => x.Name);
        Names(a, "Recipe", recipes, x => x.Id, x => x.Name);
        var ingredientById = ingredients.ToDictionary(x => x.Id);
        var runeById = runes.ToDictionary(x => x.Id);
        var coreNames = new Dictionary<ElementType, string>
        {
            [ElementType.Fire] = "Flame Shard", [ElementType.Ice] = "Arctic Shard", [ElementType.Lightning] = "Plasma Shard",
            [ElementType.Nature] = "Wild Shard", [ElementType.Radiance] = "Brilliant Shard", [ElementType.Abyssal] = "Sinister Shard"
        };
        var cores = new Dictionary<ElementType, int>();
        foreach (var (element, name) in coreNames)
        {
            var matches = ingredients.Where(i => i.ComponentType == ComponentType.Core && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            a.Require(matches.Count == 1, "Core", element.ToString(), $"Expected exactly one {name} definition.");
            if (matches.Count == 1) cores[element] = matches[0].Id;
        }
        foreach (var ingredient in ingredients)
        {
            var k = Key(ingredient.Id, ingredient.Name);
            a.Require(Enum.IsDefined(ingredient.ComponentType) && Defined(ingredient.EssenceRarity), "Ingredient", k, "Invalid component or rarity.");
            a.Require((ingredient.ComponentType == ComponentType.Essence) == ingredient.EssenceRarity.HasValue, "Ingredient", k, "Essence rarity must exist only for essences.");
        }
        foreach (var rarity in Enum.GetValues<RarityLevel>())
            a.Require(ingredients.Count(i => i.ComponentType == ComponentType.Essence && i.EssenceRarity == rarity) == 1, "Essence", rarity.ToString(), "Expected exactly one essence definition for transmutation.");
        foreach (var rune in runes)
        {
            var k = Key(rune.Id, rune.Name);
            a.Require(rune is WeaponRune or ArmorRune, "Rune", k, "Unsupported rune subtype.");
            a.Require(Enum.IsDefined(rune.Element) && Enum.IsDefined(rune.Rarity) && rune.Power > 0, "Rune", k, "Invalid element, rarity or power.");
            // Inclusive bounds reject NaN and infinities for double probabilities and also support decimal probabilities.
            if (rune is WeaponRune w) a.Require(w.Duration > 0 && w.StatusEffectChance >= 0 && w.StatusEffectChance <= 100, "Rune", k, "Invalid duration or status chance.");
            a.Require(recipes.Count(r => r.RuneId == rune.Id) == 1, "Rune", k, "Expected exactly one recipe.");
            try
            {
                var powers = Enumerable.Range(1, 3).Select(rune.Use).ToArray();
                a.Require(powers.All(p => p > 0) && powers[0] <= powers[1] && powers[1] <= powers[2], "Rune", k, "Invalid tier power progression.");
            }
            catch (Exception ex) { a.Require(false, "Rune", k, $"Rune.Use failed: {ex.Message}"); }
        }
        foreach (var element in Enum.GetValues<ElementType>())
        foreach (var rarity in Enum.GetValues<RarityLevel>())
        {
            a.Require(runes.Count(r => r is WeaponRune && r.Element == element && r.Rarity == rarity) == 1, "Rune coverage", $"Weapon/{element}/{rarity}", "Expected one definition.");
            a.Require(runes.Count(r => r is ArmorRune && r.Element == element && r.Rarity == rarity) == 1, "Rune coverage", $"Armor/{element}/{rarity}", "Expected one definition.");
        }
        foreach (var d in drops)
        {
            var k = $"{d.Element}/{d.ThreatLevel}/ingredient #{d.IngredientId}";
            a.Require(Enum.IsDefined(d.Element) && Enum.IsDefined(d.ThreatLevel) && d.DropRate >= 0M && d.DropRate <= 100M, "Drop", k, "Invalid element, threat or rate.");
            a.Require(ingredientById.ContainsKey(d.IngredientId), "Drop", k, "Missing ingredient.");
            if (ingredientById.TryGetValue(d.IngredientId, out var i) && i.ComponentType == ComponentType.Core && cores.TryGetValue(d.Element, out var expected))
                a.Require(i.Id == expected, "Core drop", k, $"Wrong core: {i.Name}; expected ingredient #{expected}.");
        }
        foreach (var row in analysis.IngredientCoverage)
        {
            var i = row.Ingredient;
            a.Warn(row.RecipeCount > 0 || i.ComponentType == ComponentType.Essence, "Ingredient", Key(i.Id, i.Name), "Not required by any recipe.");
            a.Warn(row.Source != IngredientSource.None || row.RecipeCount == 0, "Ingredient", Key(i.Id, i.Name), "Recipe ingredient has no eligible drop or transmutation source in tested range.");
        }
        foreach (var row in analysis.DropCoverage)
        {
            a.Warn(row.Count > 0, "Drop coverage", $"{row.Element}/{row.Threat}", "No drop definitions.");
            if (cores.TryGetValue(row.Element, out var id)) a.Warn(row.IngredientIds.Contains(id), "Core coverage", $"{row.Element}/{row.Threat}", "Matching core has no drop row.");
        }
        foreach (var recipe in recipes.OrderBy(r => r.Id))
        {
            var k = Key(recipe.Id, recipe.Name);
            a.Require(runeById.TryGetValue(recipe.RuneId, out var rune), "Recipe", k, "Missing rune definition.");
            a.Require(recipe.Ingredients.Count > 0 && recipe.Ingredients.Select(i => i.IngredientId).Distinct().Count() == recipe.Ingredients.Count, "Recipe", k, "Empty or duplicate requirements.");
            foreach (var ri in recipe.Ingredients)
                a.Require(ri.RecipeId == recipe.Id && ri.Quantity > 0 && ingredientById.ContainsKey(ri.IngredientId), "Recipe", k, $"Invalid requirement #{ri.Id}, ingredient #{ri.IngredientId}.");
            var valid = recipe.Ingredients.Where(ri => ingredientById.ContainsKey(ri.IngredientId)).Select(ri => ingredientById[ri.IngredientId]).ToList();
            if (rune != null)
            {
                if (cores.TryGetValue(rune.Element, out var core)) a.Require(valid.Count(i => i.ComponentType == ComponentType.Core) == 1 && valid.Any(i => i.Id == core), "Recipe", k, "Incorrect elemental core requirement.");
                a.Require(valid.Count(i => i.ComponentType == ComponentType.Essence) == 1 && valid.Any(i => i.ComponentType == ComponentType.Essence && i.EssenceRarity == rune.Rarity), "Recipe", k, "Incorrect essence rarity requirement.");
            }
            var missing = analysis.RecipeCoverage[recipe.Id].MissingSourceIds;
            a.Warn(missing.Count == 0, "Recipe source", k, $"No eligible source for ingredient IDs {string.Join(", ", missing)}.");
        }
    }

    public static void ValidateRooms(SeedDataAudit a, List<Room> rooms, SeedDataIntegrityResults analysis)
    {
        Names(a, "Room", rooms, x => x.Id, x => x.Name);
        var entrances = rooms.Where(r => string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase)).ToList();
        a.Require(entrances.Count == 1, "Room", "Entrance", "Expected exactly one entrance template.");
        var byId = rooms.ToDictionary(r => r.Id);
        foreach (var room in rooms)
        {
            var k = Key(room.Id, room.Name);
            (string Direction, int? Id, Func<Room, int?> Reverse)[] links =
            [ ("North", room.NorthId, r => r.SouthId), ("South", room.SouthId, r => r.NorthId), ("East", room.EastId, r => r.WestId), ("West", room.WestId, r => r.EastId) ];
            foreach (var (direction, id, reverse) in links)
            {
                if (!id.HasValue) continue;
                a.Require(id != room.Id && byId.ContainsKey(id.Value), "Room", k, $"Invalid {direction} target #{id}.");
                if (byId.TryGetValue(id.Value, out var target)) a.Warn(reverse(target) == room.Id, "Configured map", k, $"Nonreciprocal {direction} connection to #{id}.");
            }
        }
        if (analysis.MapCoverage.HasSingleEntrance)
            foreach (var room in rooms.Where(r => !analysis.MapCoverage.ReachableRoomIds.Contains(r.Id)))
                a.Warn(false, "Configured map", Key(room.Id, room.Name), "Not reachable from entrance; may be a procedural-only template.");
    }
}
