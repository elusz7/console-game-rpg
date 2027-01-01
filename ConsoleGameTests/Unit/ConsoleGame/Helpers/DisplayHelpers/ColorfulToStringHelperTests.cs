using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.AllEnemies)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void SkillToString_DisplaysTargetType(TargetType targetType)
    {
        var skill = CreateSkill();
        skill.TargetType = targetType;

        var result = ColorfulToStringHelper.SkillToString(skill);

        StringAssert.Contains(result, $"Target: {targetType}");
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

    private static Archetype CreateDisplayArchetype()
    {
        return new Archetype(30, 5)
        {
            Id = 10,
            Name = "Test Warrior",
            Description = "A test archetype.",
            IsCore = true,
            ArchetypeType = ArchetypeType.Martial,
            HealthBase = 20,
            AttackBonus = 10m,
            MagicBonus = 4m,
            DefenseBonus = 8m,
            ResistanceBonus = 6m,
            Speed = 3m,
            ResourceName = "Stamina",
            RecoveryGrowth = 2m,
            AttackMultiplier = 2m,
            MagicMultiplier = 1m,
            DefenseMultiplier = 3m,
            ResistanceMultiplier = 4m,
            SpeedMultiplier = 5m,
            ResourceMultiplier = 6m
        };
    }

    private static Monster CreateDisplayMonster()
    {
        return new Monster
        {
            Id = 15,
            Name = "Test Goblin",
            Description = "A test monster.",
            MonsterType = nameof(Monster),
            IsCore = false,
            Level = 5,
            ThreatLevel = ThreatLevel.High,
            DamageType = DamageType.Martial,
            Mythos = MythosType.Primordial,
            CreatureFamily = CreatureFamily.Humanoid
        };
    }

    private static Skill CreateDisplaySkill(string name, int id, int requiredLevel)
    {
        var skill = CreateSkill();

        skill.Id = id;
        skill.Name = name;
        skill.RequiredLevel = requiredLevel;

        return skill;
    }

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

    private static Player CreatePlayer(int resource, int level = 1)
    {
        return new Player
        {
            Name = "Test Player",
            Level = level,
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
            SkillType = nameof(MartialSkill),
            SkillCategory = SkillCategory.Basic,
            DamageType = DamageType.Martial,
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

    #region Color Mapping

[DataTestMethod]
[DataRow("Weapon", ConsoleColor.Red)]
[DataRow("Armor", ConsoleColor.Green)]
[DataRow("Consumable", ConsoleColor.Blue)]
[DataRow("Valuable", ConsoleColor.Yellow)]
[DataRow("Item", ConsoleColor.White)]
public void GetItemColor_ReturnsExpectedColor(string itemType, ConsoleColor expected)
{
    Item item = itemType switch
    {
        "Weapon" => new Weapon(),
        "Armor" => new Armor(),
        "Consumable" => new Consumable(),
        "Valuable" => new Valuable(),
        _ => new Item()
    };

    var result = ColorfulToStringHelper.GetItemColor(item);

    Assert.AreEqual(expected, result);
}

[DataTestMethod]
[DataRow(SkillCategory.Basic, ConsoleColor.Red)]
[DataRow(SkillCategory.Support, ConsoleColor.Blue)]
[DataRow(SkillCategory.Ultimate, ConsoleColor.Green)]
[DataRow((SkillCategory)999, ConsoleColor.White)]
public void GetSkillColor_ReturnsExpectedColor(SkillCategory category, ConsoleColor expected)
{
    var skill = CreateSkill();
    skill.SkillCategory = category;

    var result = ColorfulToStringHelper.GetSkillColor(skill);

    Assert.AreEqual(expected, result);
}

[TestMethod]
public void GetSkillColor_BossSkill_UsesUltimateCategoryColor()
{
    var skill = new BossSkill
    {
        SkillCategory = SkillCategory.Ultimate
    };

    var result = ColorfulToStringHelper.GetSkillColor(skill);

    Assert.AreEqual(ConsoleColor.Green, result);
}

[DataTestMethod]
[DataRow(ArchetypeType.Martial, ConsoleColor.Red)]
[DataRow(ArchetypeType.Magical, ConsoleColor.Blue)]
[DataRow(ArchetypeType.Hybrid, ConsoleColor.Magenta)]
[DataRow((ArchetypeType)999, ConsoleColor.White)]
public void GetArchetypeColor_ReturnsExpectedColor(ArchetypeType type, ConsoleColor expected)
{
    var archetype = new Archetype
    {
        ArchetypeType = type
    };

    var result = ColorfulToStringHelper.GetArchetypeColor(archetype);

    Assert.AreEqual(expected, result);
}

[DataTestMethod]
[DataRow(ThreatLevel.Low, ConsoleColor.Gray)]
[DataRow(ThreatLevel.Medium, ConsoleColor.Green)]
[DataRow(ThreatLevel.High, ConsoleColor.Blue)]
[DataRow(ThreatLevel.Elite, ConsoleColor.Yellow)]
[DataRow(ThreatLevel.Boss, ConsoleColor.Red)]
[DataRow((ThreatLevel)999, ConsoleColor.White)]
public void GetMonsterColor_ReturnsExpectedColor(ThreatLevel threat, ConsoleColor expected)
{
    var monster = new Monster
    {
        ThreatLevel = threat
    };

    var result = ColorfulToStringHelper.GetMonsterColor(monster);

    Assert.AreEqual(expected, result);
}

[DataTestMethod]
[DataRow(RarityLevel.Common, ConsoleColor.Gray)]
[DataRow(RarityLevel.Uncommon, ConsoleColor.Green)]
[DataRow(RarityLevel.Rare, ConsoleColor.Blue)]
[DataRow(RarityLevel.Epic, ConsoleColor.Magenta)]
[DataRow(RarityLevel.Legendary, ConsoleColor.Yellow)]
[DataRow(RarityLevel.Mythic, ConsoleColor.Red)]
[DataRow((RarityLevel)999, ConsoleColor.White)]
public void GetRarityColor_ReturnsExpectedColor(RarityLevel rarity, ConsoleColor expected)
{
    var result = ColorfulToStringHelper.GetRarityColor(rarity);

    Assert.AreEqual(expected, result);
}

#endregion

#region Skill Definition Display

[TestMethod]
public void SkillToString_DisplaysCompleteDamageSkillDefinition()
{
    var skill = CreateSkill();

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Test Skill");
    StringAssert.Contains(result, "A test skill.");
    StringAssert.Contains(result, "[Basic]");
    StringAssert.Contains(result, "[Custom]");
    StringAssert.Contains(result, "Type: MartialSkill");
    StringAssert.Contains(result, "Level: 1");
    StringAssert.Contains(result, "Power: 100%");
    StringAssert.Contains(result, "Cost: 5");
    StringAssert.Contains(result, "Cooldown: 2");
    StringAssert.Contains(result, "Target: SingleEnemy");
    StringAssert.Contains(result, "Damage Type: Martial");
    StringAssert.Contains(result, "Minimum Threat: None");
    StringAssert.Contains(result, "Assignment: Unassigned");
}

[DataTestMethod]
[DataRow(true, "[Core]")]
[DataRow(false, "[Custom]")]
public void SkillToString_DisplaysDefinitionStatus(bool isCore, string expected)
{
    var skill = CreateSkill();
    skill.IsCore = isCore;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, expected);
}

[DataTestMethod]
[DataRow(DamageType.Martial)]
[DataRow(DamageType.Magical)]
[DataRow(DamageType.Hybrid)]
public void SkillToString_DisplaysDamageType(DamageType damageType)
{
    var skill = (DamageSkill)CreateSkill();
    skill.DamageType = damageType;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, $"Damage Type: {damageType}");
}

[DataTestMethod]
[DataRow(SupportEffectType.Boost, TargetType.Self)]
[DataRow(SupportEffectType.Reduce, TargetType.SingleEnemy)]
public void SkillToString_TimedSupport_DisplaysEffectStatAndDuration(
    SupportEffectType effect, TargetType target)
{
    var skill = new SupportSkill
    {
        Name = "Test Support",
        Description = "A timed support skill.",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        SupportEffect = effect,
        StatAffected = StatType.Defense,
        TargetType = target,
        Power = 25,
        RequiredLevel = 1,
        Cost = 3,
        Cooldown = 5,
        Duration = 2
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "[Support]");
    StringAssert.Contains(result, "Type: SupportSkill");
    StringAssert.Contains(result, $"Effect: {effect}");
    StringAssert.Contains(result, "Stat: Defense");
    StringAssert.Contains(result, "Duration: 2 turns");

    Assert.IsFalse(result.Contains("Damage Type:"));
}

[TestMethod]
public void SkillToString_HealingSkill_DisplaysInstantDuration()
{
    var skill = new SupportSkill
    {
        Name = "Heal",
        Description = "Restores health.",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        StatAffected = StatType.Health,
        SupportEffect = SupportEffectType.Boost,
        TargetType = TargetType.Self,
        RequiredLevel = 1,
        Power = 25,
        Duration = 0
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Effect: Boost");
    StringAssert.Contains(result, "Stat: Health");
    StringAssert.Contains(result, "Duration: Instant");

    Assert.IsFalse(result.Contains("Duration: 0 turns"));
}

[DataTestMethod]
[DataRow(ThreatLevel.Low)]
[DataRow(ThreatLevel.Medium)]
[DataRow(ThreatLevel.High)]
[DataRow(ThreatLevel.Elite)]
[DataRow(ThreatLevel.Boss)]
public void SkillToString_DisplaysMinimumThreatRestriction(ThreatLevel threat)
{
    var skill = CreateSkill();
    skill.MinimumThreatLevel = threat;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, $"Minimum Threat: {threat}");
}

[TestMethod]
public void SkillToString_NoMinimumThreat_DisplaysNone()
{
    var skill = CreateSkill();
    skill.MinimumThreatLevel = null;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Minimum Threat: None");
}

[TestMethod]
public void SkillToString_BossSkill_DisplaysConcreteTypeAndUltimateCategory()
{
    var skill = new BossSkill
    {
        Name = "Cataclysm",
        Description = "A powerful boss attack.",
        SkillType = nameof(BossSkill),
        SkillCategory = SkillCategory.Ultimate,
        DamageType = DamageType.Hybrid,
        TargetType = TargetType.SingleEnemy,
        MinimumThreatLevel = ThreatLevel.Boss,
        RequiredLevel = 10,
        Power = 200,
        Cooldown = 5
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "[Ultimate]");
    StringAssert.Contains(result, "Type: BossSkill");
    StringAssert.Contains(result, "Damage Type: Hybrid");
    StringAssert.Contains(result, "Minimum Threat: Boss");
    StringAssert.Contains(result, "Target: SingleEnemy");
}

[TestMethod]
public void SkillToString_InvalidTarget_DisplaysValueWithoutThrowing()
{
    var skill = CreateSkill();
    skill.TargetType = (TargetType)999;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Target: 999");
}

[TestMethod]
public void SkillToString_DoesNotDisplayRuntimeAvailabilityInformation()
{
    var skill = CreateSkill();
    skill.ElapsedTime = 0;

    var result = ColorfulToStringHelper.SkillToString(skill);

    Assert.IsFalse(result.Contains("[READY]"));
    Assert.IsFalse(result.Contains("[UNAVAILABLE"));
    Assert.IsFalse(result.Contains("turns remaining"));
    Assert.IsFalse(result.Contains("ElapsedTime"));
}

#endregion

#region Skill Ownership Display

[TestMethod]
public void SkillToString_UnassignedSkill_DisplaysUnassigned()
{
    var skill = CreateSkill();

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Unassigned");
}

[TestMethod]
public void SkillToString_AssignedArchetype_DisplaysNameAndId()
{
    var skill = CreateSkill();

    skill.ArchetypeId = 10;
    skill.Archetype = new Archetype
    {
        Id = 10,
        Name = "Warrior"
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Archetype - Warrior (ID: 10)");
    Assert.IsFalse(result.Contains("Assignment: Unassigned"));
}

[TestMethod]
public void SkillToString_AssignedMonster_DisplaysNameAndId()
{
    var skill = CreateSkill();

    skill.MonsterId = 15;
    skill.Monster = new Monster
    {
        Id = 15,
        Name = "Goblin Commander"
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Monster - Goblin Commander (ID: 15)");
    Assert.IsFalse(result.Contains("Assignment: Unassigned"));
}

[TestMethod]
public void SkillToString_UnloadedArchetypeNavigation_DisplaysForeignKey()
{
    var skill = CreateSkill();
    skill.ArchetypeId = 10;
    skill.Archetype = null;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Archetype (ID: 10)");
    Assert.IsFalse(result.Contains("Assignment: Unassigned"));
}

[TestMethod]
public void SkillToString_UnloadedMonsterNavigation_DisplaysForeignKey()
{
    var skill = CreateSkill();
    skill.MonsterId = 15;
    skill.Monster = null;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Monster (ID: 15)");
    Assert.IsFalse(result.Contains("Assignment: Unassigned"));
}

[TestMethod]
public void SkillToString_ArchetypeNavigationWithoutForeignKey_DisplaysOwner()
{
    var skill = CreateSkill();
    skill.Archetype = new Archetype
    {
        Id = 10,
        Name = "Warrior"
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Archetype - Warrior (ID: 10)");
}

[TestMethod]
public void SkillToString_MonsterNavigationWithoutForeignKey_DisplaysOwner()
{
    var skill = CreateSkill();
    skill.Monster = new Monster
    {
        Id = 15,
        Name = "Goblin Commander"
    };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Assignment: Monster - Goblin Commander (ID: 15)");
}

[TestMethod]
public void SkillToString_BothOwnerForeignKeys_DisplaysInvalidOwnership()
{
    var skill = CreateSkill();
    skill.ArchetypeId = 10;
    skill.MonsterId = 15;

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Invalid ownership: multiple owners");
}

[TestMethod]
public void SkillToString_BothOwnerNavigations_DisplaysInvalidOwnership()
{
    var skill = CreateSkill();
    skill.Archetype = new Archetype { Id = 10, Name = "Warrior" };
    skill.Monster = new Monster { Id = 15, Name = "Goblin" };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Invalid ownership: multiple owners");
}

[TestMethod]
public void SkillToString_MismatchedArchetypeId_DisplaysInvalidOwnership()
{
    var skill = CreateSkill();
    skill.ArchetypeId = 10;
    skill.Archetype = new Archetype { Id = 20, Name = "Warrior" };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Invalid ownership: inconsistent archetype ID");
}

[TestMethod]
public void SkillToString_MismatchedMonsterId_DisplaysInvalidOwnership()
{
    var skill = CreateSkill();
    skill.MonsterId = 15;
    skill.Monster = new Monster { Id = 25, Name = "Goblin" };

    var result = ColorfulToStringHelper.SkillToString(skill);

    StringAssert.Contains(result, "Invalid ownership: inconsistent monster ID");
}

#endregion

#region Combat Skill Display

[DataTestMethod]
[DataRow(TargetType.Self, "Target: Self")]
[DataRow(TargetType.SingleEnemy, "Target: Single Enemy")]
[DataRow(TargetType.AllEnemies, "Target: All Enemies")]
[DataRow(TargetType.SingleAlly, "Target: Single Ally")]
[DataRow(TargetType.AllAllies, "Target: All Allies")]
public void SkillStatsString_DisplaysTargetDescription(TargetType target, string expected)
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();
    skill.TargetType = target;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, expected);
}

[TestMethod]
public void SkillStatsString_InvalidTarget_DisplaysWarningWithoutThrowing()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();
    skill.TargetType = (TargetType)999;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "Invalid Target: 999");
    StringAssert.Contains(result, "UNAVAILABLE");

    Assert.IsFalse(result.Contains("[READY]"));
}

