using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.DisplayHelpers;

[TestClass]
public class ColorfulToStringHelperTests
{
    #region Item Categories

    [TestMethod]
    public void ItemStatsString_Weapon_IdentifiesCategory()
    {
        var item = new Weapon
        {
            Name = "Test Sword",
            Durability = 20,
            AttackPower = 15
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        StringAssert.Contains(result, "[Weapon]");
        StringAssert.Contains(result, "ATK: 15");
        StringAssert.Contains(result, "DUR: 20");
    }

    [TestMethod]
    public void ItemStatsString_Armor_IdentifiesCategory()
    {
        var item = new Armor
        {
            Name = "Test Armor",
            Durability = 20,
            DefensePower = 10,
            Resistance = 5
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        StringAssert.Contains(result, "[Armor]");
        StringAssert.Contains(result, "DEF: 10");
        StringAssert.Contains(result, "RES: 5");
    }

    [TestMethod]
    public void ItemStatsString_Consumable_IdentifiesCategory()
    {
        var item = new Consumable
        {
            Name = "Test Potion",
            Durability = 1,
            Power = 25
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        StringAssert.Contains(result, "[Consumable]");
        StringAssert.Contains(result, "POW: 25");
    }

    [TestMethod]
    public void ItemStatsString_Valuable_IdentifiesCategory()
    {
        var item = new Valuable
        {
            Name = "Test Treasure",
            Durability = 1
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        StringAssert.Contains(result, "[Valuable]");
    }

    [TestMethod]
    public void ItemStatsString_BaseItem_IdentifiesCategory()
    {
        var item = new Item
        {
            Name = "Test Item",
            Durability = 1
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        StringAssert.Contains(result, "[Item]");
    }

    #endregion

    #region Item Status

    [TestMethod]
    public void ItemStatsString_CursedWeapon_DisplaysCursedStatus()
    {
        var weapon = CreateWeapon();
        weapon.Curse();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "CURSED");
    }

    [TestMethod]
    public void ItemStatsString_CursedArmor_DisplaysCursedStatus()
    {
        var armor = new Armor
        {
            Name = "Test Armor",
            Durability = 20
        };

        armor.Curse();

        var result = ColorfulToStringHelper.ItemStatsString(armor);

        StringAssert.Contains(result, "CURSED");
    }

    [TestMethod]
    public void ItemStatsString_BrokenWeapon_DisplaysBrokenStatus()
    {
        var weapon = CreateWeapon();
        weapon.Durability = 0;

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "BROKEN");
    }

    [TestMethod]
    public void ItemStatsString_BrokenArmor_DisplaysBrokenStatus()
    {
        var armor = new Armor
        {
            Name = "Test Armor",
            Durability = 0
        };

        var result = ColorfulToStringHelper.ItemStatsString(armor);

        StringAssert.Contains(result, "BROKEN");
    }

    [TestMethod]
    public void ItemStatsString_EquippedWeapon_DisplaysEquippedStatus()
    {
        var weapon = CreateWeapon();
        weapon.Equip();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "EQUIPPED");
    }

    [TestMethod]
    public void ItemStatsString_MultipleStatuses_DisplaysAllStatuses()
    {
        var weapon = CreateWeapon();

        weapon.Equip();
        weapon.Curse();
        weapon.Durability = 0;

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "EQUIPPED");
        StringAssert.Contains(result, "CURSED");
        StringAssert.Contains(result, "BROKEN");
    }

    [TestMethod]
    public void ItemStatsString_HealthyWeapon_DoesNotDisplayWarnings()
    {
        var weapon = CreateWeapon();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        Assert.IsFalse(result.Contains("CURSED"));
        Assert.IsFalse(result.Contains("BROKEN"));
        Assert.IsFalse(result.Contains("EQUIPPED"));
    }

    [TestMethod]
    public void ItemStatsString_ZeroDurabilityValuable_DoesNotDisplayBrokenStatus()
    {
        var item = new Valuable
        {
            Name = "Test Treasure",
            Durability = 0
        };

        var result = ColorfulToStringHelper.ItemStatsString(item);

        Assert.IsFalse(result.Contains("BROKEN"));
    }

    [TestMethod]
    public void ItemStatsString_PurifiedWeapon_DoesNotDisplayCursedStatus()
    {
        var weapon = CreateWeapon();

        weapon.Curse();
        weapon.TargetCursed();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        Assert.IsFalse(result.Contains("CURSED"));
    }

    [TestMethod]
    public void ItemStatsString_UnequippedWeapon_DoesNotDisplayEquippedStatus()
    {
        var weapon = CreateWeapon();

        weapon.Equip();
        weapon.Unequip();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        Assert.IsFalse(result.Contains("EQUIPPED"));
    }

    #endregion

    #region Equipped Runes

    [TestMethod]
    public void ItemStatsString_NoEquippedRune_DisplaysNone()
    {
        var weapon = CreateWeapon();

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "Rune: None");
    }

