using System.Globalization;
using System.Text;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Rune = ConsoleGameEntities.Models.Runes.Rune;

namespace ConsoleGame.Helpers.DisplayHelpers;

public static class ColorfulToStringHelper
{
    public static ConsoleColor GetItemColor(Item item) => item switch
    {
        Weapon => ConsoleColor.Red,
        Armor => ConsoleColor.Green,
        Consumable => ConsoleColor.Blue,
        Valuable => ConsoleColor.Yellow,
        _ => ConsoleColor.White
    };

    public static ConsoleColor GetSkillColor(Skill skill) => skill.SkillCategory switch
    {
        SkillCategory.Basic => ConsoleColor.Red,
        SkillCategory.Support => ConsoleColor.Blue,
        SkillCategory.Ultimate => ConsoleColor.Green,
        _ => ConsoleColor.White
    };

    public static ConsoleColor GetArchetypeColor(Archetype archetype) => archetype.ArchetypeType switch
    {
        ArchetypeType.Martial => ConsoleColor.Red,
        ArchetypeType.Magical => ConsoleColor.Blue,
        ArchetypeType.Hybrid => ConsoleColor.Magenta,
        _ => ConsoleColor.White
    };

    public static ConsoleColor GetMonsterColor(Monster monster) => monster.ThreatLevel switch
    {
        ThreatLevel.Low => ConsoleColor.Gray,
        ThreatLevel.Medium => ConsoleColor.Green,
        ThreatLevel.High => ConsoleColor.Blue,
        ThreatLevel.Elite => ConsoleColor.Yellow,
        ThreatLevel.Boss => ConsoleColor.Red,
        _ => ConsoleColor.White
    };

    public static string ItemStatsString(Item item, decimal? value = null)
    {
        var category = GetItemCategory(item);
        var status = GetItemStatus(item);
        var price = value.HasValue ? $" - {value.Value:0.00}" : "";

        return $"{item.Name}{GetArmorType(item)} [{category}]{status}{price} " +
               $"[DUR: {item.Durability}{GetItemStats(item)}{GetEquippedRuneSummary(item)}]";
    }

    public static string ArchetypeToString(Archetype archetype)
    {
        return $"{archetype.Name} ({archetype.ArchetypeType}) " +
               $"[Health: {archetype.HealthBase}, Attack: {archetype.AttackBonus}, Magic: {archetype.MagicBonus}, " +
               $"Defense: {archetype.DefenseBonus}, Resistance: {archetype.ResistanceBonus}, Speed: {archetype.Speed}, " +
               $"{archetype.ResourceName}: {archetype.MaxResource}, Recovery: {archetype.RecoveryRate}]";
    }

    public static string ArchetypeDefinitionToString(Archetype archetype)
    {
        var sb = new StringBuilder();

        sb.Append($"{archetype.Name} [{archetype.ArchetypeType}] [{(archetype.IsCore ? "Core" : "Custom")}]");
        sb.Append($"\n\t{archetype.Description}");
        sb.Append($"\n\tID: {archetype.Id}");

        sb.Append(CultureInfo.InvariantCulture, $"\n\tHealth: {archetype.HealthBase}, Attack: {archetype.AttackBonus}, Magic: {archetype.MagicBonus}");
        sb.Append(CultureInfo.InvariantCulture, $"\n\tDefense: {archetype.DefenseBonus}, Resistance: {archetype.ResistanceBonus}, Speed: {archetype.Speed}");

        sb.Append($"\n\tResource: {archetype.ResourceName}, Capacity: {archetype.MaxResource}, Recovery: {archetype.RecoveryRate}");
        sb.Append(CultureInfo.InvariantCulture, $"\n\tRecovery Growth: {archetype.RecoveryGrowth}");

        sb.Append("\n\tGrowth Multipliers:");
        sb.Append(CultureInfo.InvariantCulture, $"\n\t  Attack: {archetype.AttackMultiplier}, Magic: {archetype.MagicMultiplier}, Defense: {archetype.DefenseMultiplier}");
        sb.Append(CultureInfo.InvariantCulture, $"\n\t  Resistance: {archetype.ResistanceMultiplier}, Speed: {archetype.SpeedMultiplier}, Resource: {archetype.ResourceMultiplier}");

        sb.Append(GetAssignedSkillsSummary(archetype.Skills));

        return sb.ToString();
    }