[DataTestMethod]
[DataRow(DamageType.Martial)]
[DataRow(DamageType.Magical)]
[DataRow(DamageType.Hybrid)]
public void SkillStatsString_DamageSkill_DisplaysDamageType(DamageType damageType)
{
    var player = CreatePlayer(20);
    var skill = (DamageSkill)CreateSkill();
    skill.DamageType = damageType;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, $"Damage: {damageType}");
}

[TestMethod]
public void SkillStatsString_DisplaysPowerAsPercentage()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();
    skill.Power = 125;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "Power: 125%");
}

[TestMethod]
public void SkillStatsString_HealingSkill_DisplaysRestoresHealth()
{
    var player = CreatePlayer(20);

    var skill = new SupportSkill
    {
        Name = "Heal",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        StatAffected = StatType.Health,
        SupportEffect = SupportEffectType.Boost,
        TargetType = TargetType.Self,
        RequiredLevel = 1,
        Power = 30,
        Cost = 5,
        Cooldown = 2,
        ElapsedTime = 2,
        Duration = 0
    };

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "Restores Health");
    StringAssert.Contains(result, "Power: 30%");
    StringAssert.Contains(result, "[READY]");

    Assert.IsFalse(result.Contains("Duration: 0 turns"));
}

[DataTestMethod]
[DataRow(SupportEffectType.Boost, TargetType.Self)]
[DataRow(SupportEffectType.Reduce, TargetType.SingleEnemy)]
public void SkillStatsString_TimedSupport_DisplaysEffectAndDuration(
    SupportEffectType effect, TargetType target)
{
    var player = CreatePlayer(20);

    var skill = new SupportSkill
    {
        Name = "Test Support",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        StatAffected = StatType.Defense,
        SupportEffect = effect,
        TargetType = target,
        RequiredLevel = 1,
        Power = 25,
        Cost = 5,
        Cooldown = 4,
        ElapsedTime = 4,
        Duration = 2
    };

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, $"{effect} Defense");
    StringAssert.Contains(result, "Duration: 2 turns");
    StringAssert.Contains(result, "[READY]");
}

