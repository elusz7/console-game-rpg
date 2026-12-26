using System.Text;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities.Inventories;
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
        _ => ConsoleColor.Yellow
    };

    public static ConsoleColor GetSkillColor(Skill skill) => skill.SkillCategory switch
    {
        SkillCategory.Basic => ConsoleColor.Red,
        SkillCategory.Support => ConsoleColor.Blue,
        SkillCategory.Ultimate => ConsoleColor.Green,
        _ => ConsoleColor.Yellow
    };

    public static ConsoleColor GetArchetypeColor(Archetype archetype) => archetype.ArchetypeType switch
    {
        ArchetypeType.Martial => ConsoleColor.Red,
        ArchetypeType.Magical => ConsoleColor.Blue,
        ArchetypeType.Hybrid => ConsoleColor.Magenta,
        _ => ConsoleColor.White
    };

    public static ConsoleColor GetMonsterColor(Monster monster)
    {
        return monster.ThreatLevel switch
        {
            ThreatLevel.Low => ConsoleColor.Gray,
            ThreatLevel.Medium => ConsoleColor.Green,
            ThreatLevel.High => ConsoleColor.Blue,
            ThreatLevel.Elite => ConsoleColor.Yellow,
            _ => ConsoleColor.Red
        };
    }

    public static string ItemStatsString(Item item, decimal? value = null)
    {
        var category = GetItemCategory(item);
        var status = GetItemStatus(item);
        var price = value.HasValue ? $" - {value.Value:0.00}" : "";

        return $"{item.Name}{GetArmorType(item)} [{category}]{status}{price} " +
               $"[DUR: {item.Durability}{GetItemStats(item)}{GetEquippedRuneSummary(item)}]";
    }

    public static string SkillStatsString(Player player, Skill skill)
    {
        var waitingStats = WaitingStats(player, skill);
        var availability = string.IsNullOrEmpty(waitingStats)
            ? " [READY]"
            : $" [UNAVAILABLE: {waitingStats}]";

        return $"{skill.Name} [{skill.SkillCategory}] " +
               $"[power: {skill.Power}, cost: {skill.Cost}, cooldown: {skill.Cooldown}, " +
               $"{GetTargets(skill)}{GetSupportStat(skill)}]{availability}";
    }

    public static string ArchetypeToString(Archetype archetype)
    {
        return $"{archetype.Name} ({archetype.ArchetypeType}) " +
               $"[Health: {archetype.HealthBase}, Attack: {archetype.AttackBonus}, Magic: {archetype.MagicBonus}, " +
               $"Defense: {archetype.DefenseBonus}, Resistance: {archetype.ResistanceBonus}, Speed: {archetype.Speed}, " +
               $"{archetype.ResourceName}: {archetype.MaxResource}, Recovery: {archetype.RecoveryRate}]";
    }

    public static string SkillToString(Skill skill)
    {
        return $"{skill.Name} [{skill.SkillCategory}] - {skill.Description}\n\t" +
               $"[level: {skill.RequiredLevel}, power: {skill.Power}, cost: {skill.Cost}, " +
               $"cooldown: {skill.Cooldown}, {GetTargets(skill)}{GetSupportStat(skill)}]";
    }

    public static string MonsterToString(Monster monster)
    {
        return
            $"{monster.Name} - {monster.Description}\n\t[threat level: {monster.ThreatLevel}, damage type: {monster.DamageType}, level: {monster.Level}, mythos: {monster.Mythos}, family: {monster.CreatureFamily}]";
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
        sb.Append($"{player.Name} [Level {player.Level} {player.Archetype.Name}]");
        sb.Append(
            $"\n\t[Health: {player.MaxHealth}, Gold: {player.Inventory.Gold}, Carrying Weight: {player.Inventory.GetCarryingWeight()}/{player.Inventory.Capacity}]");

        return sb.ToString();
    }

    public static string ItemToString(Item item)
    {
        var sb = new StringBuilder();

        sb.Append($"[{item.Name}] [{GetItemCategory(item)}]{GetItemStatus(item)} : {item.Description}");
        sb.Append($"\n\tLVL: {item.RequiredLevel}, VAL: {item.Value}, DUR: {item.Durability}, WGHT: {item.Weight}");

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

    public static string GetItemStats(Item item)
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

    private static string GetTargets(Skill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => "targets yourself",
            TargetType.SingleEnemy => "targets a single enemy",
            TargetType.AllEnemies => "targets all enemies in room",
            TargetType.SingleAlly => "targets a single ally",
            TargetType.AllAllies => "targets all allies",
            _ => throw new InvalidTargetException("Invalid target option on skill")
        };
    }

    private static string GetSupportStat(Skill skill)
    {
        if (skill is SupportSkill supportSkill)
        {
            return $", Affects {supportSkill.StatAffected}";
        }

        return "";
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
        return RuneToString(ir.Rune, ir.Tier, RuneEffectivePower(ir.Rune, ir.Tier),
            availableQty, "Effective Power");
    }

    public static string RuneToString(EquippedRune equippedRune)
    {
        var rune = equippedRune.InventoryRune.Rune;
        return RuneToString(rune, equippedRune.Tier, equippedRune.GetElementalPower(),
            powerLabel: "Effective Power");
    }

    public static string RuneTableRow(InventoryRune ir)
    {
        var availableQty = ir.GetNumberOfUnequippedCopies();
        return $"{ir.Rune.Name,-24} | {ir.Rune.Rarity,-10} | {ir.Tier,4} | {RuneTypeString(ir.Rune),-6} | {ir.Rune.Element,-9} | {RuneEffectivePower(ir.Rune, ir.Tier),15} | {availableQty,18}";
    }

    public static int RuneEffectivePower(Rune rune, int tier) => rune.Use(tier);

    public static string RuneTypeString(Rune rune) => rune switch
    {
        WeaponRune => "Weapon",
        ArmorRune => "Armor",
        _ => rune.RuneType.Split("Rune")[0]
    };

    private static string RuneToString(Rune rune, int tier, int power, int availableQty = 0,
        string powerLabel = "Effective Power")
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[{rune.Name}] - {RuneTypeString(rune)}");
        if (availableQty > 0)
            sb.AppendLine($"({availableQty})");
        sb.AppendLine($"\tRarity: {rune.Rarity} | Element: {rune.Element} | Tier: {tier} | {powerLabel}: {power}");
        return sb.ToString();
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
    
    
}