    public static string SkillToString(Skill skill)
    {
        var sb = new StringBuilder();

        sb.Append($"{skill.Name} [{skill.SkillCategory}] [{(skill.IsCore ? "Core" : "Custom")}]");
        sb.Append($"\n\t{skill.Description}");
        sb.Append($"\n\tType: {skill.SkillType}");
        sb.Append($"\n\tLevel: {skill.RequiredLevel}, Power: {skill.Power}%, Cost: {skill.Cost}, Cooldown: {skill.Cooldown}");
        sb.Append($"\n\tTarget: {skill.TargetType}");

        switch (skill)
        {
            case DamageSkill damage:
                sb.Append($"\n\tDamage Type: {damage.DamageType}");
                break;

            case SupportSkill support:
                sb.Append($"\n\tEffect: {support.SupportEffect}, Stat: {support.StatAffected}");
                sb.Append($"\n\tDuration: {(support.Duration == 0 ? "Instant" : $"{support.Duration} turns")}");
                break;
        }

        sb.Append($"\n\tMinimum Threat: {skill.MinimumThreatLevel?.ToString() ?? "None"}");
        sb.Append($"\n\tAssignment: {GetSkillAssignment(skill)}");

        return sb.ToString();
    }

    private static string GetSkillAssignment(Skill skill)
    {
        var hasArchetype = skill.ArchetypeId.HasValue || skill.Archetype != null;
        var hasMonster = skill.MonsterId.HasValue || skill.Monster != null;

        switch (hasArchetype)
        {
            case true when hasMonster:
                return "Invalid ownership: multiple owners";
            case true when skill.Archetype != null:
            {
                if (skill.ArchetypeId.HasValue && skill.ArchetypeId.Value != skill.Archetype.Id)
                    return "Invalid ownership: inconsistent archetype ID";

                return $"Archetype - {skill.Archetype.Name} (ID: {skill.Archetype.Id})";
            }
            case true:
                return $"Archetype (ID: {skill.ArchetypeId})";
        }

        if (!hasMonster)
        {
            return "Unassigned";
        }

        if (skill.Monster != null)
        {
            if (skill.MonsterId.HasValue && skill.MonsterId.Value != skill.Monster.Id)
                return "Invalid ownership: inconsistent monster ID";

            return $"Monster - {skill.Monster.Name} (ID: {skill.Monster.Id})";
        }

        return $"Monster (ID: {skill.MonsterId})";
    }

    public static string SkillStatsString(Player player, Skill skill)
    {
        var waitingStats = WaitingStats(player, skill);
        var availability = string.IsNullOrEmpty(waitingStats)
            ? " [READY]"
            : $" [UNAVAILABLE: {waitingStats}]";

        var effect = skill switch
        {
            DamageSkill damage => $", Damage: {damage.DamageType}",
            SupportSkill support => GetSupportStat(support),
            _ => ""
        };

        return $"{skill.Name} [{skill.SkillCategory}] " +
               $"[Power: {skill.Power}%, Cost: {skill.Cost}, Cooldown: {skill.Cooldown}, " +
               $"{GetTargets(skill)}{effect}]{availability}";
    }

    public static string MonsterToString(Monster monster)
    {
        return
            $"{monster.Name} - {monster.Description}\n\t[threat level: {monster.ThreatLevel}, damage type: {monster.DamageType}, level: {monster.Level}, mythos: {monster.Mythos}, family: {monster.CreatureFamily}]";
    }