[TestMethod]
public void SkillStatsString_OneTurnSupportDuration_UsesSingular()
{
    var player = CreatePlayer(20);

    var skill = new SupportSkill
    {
        Name = "Fortify",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        StatAffected = StatType.Defense,
        SupportEffect = SupportEffectType.Boost,
        TargetType = TargetType.Self,
        RequiredLevel = 1,
        Power = 25,
        Cost = 5,
        Cooldown = 3,
        ElapsedTime = 3,
        Duration = 1
    };

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "Duration: 1 turn");
    Assert.IsFalse(result.Contains("Duration: 1 turns"));
}

#endregion

#region Expanded Skill Availability

[TestMethod]
public void SkillStatsString_PlayerBelowRequiredLevel_DisplaysUnavailable()
{
    var player = CreatePlayer(20, level: 2);
    var skill = CreateSkill();
    skill.RequiredLevel = 5;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "UNAVAILABLE");
    StringAssert.Contains(result, "Requires Level 5");

    Assert.IsFalse(result.Contains("[READY]"));
}

[TestMethod]
public void SkillStatsString_PlayerMeetsRequiredLevel_DisplaysReady()
{
    var player = CreatePlayer(20, level: 5);
    var skill = CreateSkill();
    skill.RequiredLevel = 5;

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "[READY]");

    Assert.IsFalse(result.Contains("Requires Level"));
}