    [TestMethod]
    public void ItemStatsString_EquippedRune_DisplaysRuneInformation()
    {
        var weapon = CreateWeapon();
        weapon.EquipRune(CreateEquippedRune());

        var result = ColorfulToStringHelper.ItemStatsString(weapon);

        StringAssert.Contains(result, "Test Fire Rune");
        StringAssert.Contains(result, "Rare");
        StringAssert.Contains(result, "Fire");
        StringAssert.Contains(result, "Tier 2");
    }

    [TestMethod]
    public void ItemToString_EquippedRune_DisplaysEffectivePower()
    {
        var weapon = CreateWeapon();
        weapon.EquipRune(CreateEquippedRune());

        var result = ColorfulToStringHelper.ItemToString(weapon);

        StringAssert.Contains(result, "Equipped Rune: Test Fire Rune");
        StringAssert.Contains(result, "Rarity: Rare");
        StringAssert.Contains(result, "Element: Fire");
        StringAssert.Contains(result, "Tier: 2");
        StringAssert.Contains(result, "Effective Power: 8");
    }

    [TestMethod]
    public void ItemToString_CursedBrokenWeapon_DisplaysBothWarnings()
    {
        var weapon = CreateWeapon();

        weapon.Curse();
        weapon.Durability = 0;

        var result = ColorfulToStringHelper.ItemToString(weapon);

        StringAssert.Contains(result, "[Weapon]");
        StringAssert.Contains(result, "CURSED");
        StringAssert.Contains(result, "BROKEN");
    }

    [TestMethod]
    public void ItemToString_NoEquippedRune_DisplaysNone()
    {
        var weapon = CreateWeapon();

        var result = ColorfulToStringHelper.ItemToString(weapon);

        StringAssert.Contains(result, "Equipped Rune: None");
    }

    [TestMethod]
    public void RuneToString_InventoryRune_DisplaysEffectivePower()
    {
        var rune = CreateInventoryRune();

        var result = ColorfulToStringHelper.RuneToString(rune, 1);

        StringAssert.Contains(result, "Effective Power: 8");
        StringAssert.Contains(result, "Tier: 2");
        StringAssert.Contains(result, "Rarity: Rare");
        StringAssert.Contains(result, "Element: Fire");
    }

    #endregion

    #region Skill Categories

    [DataTestMethod]
    [DataRow(SkillCategory.Basic)]
    [DataRow(SkillCategory.Support)]
    [DataRow(SkillCategory.Ultimate)]
    public void SkillToString_DisplaysSkillCategory(SkillCategory category)
    {
        var skill = CreateSkill();
        skill.SkillCategory = category;

        var result = ColorfulToStringHelper.SkillToString(skill);

        StringAssert.Contains(result, $"[{category}]");
    }

    [DataTestMethod]
    [DataRow(TargetType.Self, "targets yourself")]
    [DataRow(TargetType.SingleEnemy, "targets a single enemy")]
    [DataRow(TargetType.AllEnemies, "targets all enemies in room")]
    [DataRow(TargetType.SingleAlly, "targets a single ally")]
    [DataRow(TargetType.AllAllies, "targets all allies")]
    public void SkillToString_DisplaysTargetType(TargetType targetType, string expected)
    {
        var skill = CreateSkill();
        skill.TargetType = targetType;

        var result = ColorfulToStringHelper.SkillToString(skill);

        StringAssert.Contains(result, expected);
    }