    public static string MonsterDefinitionToString(Monster monster)
    {
        var sb = new StringBuilder();

        sb.Append($"{monster.Name} [{monster.ThreatLevel}] [{(monster.IsCore ? "Core" : "Custom")}]");
        sb.Append($"\n\t{monster.Description}");
        sb.Append($"\n\tID: {monster.Id}, Type: {monster.MonsterType}");

        sb.Append($"\n\tRequired Level: {monster.Level}, Damage Type: {monster.DamageType}");
        sb.Append($"\n\tMythos: {monster.Mythos}, Creature Family: {monster.CreatureFamily}");

        sb.Append(GetAssignedSkillsSummary(monster.Skills));

        return sb.ToString();
    }

    public static string RoomToString(Room room)
    {
        var sb = new StringBuilder();
        sb.Append($"{room.Name} - {room.Description}");

        var directions = new List<string>();

        if (room.North != null)
            directions.Add($"North: {room.North.Name}");
        if (room.South != null)
            directions.Add($"South: {room.South.Name}");
        if (room.East != null)
            directions.Add($"East: {room.East.Name}");
        if (room.West != null)
            directions.Add($"West: {room.West.Name}");

        sb.Append($"\n\t{string.Join(", ", directions)}");

        return sb.ToString();
    }

    public static string PlayerToString(Player player)
    {
        var sb = new StringBuilder();

        sb.Append($"{player.Name} [Level {player.Level} {player.Archetype.Name}] (ID: {player.Id})");

        sb.Append(CultureInfo.InvariantCulture,
            $"\n\t[Health: {player.MaxHealth}, Gold: {player.Inventory.Gold:0.00}, " +
            $"Carrying Weight: {player.Inventory.GetCarryingWeight():0.00}/{player.Inventory.Capacity:0.00}]");

        return sb.ToString();
    }

    public static string ItemToString(Item item)
    {
        var sb = new StringBuilder();

        sb.Append($"[{item.Name}] [{GetItemCategory(item)}]{GetItemStatus(item)} : {item.Description}");
        sb.Append(CultureInfo.InvariantCulture, $"\n\tLVL: {item.RequiredLevel}, VAL: {item.Value}, DUR: {item.Durability}, WGHT: {item.Weight}");

        switch (item)
        {
            case Weapon weapon:
                sb.Append($"\n\tATK: {weapon.AttackPower}, DMG: {weapon.DamageType}");
                break;

            case Armor armor:
                sb.Append($"\n\tTYPE: {armor.ArmorType}, DEF: {armor.DefensePower}, RES: {armor.Resistance}");
                break;

            case Consumable consumable:
                sb.Append($"\n\tPWR: {consumable.Power}, TYPE: {consumable.ConsumableType}");
                break;
        }

        if (item is IEquippable equippable)
        {
            if (equippable.EquippedRune is { } equippedRune)
            {
                var rune = equippedRune.InventoryRune.Rune;

                sb.Append($"\n\tEquipped Rune: {rune.Name}");
                sb.Append($"\n\tRarity: {rune.Rarity}, Element: {rune.Element}, Tier: {equippedRune.Tier}");
                sb.Append($"\n\tEffective Power: {equippedRune.GetElementalPower()}");
            }
            else
            {
                sb.Append("\n\tEquipped Rune: None");
            }
        }

        if (item.Inventory?.Player != null)
            sb.Append($"\n\tHeld By: {item.Inventory.Player.Name}");

        return sb.ToString();
    }

    private static string GetItemStats(Item item)
    {
        return item switch
        {
            Weapon weapon => $" | ATK: {weapon.AttackPower} | DMG: {weapon.DamageType}",
            Armor armor => $" | DEF: {armor.DefensePower} | RES: {armor.Resistance}",
            Consumable consumable => $" | POW: {consumable.Power} | AFF: {consumable.ConsumableType}",
            _ => ""
        };
    }

    private static string GetArmorType(Item item)
    {
        return item switch
        {
            Armor armor => $" ({armor.ArmorType})",
            _ => ""
        };
    }

    private static string GetTargets(Skill skill) => skill.TargetType switch
    {
        TargetType.Self => "Target: Self",
        TargetType.SingleEnemy => "Target: Single Enemy",
        TargetType.AllEnemies => "Target: All Enemies",
        TargetType.SingleAlly => "Target: Single Ally",
        TargetType.AllAllies => "Target: All Allies",
        _ => $"Invalid Target: {skill.TargetType}"
    };