[TestMethod]
public void WaitingStats_PlayerBelowRequiredLevel_ReturnsLevelRequirement()
{
    var player = CreatePlayer(20, level: 2);
    var skill = CreateSkill();
    skill.RequiredLevel = 5;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    Assert.AreEqual("Requires Level 5", result);
}

[TestMethod]
public void WaitingStats_PlayerAboveRequiredLevel_ReturnsEmptyString()
{
    var player = CreatePlayer(20, level: 10);
    var skill = CreateSkill();
    skill.RequiredLevel = 5;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    Assert.AreEqual(string.Empty, result);
}

[TestMethod]
public void WaitingStats_MonsterThreatRestrictedSkill_DisplaysRestriction()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();
    skill.MinimumThreatLevel = ThreatLevel.High;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    StringAssert.Contains(result, "Monster-only Skill");
}

[DataTestMethod]
[DataRow(TargetType.SingleAlly)]
[DataRow(TargetType.AllAllies)]
public void WaitingStats_AllyTargetingSkill_DisplaysMonsterOnlyRestriction(TargetType target)
{
    var player = CreatePlayer(20);

    var skill = new SupportSkill
    {
        Name = "Formation",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        RequiredLevel = 1,
        TargetType = target,
        StatAffected = StatType.Defense,
        SupportEffect = SupportEffectType.Boost,
        MinimumThreatLevel = target == TargetType.AllAllies ? ThreatLevel.High : ThreatLevel.Low,
        Power = 25,
        Cost = 5,
        Cooldown = 4,
        ElapsedTime = 4,
        Duration = 2
    };

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    StringAssert.Contains(result, "Monster-only Skill");
}

[TestMethod]
public void SkillStatsString_BossSkill_DisplaysUnavailable()
{
    var player = CreatePlayer(20, level: 10);

    var skill = new BossSkill
    {
        Name = "Cataclysm",
        SkillType = nameof(BossSkill),
        SkillCategory = SkillCategory.Ultimate,
        RequiredLevel = 1,
        TargetType = TargetType.SingleEnemy,
        DamageType = DamageType.Hybrid,
        MinimumThreatLevel = ThreatLevel.Boss,
        Power = 200,
        Cost = 5,
        Cooldown = 5,
        ElapsedTime = 5
    };

    var result = ColorfulToStringHelper.SkillStatsString(player, skill);

    StringAssert.Contains(result, "UNAVAILABLE");
    StringAssert.Contains(result, "Monster-only Skill");

    Assert.IsFalse(result.Contains("[READY]"));
}