    #endregion

    #region Skill Availability

    [TestMethod]
    public void SkillStatsString_ReadySkill_DisplaysReadyStatus()
    {
        var player = CreatePlayer(20);
        var skill = CreateSkill();

        var result = ColorfulToStringHelper.SkillStatsString(player, skill);

        StringAssert.Contains(result, "[Basic]");
        StringAssert.Contains(result, "[READY]");
        Assert.IsFalse(result.Contains("UNAVAILABLE"));
    }

    [TestMethod]
    public void SkillStatsString_InsufficientResources_DisplaysDeficit()
    {
        var player = CreatePlayer(2);
        var skill = CreateSkill();

        var result = ColorfulToStringHelper.SkillStatsString(player, skill);

        StringAssert.Contains(result, "UNAVAILABLE");
        StringAssert.Contains(result, "Insufficient Mana");
        StringAssert.Contains(result, "3 needed");
    }

    [TestMethod]
    public void SkillStatsString_OnCooldown_DisplaysRemainingTurns()
    {
        var player = CreatePlayer(20);
        var skill = CreateSkill();

        skill.Cooldown = 4;
        skill.ElapsedTime = 2;

        var result = ColorfulToStringHelper.SkillStatsString(player, skill);

        StringAssert.Contains(result, "UNAVAILABLE");
        StringAssert.Contains(result, "Cooldown: 2 turns remaining");
    }

    [TestMethod]
    public void SkillStatsString_OneTurnRemaining_UsesSingular()
    {
        var player = CreatePlayer(20);
        var skill = CreateSkill();

        skill.Cooldown = 2;
        skill.ElapsedTime = 1;

        var result = ColorfulToStringHelper.SkillStatsString(player, skill);

        StringAssert.Contains(result, "Cooldown: 1 turn remaining");
    }

    [TestMethod]
    public void SkillStatsString_ResourcesAndCooldown_DisplaysBothReasons()
    {
        var player = CreatePlayer(2);
        var skill = CreateSkill();

        skill.Cooldown = 4;
        skill.ElapsedTime = 2;

        var result = ColorfulToStringHelper.SkillStatsString(player, skill);

        StringAssert.Contains(result, "Insufficient Mana");
        StringAssert.Contains(result, "3 needed");
        StringAssert.Contains(result, "Cooldown: 2 turns remaining");
    }

    [TestMethod]
    public void WaitingStats_ReadySkill_ReturnsEmptyString()
    {
        var player = CreatePlayer(20);
        var skill = CreateSkill();

        var result = ColorfulToStringHelper.WaitingStats(player, skill);

        Assert.AreEqual(string.Empty, result);
    }

    [TestMethod]
    public void WaitingStats_ExactResourceCostAndCooldown_ReturnsEmptyString()
    {
        var player = CreatePlayer(5);
        var skill = CreateSkill();

        skill.ElapsedTime = skill.Cooldown;

        var result = ColorfulToStringHelper.WaitingStats(player, skill);

        Assert.AreEqual(string.Empty, result);
    }

    #endregion

    #region Recipe Availability

    [TestMethod]
    public void RecipeToString_SufficientIngredients_DisplaysCraftable()
    {
        var recipe = CreateRecipe();
        var ingredients = CreateIngredients(recipe, 5);

        var result = ColorfulToStringHelper.RecipeToString(recipe, ingredients);

        StringAssert.Contains(result, "Status: CRAFTABLE");
        StringAssert.Contains(result, "Available: 5");
        StringAssert.Contains(result, "Ready");
    }

    [TestMethod]
    public void RecipeToString_ExactIngredientQuantity_DisplaysCraftable()
    {
        var recipe = CreateRecipe();
        var ingredients = CreateIngredients(recipe, 3);

        var result = ColorfulToStringHelper.RecipeToString(recipe, ingredients);

        StringAssert.Contains(result, "Status: CRAFTABLE");
        Assert.IsFalse(result.Contains("Missing"));
    }