    private static string GetSupportStat(SupportSkill skill)
    {
        if (skill is { StatAffected: StatType.Health, SupportEffect: SupportEffectType.Boost })
            return ", Restores Health";

        var duration = skill.Duration == 1 ? "1 turn" : $"{skill.Duration} turns";

        return $", {skill.SupportEffect} {skill.StatAffected}, Duration: {duration}";
    }

    private static string SkillResourceNeeded(Player player, Skill skill)
    {
        var deficit = skill.Cost - player.Archetype.CurrentResource;

        return deficit > 0
            ? $"Insufficient {player.Archetype.ResourceName} ({deficit} needed)"
            : "";
    }

    private static string SkillTurnsNeeded(Skill skill)
    {
        var turns = Math.Max(0, skill.Cooldown - skill.ElapsedTime);

        if (turns == 0)
            return "";

        return turns == 1
            ? "Cooldown: 1 turn remaining"
            : $"Cooldown: {turns} turns remaining";
    }

    public static string WaitingStats(Player player, Skill skill)
    {
        var parts = new List<string>();

        if (player.Level < skill.RequiredLevel)
            parts.Add($"Requires Level {skill.RequiredLevel}");

        if (!Enum.IsDefined(skill.TargetType))
            parts.Add("Invalid Target");
        else if (!SkillDefinitionRules.CanBePlayerSkill(skill))
            parts.Add("Monster-only Skill");

        var resourceNeeded = SkillResourceNeeded(player, skill);

        if (!string.IsNullOrWhiteSpace(resourceNeeded))
            parts.Add(resourceNeeded);

        var turnsNeeded = SkillTurnsNeeded(skill);

        if (!string.IsNullOrWhiteSpace(turnsNeeded))
            parts.Add(turnsNeeded);

        return string.Join(" | ", parts);
    }

    public static ConsoleColor GetRarityColor(RarityLevel rarity)
    {
        return rarity switch
        {
            RarityLevel.Common => ConsoleColor.Gray,
            RarityLevel.Uncommon => ConsoleColor.Green,
            RarityLevel.Rare => ConsoleColor.Blue,
            RarityLevel.Epic => ConsoleColor.Magenta,
            RarityLevel.Legendary => ConsoleColor.Yellow,
            RarityLevel.Mythic => ConsoleColor.Red,
            _ => ConsoleColor.White
        };
    }

    public static string RuneToString(InventoryRune ir, int availableQty = 0)
    {
        return RuneToString(ir.Rune, ir.Tier, RuneEffectivePower(ir.Rune, ir.Tier), availableQty);
    }

    public static string RuneToString(EquippedRune equippedRune)
    {
        var rune = equippedRune.InventoryRune.Rune;
        return RuneToString(rune, equippedRune.Tier, equippedRune.GetElementalPower(),
            powerLabel: "Effective Power");
    }

    public static string RuneTableRow(InventoryRune ir)
    {
        return FormatRuneTableRow(
            ir.Rune.Name,
            ir.Rune.Rarity.ToString(),
            ir.Tier.ToString(),
            RuneTypeString(ir.Rune),
            ir.Rune.Element.ToString(),
            RuneEffectivePower(ir.Rune, ir.Tier).ToString(),
            ir.GetNumberOfUnequippedCopies().ToString());
    }

    public static string RuneTableHeader()
    {
        return FormatRuneTableRow("Rune Name", "Rarity", "Tier", "Type", "Element", "Eff. Power", "Available");
    }

    private static string FormatRuneTableRow(string name, string rarity, string tier, string type, string element, string power, string quantity)
    {
        return $"{name,-24} | {rarity,-10} | {tier,4} | {type,-6} | {element,-9} | {power,10} | {quantity,9}";
    }

    private static int RuneEffectivePower(Rune rune, int tier) => rune.Use(tier);