[TestMethod]
public void WaitingStats_InvalidTarget_DisplaysInvalidTarget()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();
    skill.TargetType = (TargetType)999;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    StringAssert.Contains(result, "Invalid Target");
}

[TestMethod]
public void WaitingStats_MultipleRestrictions_DisplaysEveryReason()
{
    var player = CreatePlayer(2, level: 1);
    var skill = CreateSkill();

    skill.RequiredLevel = 5;
    skill.MinimumThreatLevel = ThreatLevel.High;
    skill.Cooldown = 4;
    skill.ElapsedTime = 2;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    StringAssert.Contains(result, "Requires Level 5");
    StringAssert.Contains(result, "Monster-only Skill");
    StringAssert.Contains(result, "Insufficient Mana (3 needed)");
    StringAssert.Contains(result, "Cooldown: 2 turns remaining");
}

[TestMethod]
public void WaitingStats_ElapsedTimeExceedsCooldown_DoesNotReportNegativeTurns()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();

    skill.Cooldown = 2;
    skill.ElapsedTime = 10;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    Assert.AreEqual(string.Empty, result);
}

[TestMethod]
public void WaitingStats_ZeroCostAndZeroCooldown_ReturnsEmptyString()
{
    var player = CreatePlayer(0);
    var skill = CreateSkill();

    skill.Cost = 0;
    skill.Cooldown = 0;
    skill.ElapsedTime = 0;

    var result = ColorfulToStringHelper.WaitingStats(player, skill);

    Assert.AreEqual(string.Empty, result);
}

#endregion

#region Archetype Display

[TestMethod]
public void ArchetypeToString_DisplaysCompactArchetypeStatistics()
{
    var archetype = CreateDisplayArchetype();

    var result = ColorfulToStringHelper.ArchetypeToString(archetype);

    StringAssert.Contains(result, "Test Warrior");
    StringAssert.Contains(result, "(Martial)");
    StringAssert.Contains(result, "Health: 20");
    StringAssert.Contains(result, "Attack: 10");
    StringAssert.Contains(result, "Magic: 4");
    StringAssert.Contains(result, "Defense: 8");
    StringAssert.Contains(result, "Resistance: 6");
    StringAssert.Contains(result, "Speed: 3");
    StringAssert.Contains(result, "Stamina: 30");
    StringAssert.Contains(result, "Recovery: 5");

    Assert.IsFalse(result.Contains("Assigned Skills"));
    Assert.IsFalse(result.Contains("Growth Multipliers"));
}

[TestMethod]
public void ArchetypeDefinitionToString_DisplaysCompleteDefinition()
{
    var archetype = CreateDisplayArchetype();

    var result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    StringAssert.Contains(result, "Test Warrior");
    StringAssert.Contains(result, "A test archetype.");
    StringAssert.Contains(result, "[Martial]");
    StringAssert.Contains(result, "[Core]");
    StringAssert.Contains(result, "ID: 10");

    StringAssert.Contains(result, "Health: 20");
    StringAssert.Contains(result, "Attack: 10");
    StringAssert.Contains(result, "Magic: 4");
    StringAssert.Contains(result, "Defense: 8");
    StringAssert.Contains(result, "Resistance: 6");
    StringAssert.Contains(result, "Speed: 3");

    StringAssert.Contains(result, "Resource: Stamina");
    StringAssert.Contains(result, "Capacity: 30");
    StringAssert.Contains(result, "Recovery: 5");
    StringAssert.Contains(result, "Recovery Growth: 2");

    StringAssert.Contains(result, "Growth Multipliers:");
    StringAssert.Contains(result, "Attack: 2");
    StringAssert.Contains(result, "Magic: 1");
    StringAssert.Contains(result, "Defense: 3");
    StringAssert.Contains(result, "Resistance: 4");
    StringAssert.Contains(result, "Speed: 5");
    StringAssert.Contains(result, "Resource: 6");
}

[DataTestMethod]
[DataRow(true, "[Core]")]
[DataRow(false, "[Custom]")]
public void ArchetypeDefinitionToString_DisplaysDefinitionStatus(bool isCore, string expected)
{
    var archetype = CreateDisplayArchetype();
    archetype.IsCore = isCore;

    var result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    StringAssert.Contains(result, expected);
}

[TestMethod]
public void ArchetypeDefinitionToString_NoAssignedSkills_DisplaysNone()
{
    var archetype = CreateDisplayArchetype();

    var result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    StringAssert.Contains(result, "Assigned Skills: None");
}

[TestMethod]
public void ArchetypeDefinitionToString_WithAssignedSkills_DisplaysSkillSummary()
{
    var archetype = CreateDisplayArchetype();

    archetype.Skills.Add(CreateDisplaySkill("Power Slash", 1, 1));

    archetype.Skills.Add(new SupportSkill
    {
        Id = 2,
        Name = "Shield Wall",
        SkillType = nameof(SupportSkill),
        SkillCategory = SkillCategory.Support,
        RequiredLevel = 2
    });

    var result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    StringAssert.Contains(result, "Assigned Skills (2):");
    StringAssert.Contains(result, "Power Slash [Level 1 | Basic | MartialSkill]");
    StringAssert.Contains(result, "Shield Wall [Level 2 | Support | SupportSkill]");
}