    [TestMethod]
    public void RecipeToString_InsufficientIngredients_DisplaysMissingQuantity()
    {
        var recipe = CreateRecipe();
        var ingredients = CreateIngredients(recipe, 1);

        var result = ColorfulToStringHelper.RecipeToString(recipe, ingredients);

        StringAssert.Contains(result, "Status: UNAVAILABLE");
        StringAssert.Contains(result, "Available: 1");
        StringAssert.Contains(result, "Missing (2)");
    }

    [TestMethod]
    public void RecipeToString_NoInventoryIngredients_DisplaysUnavailable()
    {
        var recipe = CreateRecipe();

        var result = ColorfulToStringHelper.RecipeToString(recipe, []);

        StringAssert.Contains(result, "Status: UNAVAILABLE");
        StringAssert.Contains(result, "Available: 0");
        StringAssert.Contains(result, "Missing (3)");
    }

    [TestMethod]
    public void RecipeToString_NoRequiredIngredients_DisplaysUnavailable()
    {
        var recipe = CreateRecipe();
        recipe.Ingredients.Clear();

        var result = ColorfulToStringHelper.RecipeToString(recipe, []);

        StringAssert.Contains(result, "Status: UNAVAILABLE");
        StringAssert.Contains(result, "No ingredients configured");
    }

    [TestMethod]
    public void RecipeToString_DisplaysRuneCategoryRarityAndElement()
    {
        var recipe = CreateRecipe();

        var result = ColorfulToStringHelper.RecipeToString(recipe, []);

        StringAssert.Contains(result, "Test Fire Rune (Weapon)");
        StringAssert.Contains(result, "Rarity: Rare");
        StringAssert.Contains(result, "Element: Fire");
    }

    #endregion

    #region Helpers

    private static Weapon CreateWeapon()
    {
        return new Weapon
        {
            Name = "Test Sword",
            Description = "A test weapon.",
            Durability = 20,
            AttackPower = 15
        };
    }

    private static InventoryRune CreateInventoryRune()
    {
        return new InventoryRune
        {
            RuneId = 1,
            Tier = 2,
            Quantity = 1,
            Rune = new WeaponRune
            {
                Id = 1,
                Name = "Test Fire Rune",
                RuneType = "WeaponRune",
                Rarity = RarityLevel.Rare,
                Element = ElementType.Fire,
                Power = 4
            }
        };
    }

    private static EquippedRune CreateEquippedRune()
    {
        return new EquippedRune
        {
            RuneId = 1,
            Tier = 2,
            InventoryRune = CreateInventoryRune()
        };
    }

    private static Player CreatePlayer(int resource)
    {
        return new Player
        {
            Archetype = new Archetype(resource)
            {
                Name = "Test Archetype",
                ResourceName = "Mana"
            }
        };
    }

    private static Skill CreateSkill()
    {
        return new MartialSkill
        {
            Name = "Test Skill",
            Description = "A test skill.",
            SkillCategory = SkillCategory.Basic,
            TargetType = TargetType.SingleEnemy,
            RequiredLevel = 1,
            Power = 100,
            Cost = 5,
            Cooldown = 2,
            ElapsedTime = 2
        };
    }

    private static Recipe CreateRecipe()
    {
        var ingredient = new Ingredient
        {
            Id = 1,
            Name = "Test Essence"
        };

        return new Recipe
        {
            Id = 1,
            Name = "Test Recipe",
            RuneId = 1,
            Rune = CreateInventoryRune().Rune,
            Ingredients =
            [
                new RecipeIngredient
                {
                    IngredientId = ingredient.Id,
                    Ingredient = ingredient,
                    Quantity = 3
                }
            ]
        };
    }

    private static List<InventoryIngredient> CreateIngredients(Recipe recipe, int quantity)
    {
        var ingredient = recipe.Ingredients[0].Ingredient;

        return
        [
            new InventoryIngredient
            {
                IngredientId = ingredient.Id,
                Ingredient = ingredient,
                Quantity = quantity
            }
        ];
    }

    #endregion
}