    public static string RuneTypeString(Rune rune) => rune switch
    {
        WeaponRune => "Weapon",
        ArmorRune => "Armor",
        _ => rune.RuneType.Split("Rune")[0]
    };

    private static string RuneToString(Rune rune, int tier, int power, int availableQty = 0, string powerLabel = "Effective Power")
    {
        var quantity = availableQty > 0 ? $" | Available: {availableQty}" : "";

        return $"[{rune.Name}] - {RuneTypeString(rune)}{quantity}\n" +
               $"\tRarity: {rune.Rarity} | Element: {rune.Element} | Tier: {tier} | {powerLabel}: {power}";
    }

    public static string RecipeToString(Recipe recipe, List<InventoryIngredient> availableIngredients)
    {
        var sb = new StringBuilder();

        var ingredientQuantities = availableIngredients
            .ToDictionary(i => i.IngredientId, i => i.Quantity);

        bool isCraftable = recipe.Ingredients.Count > 0 &&
                           recipe.Ingredients.All(ri =>
                               ingredientQuantities.TryGetValue(ri.IngredientId, out int quantity) &&
                               quantity >= ri.Quantity);

        sb.AppendLine($"[{recipe.Rune.Name} ({RuneTypeString(recipe.Rune)})]");
        sb.AppendLine($"Rarity: {recipe.Rune.Rarity} | Element: {recipe.Rune.Element}");
        sb.AppendLine($"Status: {(isCraftable ? "CRAFTABLE" : "UNAVAILABLE")}");
        sb.AppendLine("Ingredients:");

        if (recipe.Ingredients.Count == 0)
        {
            sb.AppendLine("\tNo ingredients configured.");
            return sb.ToString();
        }

        foreach (var recipeIngredient in recipe.Ingredients)
        {
            var required = recipeIngredient.Quantity;

            var hasIngredient = ingredientQuantities.TryGetValue(
                recipeIngredient.IngredientId, out var available);

            var missing = Math.Max(0, required - available);

            var status = hasIngredient && missing == 0
                ? "Ready"
                : $"Missing ({missing})";

            sb.AppendLine($"\t{recipeIngredient.Ingredient.Name} x{required} | Available: {available} | {status}");
        }

        return sb.ToString();
    }

    private static string GetItemCategory(Item item)
    {
        return item switch
        {
            Weapon => "Weapon",
            Armor => "Armor",
            Consumable => "Consumable",
            Valuable => "Valuable",
            _ => "Item"
        };
    }

    private static string GetItemStatus(Item item)
    {
        var statuses = new List<string>();

        if (item is IEquippable equippable && equippable.IsEquipped())
            statuses.Add("EQUIPPED");

        if (item is ICursable cursable && cursable.IsCursed())
            statuses.Add("CURSED");

        if (item is not Valuable && item.Durability <= 0)
            statuses.Add("BROKEN");

        return statuses.Count == 0
            ? ""
            : $" [{string.Join(" | ", statuses)}]";
    }

    private static string GetEquippedRuneSummary(Item item)
    {
        if (item is not IEquippable equippable)
            return "";

        if (equippable.EquippedRune is not { } equippedRune)
            return " | Rune: None";

        var rune = equippedRune.InventoryRune.Rune;

        return $" | Rune: {rune.Name} ({rune.Rarity}, {rune.Element}, Tier {equippedRune.Tier})";
    }

    private static string GetAssignedSkillsSummary(IEnumerable<Skill> skills)
    {
        var orderedSkills = skills
            .OrderBy(s => s.RequiredLevel)
            .ThenBy(s => s.SkillCategory)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id)
            .ToList();

        if (orderedSkills.Count == 0)
            return "\n\tAssigned Skills: None";

        var sb = new StringBuilder();

        sb.Append($"\n\tAssigned Skills ({orderedSkills.Count}):");

        foreach (var skill in orderedSkills)
        {
            sb.Append($"\n\t  - {skill.Name} [Level {skill.RequiredLevel} | {skill.SkillCategory} | {skill.SkillType}]");
        }

        return sb.ToString();
    }
}