[TestMethod]
public void ArchetypeToString_WithAssignedSkills_DoesNotExpandSkillCollection()
{
    var archetype = CreateDisplayArchetype();
    archetype.Skills.Add(CreateDisplaySkill("Power Slash", 1, 1));

    var result = ColorfulToStringHelper.ArchetypeToString(archetype);

    Assert.IsFalse(result.Contains("Assigned Skills"));
    Assert.IsFalse(result.Contains("Power Slash"));
}

[TestMethod]
public void ArchetypeDefinitionToString_DoesNotDisplayCurrentResource()
{
    var archetype = CreateDisplayArchetype();
    archetype.UseResource(7);

    var result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    StringAssert.Contains(result, "Capacity: 30");

    Assert.IsFalse(result.Contains("Current Resource"));
    Assert.AreEqual(23, archetype.CurrentResource);
}

#endregion

#region Monster Display

[TestMethod]
public void MonsterToString_DisplaysCompactMonsterDefinition()
{
    var monster = CreateDisplayMonster();

    var result = ColorfulToStringHelper.MonsterToString(monster);

    StringAssert.Contains(result, "Test Goblin");
    StringAssert.Contains(result, "A test monster.");
    StringAssert.Contains(result, "threat level: High");
    StringAssert.Contains(result, "damage type: Martial");
    StringAssert.Contains(result, "level: 5");
    StringAssert.Contains(result, "mythos: Primordial");
    StringAssert.Contains(result, "family: Humanoid");

    Assert.IsFalse(result.Contains("Assigned Skills"));
}

[TestMethod]
public void MonsterDefinitionToString_DisplaysCompletePersistedDefinition()
{
    var monster = CreateDisplayMonster();

    var result = ColorfulToStringHelper.MonsterDefinitionToString(monster);

    StringAssert.Contains(result, "Test Goblin");
    StringAssert.Contains(result, "A test monster.");
    StringAssert.Contains(result, "[High]");
    StringAssert.Contains(result, "[Custom]");
    StringAssert.Contains(result, "ID: 15");
    StringAssert.Contains(result, "Type: Monster");
    StringAssert.Contains(result, "Required Level: 5");
    StringAssert.Contains(result, "Damage Type: Martial");
    StringAssert.Contains(result, "Mythos: Primordial");
    StringAssert.Contains(result, "Creature Family: Humanoid");
}

[DataTestMethod]
[DataRow(true, "[Core]")]
[DataRow(false, "[Custom]")]
public void MonsterDefinitionToString_DisplaysDefinitionStatus(bool isCore, string expected)
{
    var monster = CreateDisplayMonster();
    monster.IsCore = isCore;

    var result = ColorfulToStringHelper.MonsterDefinitionToString(monster);

    StringAssert.Contains(result, expected);
}

[TestMethod]
public void MonsterDefinitionToString_NoAssignedSkills_DisplaysNone()
{
    var monster = CreateDisplayMonster();

    var result = ColorfulToStringHelper.MonsterDefinitionToString(monster);

    StringAssert.Contains(result, "Assigned Skills: None");
}

[TestMethod]
public void MonsterDefinitionToString_WithAssignedSkills_DisplaysSkillSummary()
{
    var monster = CreateDisplayMonster();

    monster.Skills.Add(CreateDisplaySkill("Claw Strike", 1, 1));

    monster.Skills.Add(new MagicSkill
    {
        Id = 2,
        Name = "Fireball",
        SkillType = nameof(MagicSkill),
        SkillCategory = SkillCategory.Basic,
        RequiredLevel = 3
    });

    var result = ColorfulToStringHelper.MonsterDefinitionToString(monster);

    StringAssert.Contains(result, "Assigned Skills (2):");
    StringAssert.Contains(result, "Claw Strike [Level 1 | Basic | MartialSkill]");
    StringAssert.Contains(result, "Fireball [Level 3 | Basic | MagicSkill]");
}

[TestMethod]
public void MonsterToString_WithAssignedSkills_DoesNotExpandSkillCollection()
{
    var monster = CreateDisplayMonster();
    monster.Skills.Add(CreateDisplaySkill("Claw Strike", 1, 1));

    var result = ColorfulToStringHelper.MonsterToString(monster);

    Assert.IsFalse(result.Contains("Assigned Skills"));
    Assert.IsFalse(result.Contains("Claw Strike"));
}

[TestMethod]
public void MonsterDefinitionToString_BossMonster_DisplaysBossClassification()
{
    var boss = new BossMonster
    {
        Id = 20,
        Name = "Ancient Dragon",
        Description = "An ancient boss.",
        MonsterType = nameof(BossMonster),
        ThreatLevel = ThreatLevel.Boss,
        DamageType = DamageType.Hybrid,
        Mythos = MythosType.Primordial,
        CreatureFamily = CreatureFamily.Dragon,
        Level = 20,
        IsCore = true
    };

    var result = ColorfulToStringHelper.MonsterDefinitionToString(boss);

    StringAssert.Contains(result, "Ancient Dragon");
    StringAssert.Contains(result, "[Boss]");
    StringAssert.Contains(result, "[Core]");
    StringAssert.Contains(result, "Type: BossMonster");
    StringAssert.Contains(result, "Required Level: 20");
}

[TestMethod]
public void MonsterDefinitionToString_ExcludesRuntimeCombatStatistics()
{
    var monster = CreateDisplayMonster();

    monster.MaxHealth = 250;
    monster.CurrentHealth = 150;
    monster.AttackPower = 50m;
    monster.DefensePower = 30m;
    monster.Resistance = 20m;
    monster.AggressionLevel = 7m;

    var result = ColorfulToStringHelper.MonsterDefinitionToString(monster);

    Assert.IsFalse(result.Contains("Health:"));
    Assert.IsFalse(result.Contains("Attack:"));
    Assert.IsFalse(result.Contains("Defense:"));
    Assert.IsFalse(result.Contains("Resistance:"));
    Assert.IsFalse(result.Contains("Aggression:"));

    Assert.AreEqual(250, monster.MaxHealth);
    Assert.AreEqual(150, monster.CurrentHealth);
    Assert.AreEqual(50m, monster.AttackPower);
    Assert.AreEqual(30m, monster.DefensePower);
    Assert.AreEqual(20m, monster.Resistance);
    Assert.AreEqual(7m, monster.AggressionLevel);
}

#endregion

#region Assigned Skill Ordering

[DataTestMethod]
[DataRow(true)]
[DataRow(false)]
public void DefinitionToString_AssignedSkills_OrdersByLevelCategoryAndName(bool archetypeDisplay)
{
    var skills = new List<Skill>
    {
        CreateDisplaySkill("Advanced Strike", 1, 5),
        CreateDisplaySkill("Zeta Strike", 2, 1),
        CreateDisplaySkill("Alpha Strike", 3, 1),
        new SupportSkill
        {
            Id = 4,
            Name = "Aegis",
            SkillType = nameof(SupportSkill),
            SkillCategory = SkillCategory.Support,
            RequiredLevel = 1
        }
    };

    string result;

    if (archetypeDisplay)
    {
        var archetype = CreateDisplayArchetype();
        archetype.Skills = skills;

        result = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);
    }
    else
    {
        var monster = CreateDisplayMonster();
        monster.Skills = skills;

        result = ColorfulToStringHelper.MonsterDefinitionToString(monster);
    }

    StringAssert.Contains(result, "Assigned Skills (4):");

    int alphaIndex = result.IndexOf("Alpha Strike", StringComparison.Ordinal);
    int zetaIndex = result.IndexOf("Zeta Strike", StringComparison.Ordinal);
    int supportIndex = result.IndexOf("Aegis", StringComparison.Ordinal);
    int advancedIndex = result.IndexOf("Advanced Strike", StringComparison.Ordinal);

    Assert.IsTrue(alphaIndex >= 0);
    Assert.IsTrue(alphaIndex < zetaIndex);
    Assert.IsTrue(zetaIndex < supportIndex);
    Assert.IsTrue(supportIndex < advancedIndex);
}

[DataTestMethod]
[DataRow(true)]
[DataRow(false)]
public void DefinitionToString_AssignedSkills_DoesNotReorderOriginalCollection(bool archetypeDisplay)
{
    var skills = new List<Skill>
    {
        CreateDisplaySkill("Advanced Strike", 1, 5),
        CreateDisplaySkill("Basic Strike", 2, 1),
        CreateDisplaySkill("Heavy Strike", 3, 3)
    };

    var originalOrder = skills.ToArray();

    if (archetypeDisplay)
    {
        var archetype = CreateDisplayArchetype();
        archetype.Skills = skills;

        ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

        CollectionAssert.AreEqual(originalOrder, archetype.Skills.ToArray());
    }
    else
    {
        var monster = CreateDisplayMonster();
        monster.Skills = skills;

        ColorfulToStringHelper.MonsterDefinitionToString(monster);

        CollectionAssert.AreEqual(originalOrder, monster.Skills.ToArray());
    }
}

[DataTestMethod]
[DataRow(true)]
[DataRow(false)]
public void DefinitionToString_RepeatedCalls_ProduceIdenticalOutput(bool archetypeDisplay)
{
    var skills = new List<Skill>
    {
        CreateDisplaySkill("Advanced Strike", 1, 5),
        CreateDisplaySkill("Basic Strike", 2, 1)
    };

    string first;
    string second;

    if (archetypeDisplay)
    {
        var archetype = CreateDisplayArchetype();
        archetype.Skills = skills;

        first = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);
        second = ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);
    }
    else
    {
        var monster = CreateDisplayMonster();
        monster.Skills = skills;

        first = ColorfulToStringHelper.MonsterDefinitionToString(monster);
        second = ColorfulToStringHelper.MonsterDefinitionToString(monster);
    }

    Assert.AreEqual(first, second);
}

#endregion

#region Display Side Effects

[TestMethod]
public void SkillStatsString_DoesNotConsumeResourceOrModifyCooldown()
{
    var player = CreatePlayer(20);
    var skill = CreateSkill();

    skill.Cooldown = 4;
    skill.ElapsedTime = 2;

    ColorfulToStringHelper.SkillStatsString(player, skill);

    Assert.AreEqual(20, player.Archetype.CurrentResource);
    Assert.AreEqual(4, skill.Cooldown);
    Assert.AreEqual(2, skill.ElapsedTime);
    Assert.AreEqual(5, skill.Cost);
    Assert.AreEqual(100, skill.Power);
}

[TestMethod]
public void SkillToString_DoesNotModifySkillDefinitionOrOwnership()
{
    var skill = CreateSkill();

    var owner = new Archetype
    {
        Id = 10,
        Name = "Warrior"
    };

    skill.ArchetypeId = owner.Id;
    skill.Archetype = owner;
    skill.ElapsedTime = 1;

    ColorfulToStringHelper.SkillToString(skill);

    Assert.AreEqual("Test Skill", skill.Name);
    Assert.AreEqual(nameof(MartialSkill), skill.SkillType);
    Assert.AreEqual(SkillCategory.Basic, skill.SkillCategory);
    Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
    Assert.AreEqual(100, skill.Power);
    Assert.AreEqual(5, skill.Cost);
    Assert.AreEqual(2, skill.Cooldown);
    Assert.AreEqual(1, skill.ElapsedTime);
    Assert.AreEqual(10, skill.ArchetypeId);
    Assert.AreSame(owner, skill.Archetype);
    Assert.IsNull(skill.MonsterId);
    Assert.IsNull(skill.Monster);
}

[TestMethod]
public void ArchetypeDefinitionToString_DoesNotResetResourceOrSkillCooldown()
{
    var archetype = CreateDisplayArchetype();
    archetype.UseResource(7);

    var skill = CreateSkill();
    skill.Cooldown = 5;
    skill.ElapsedTime = 2;

    archetype.Skills.Add(skill);

    ColorfulToStringHelper.ArchetypeDefinitionToString(archetype);

    Assert.AreEqual(23, archetype.CurrentResource);
    Assert.AreEqual(30, archetype.MaxResource);
    Assert.AreEqual(5, skill.Cooldown);
    Assert.AreEqual(2, skill.ElapsedTime);
    Assert.AreSame(skill, archetype.Skills.Single());
}

[TestMethod]
public void MonsterDefinitionToString_DoesNotResetRuntimeCombatState()
{
    var monster = CreateDisplayMonster();

    monster.MaxHealth = 100;
    monster.CurrentHealth = 45;
    monster.AttackPower = 20m;

    var skill = CreateSkill();
    skill.Cooldown = 5;
    skill.ElapsedTime = 2;

    monster.Skills.Add(skill);

    ColorfulToStringHelper.MonsterDefinitionToString(monster);

    Assert.AreEqual(100, monster.MaxHealth);
    Assert.AreEqual(45, monster.CurrentHealth);
    Assert.AreEqual(20m, monster.AttackPower);
    Assert.AreEqual(5, skill.Cooldown);
    Assert.AreEqual(2, skill.ElapsedTime);
    Assert.AreSame(skill, monster.Skills.Single());
}

[TestMethod]
public void RuneToString_DoesNotModifyRuneStack()
{
    var inventoryRune = CreateInventoryRune();

    int originalPower = inventoryRune.Rune.Power;
    int originalTier = inventoryRune.Tier;
    int originalQuantity = inventoryRune.Quantity;

    ColorfulToStringHelper.RuneToString(inventoryRune, 1);

    Assert.AreEqual(originalPower, inventoryRune.Rune.Power);
    Assert.AreEqual(originalTier, inventoryRune.Tier);
    Assert.AreEqual(originalQuantity, inventoryRune.Quantity);
}

[TestMethod]
public void RecipeToString_DoesNotConsumeIngredients()
{
    var recipe = CreateRecipe();
    var ingredients = CreateIngredients(recipe, 5);

    ColorfulToStringHelper.RecipeToString(recipe, ingredients);

    Assert.AreEqual(5, ingredients.Single().Quantity);
    Assert.AreEqual(3, recipe.Ingredients.Single().Quantity);
}

#endregion

[TestMethod]
public void RuneTableRow_ColumnsAlignWithHeader()
{
    var rune = CreateInventoryRune();

    var header = ColorfulToStringHelper.RuneTableHeader();
    var row = ColorfulToStringHelper.RuneTableRow(rune);

    CollectionAssert.AreEqual(
        GetSeparatorPositions(header),
        GetSeparatorPositions(row));

    Assert.AreEqual(header.Length, row.Length);

    static int[] GetSeparatorPositions(string value) =>
        Enumerable.Range(0, value.Length)
            .Where(index => value[index] == '|')
            .ToArray();
}

[TestMethod]
public void RuneTableRow_DisplaysCorrectRuneInformation()
{
    var rune = CreateInventoryRune();

    var result = ColorfulToStringHelper.RuneTableRow(rune);

    var columns = result.Split('|')
        .Select(column => column.Trim())
        .ToArray();

    CollectionAssert.AreEqual(
        new[]
        {
            "Test Fire Rune",
            "Rare",
            "2",
            "Weapon",
            "Fire",
            "8",
            "1"
        },
        columns);
}

[TestMethod]
public void RuneToString_DisplaysLabeledAvailableQuantity()
{
    var rune = CreateInventoryRune();

    var result = ColorfulToStringHelper.RuneToString(rune, 3);

    StringAssert.Contains(result, "Available: 3");
    StringAssert.Contains(result, "Effective Power: 8");
}

[TestMethod]
public void RuneToString_DoesNotEndWithNewline()
{
    var rune = CreateInventoryRune();

    var result = ColorfulToStringHelper.RuneToString(rune, 1);

    Assert.IsFalse(result.EndsWith('\n'));
    Assert.IsFalse(result.EndsWith('\r'));
}

[TestMethod]
public void RuneToString_NoAvailableQuantitySpecified_OmitsQuantityLabel()
{
    var rune = CreateInventoryRune();

    var result = ColorfulToStringHelper.RuneToString(rune);

    Assert.IsFalse(result.Contains("Available:"));
}
}