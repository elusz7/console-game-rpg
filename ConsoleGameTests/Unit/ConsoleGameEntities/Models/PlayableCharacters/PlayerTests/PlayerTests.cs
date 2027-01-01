using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.PlayerTests;

[TestClass]
public class PlayerTests
{
    private static Player CreatePlayer(ArchetypeType type = ArchetypeType.Martial, IRandomProvider? randomProvider = null)
    {
        var player = new Player(randomProvider ?? new RandomProvider())
        {
            Level = 1,
            CurrentHealth = 100,
            MaxHealth = 100,
            DodgeChance = 0
        };

        var archetype = new Archetype(10)
        {
            Name = "Test",
            ArchetypeType = type,
            AttackMultiplier = 1.5m,
            MagicMultiplier = 1.2m,
            DefenseMultiplier = 1.0m,
            ResistanceMultiplier = 0.5m,
            SpeedMultiplier = 2.0m,
            ResourceMultiplier = 3.0m,
            ResourceName = "Energy",
            RecoveryGrowth = 1,
            HealthBase = 10
        };

        var inventory = new Inventory
        {
            Id = 1,
            Gold = 100,
            Capacity = 36.2M,
            Items = []
        };

        player.Archetype = randomProvider is null ? archetype : archetype.Clone(randomProvider);
        player.Inventory = inventory;
        inventory.Player = player;

        return player;
    }

    private static Valuable CreateValuable()
    {
        return new Valuable
        {
            Id = 6,
            Name = "Test Valuable",
            Value = 56.7M,
            RequiredLevel = 1,
            Durability = 1
        };
    }

    private static Weapon CreateWeapon()
    {
        return new Weapon
        {
            Id = 7,
            Name = "Test Weapon",
            Value = 4.6M,
            RequiredLevel = 1,
            AttackPower = 12,
            Durability = 3
        };
    }

    private static Armor CreateArmor()
    {
        return new Armor
        {
            Name = "Test Armor",
            Value = 10.5M,
            RequiredLevel = 1,
            Durability = 3,
            DefensePower = 10,
            Resistance = 10,
            ArmorType = ArmorType.Head
        };
    }

    private static Monster CreateMonster()
    {
        return new Monster
        {
            Id = 10,
            Name = "Test Monster",
            Level = 1,
            CurrentHealth = 100,
            MaxHealth = 100,
            DefensePower = 10,
            Resistance = 10,
            AttackPower = 20,
            DamageType = DamageType.Martial,
            Affinity = ElementType.Nature
        };
    }

    private static SupportSkill CreateSupportSkill(StatType stat, SupportEffectType effect)
    {
        return new SupportSkill
        {
            Name = "Support Boost",
            Duration = 3,
            Cooldown = 5,
            Power = 4,
            StatAffected = stat,
            SupportEffect = effect,
            TargetType = TargetType.Self,
            ElapsedTime = 5
        };
    }

    [TestMethod]
    public void LevelUp_IncreasesLevelAndStats()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 70;

        var oldLevel = player.Level;
        var oldGold = player.Inventory.Gold;
        var oldCapacity = player.Inventory.Capacity;

        player.LevelUp();

        Assert.AreEqual(oldLevel + 1, player.Level);
        Assert.IsTrue(player.MaxHealth > 100);
        Assert.AreEqual(player.CurrentHealth, player.MaxHealth);
        Assert.IsTrue(player.Inventory.Gold > oldGold);
        Assert.IsTrue(player.Inventory.Capacity > oldCapacity);
    }

    [TestMethod]
    public void Equip_Weapon_EquipsWeapon()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);

        player.Equip(weapon);

        Assert.IsTrue(player.Equipment.Contains(weapon));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {weapon.Name}")));
    }

    [TestMethod]
    public void Equip_ItemNotInInventory_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();

        var ex = Assert.ThrowsException<ItemNotFoundException>(() => player.Equip(weapon));
        StringAssert.Contains(ex.Message, "not in your inventory");
    }

    [TestMethod]
    public void Equip_TooLowLevel_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level + 5;
        player.Inventory.AddItem(weapon);

        var ex = Assert.ThrowsException<EquipmentException>(() => player.Equip(weapon));
        StringAssert.Contains(ex.Message, "Your level is too low");
    }

    [TestMethod]
    public void Equip_BrokenItem_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        weapon.Durability = 0;
        player.Inventory.AddItem(weapon);

        var ex = Assert.ThrowsException<EquipmentException>(() => player.Equip(weapon));
        StringAssert.Contains(ex.Message, "This item is broken");
    }

    [TestMethod]
    public void Equip_MartialArchetypeMagicWeapon_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        weapon.DamageType = DamageType.Magical;
        player.Inventory.AddItem(weapon);

        var ex = Assert.ThrowsException<EquipmentException>(() => player.Equip(weapon));
        StringAssert.Contains(ex.Message, "You cannot equip weapons that deal");
    }

    [TestMethod]
    public void Equip_MagicArchetypeMartialWeapon_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Archetype.ArchetypeType = ArchetypeType.Magical;
        player.Inventory.AddItem(weapon);

        var ex = Assert.ThrowsException<EquipmentException>(() => player.Equip(weapon));
        StringAssert.Contains(ex.Message, "You cannot equip weapons that deal");
    }

    [TestMethod]
    public void Equip_Weapon_UnequipsOldWeapon()
    {
        // Arrange
        var player = CreatePlayer();
        var oldWeapon = CreateWeapon();
        var newWeapon = CreateWeapon();

        oldWeapon.Id = 7;
        oldWeapon.Name = "Spear";
        oldWeapon.RequiredLevel = player.Level;

        newWeapon.Id = 8;
        newWeapon.Name = "Sword";
        newWeapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(oldWeapon);
        player.Inventory.AddItem(newWeapon);

        player.Equip(oldWeapon);
        player.ClearActionItems();

        // Act
        player.Equip(newWeapon);

        // Assert
        Assert.IsFalse(player.Equipment.Contains(oldWeapon));
        Assert.IsTrue(player.Equipment.Contains(newWeapon));

        Assert.IsFalse(oldWeapon.IsEquipped());
        Assert.IsTrue(newWeapon.IsEquipped());
        Assert.AreEqual(1, player.Equipment.OfType<Weapon>().Count());

        // Unequipping must not remove the old weapon from inventory.
        Assert.IsTrue(player.Inventory.Items.Contains(oldWeapon));
        Assert.IsTrue(player.Inventory.Items.Contains(newWeapon));

        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"unequipped {oldWeapon.Name}")));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {newWeapon.Name}")));
    }

    [TestMethod]
    public void Equip_Armor_EquipsArmors()
    {
        var player = CreatePlayer();
        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);

        player.Equip(armor);

        Assert.IsTrue(player.Equipment.Contains(armor));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {armor.Name}")));
    }

    [TestMethod]
    public void Equip_Armor_EquipsDifferentArmorTypes()
    {
        var player = CreatePlayer();
        var armor1 = CreateArmor();
        var armor2 = CreateArmor();
        armor1.RequiredLevel = player.Level;
        armor2.RequiredLevel = player.Level;
        armor2.ArmorType = ArmorType.Chest;
        player.Inventory.AddItem(armor1);
        player.Inventory.AddItem(armor2);

        player.Equip(armor1);
        player.Equip(armor2);

        Assert.IsTrue(player.Equipment.Contains(armor1));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {armor1.Name}")));
        Assert.IsTrue(player.Equipment.Contains(armor2));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {armor2.Name}")));
    }

    [TestMethod]
    public void Equip_Armor_ReplacesOldArmor()
    {
        var player = CreatePlayer();
        var armor1 = CreateArmor();
        var armor2 = CreateArmor();
        armor1.RequiredLevel = player.Level;
        armor2.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor1);
        player.Inventory.AddItem(armor2);

        player.Equip(armor1);
        player.ClearActionItems();

        player.Equip(armor2);

        Assert.IsFalse(player.Equipment.Contains(armor1));
        Assert.IsTrue(player.Equipment.Contains(armor2));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"unequipped {armor1.Name}")));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {armor2.Name}")));
    }

    [TestMethod]
    public void Heals_IncreasesCurrentHealth()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.Heal(20);

        Assert.AreEqual(70, player.CurrentHealth);
    }

    [TestMethod]
    public void GetStat_SupportStatModifier_AppliesSpeedBonus()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 6M;

        var skill = CreateSupportSkill(StatType.Speed, SupportEffectType.Boost);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 5,
            duration: 3,
            sourceSkill: skill);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(11M, player.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_InvalidStat_Throws()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<StatTypeException>(() => player.GetStat((StatType)999));
    }

    [TestMethod]
    public void Loot_MonsterWithLoot_AddsItem()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var valuable = CreateValuable();
        monster.SetLoot(valuable);
        monster.CurrentHealth = -5;

        player.Loot(monster);

        Assert.IsTrue(player.Inventory.Items.Contains(valuable));
        Assert.IsNull(monster.Treasure);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("You found")));
    }

    [TestMethod]
    public void Loot_MonsterWithLoot_MonsterAlive_Throws()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var valuable = CreateValuable();
        monster.SetLoot(valuable);

        var ex = Assert.ThrowsException<TreasureException>(() => player.Loot(monster));
        StringAssert.Contains(ex.Message, "might be better to defeat");
    }

    [TestMethod]
    public void Loot_MonsterWithLoot_LootWeightExceedsCapacity_Throws()
    {
        var player = CreatePlayer();
        player.Inventory.Capacity = 5.0M;
        var monster = CreateMonster();
        monster.CurrentHealth = -5;
        var weapon = CreateWeapon();
        weapon.Weight = 6.0M;
        monster.SetLoot(weapon);

        var ex = Assert.ThrowsException<TreasureException>(() => player.Loot(monster));
        StringAssert.Contains(ex.Message, "Will exceed carrying capacity");
    }

    [TestMethod]
    public void Loot_MonsterNoLoot_Throws()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        monster.CurrentHealth = -5;

        var ex = Assert.ThrowsException<TreasureException>(() => player.Loot(monster));
        StringAssert.Contains(ex.Message, "has no treasure to loot");
    }

    [TestMethod]
    public void ClearActionItems_RemovesAll()
    {
        var player = CreatePlayer();
        player.AddActionItem("Test action");
        Assert.IsTrue(player.ActionItems.Count > 0);

        player.ClearActionItems();

        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void AddActionItem_AddsAction()
    {
        var player = CreatePlayer();
        player.AddActionItem("Test action");
        Assert.IsTrue(player.ActionItems.Values.Contains("Test action"));
    }

    [TestMethod]
    public void AddActionItem_Skill_AddsAction()
    {
        var player = CreatePlayer();
        var skill = new MartialSkill { Name = "Fireball" };
        player.AddActionItem(skill);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("use Fireball")));
    }

    [TestMethod]
    public void Sell_Item_Success()
    {
        var player = CreatePlayer();
        var valuable = CreateValuable();
        player.Inventory.AddItem(valuable);

        var expectedGold = player.AvailableGold() + valuable.GetSellPrice();

        player.Sell(valuable);

        Assert.AreEqual(expectedGold, player.AvailableGold());
        Assert.IsFalse(player.Inventory.Items.Contains(valuable));
    }

    [TestMethod]
    public void Sell_EquippedItem_Throws()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var ex = Assert.ThrowsException<InvalidOperationException>(() => player.Sell(weapon));
        StringAssert.Contains(ex.Message, "sell an equipped item");
    }

    [TestMethod]
    public void Buy_Item_Success()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();

        var expectedGold = player.AvailableGold() - weapon.GetBuyPrice();

        player.Buy(weapon);

        Assert.AreEqual(expectedGold, player.AvailableGold());
        Assert.IsTrue(player.Inventory.Items.Contains(weapon));
    }

    [TestMethod]
    public void Initialize_SetsPlayerDefaults()
    {
        var player = new Player
        {
            Name = "Initializing Test Player"
        };

        var archetype = new Archetype(10)
        {
            Name = "Initializing Test Archetype",
            ArchetypeType = ArchetypeType.Martial,
            AttackMultiplier = 1.5m,
            MagicMultiplier = 1.2m,
            DefenseMultiplier = 1.0m,
            ResistanceMultiplier = 0.5m,
            SpeedMultiplier = 2.0m,
            ResourceMultiplier = 3.0m,
            ResourceName = "Energy",
            RecoveryGrowth = 1,
            HealthBase = 10
        };

        player.Archetype = archetype;
        player.Initialize();

        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(25, player.MaxHealth);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.IsNotNull(player.Inventory);
        Assert.AreSame(player, player.Inventory.Player);
        Assert.IsTrue(player.Inventory.Gold is >= 15M and <= 23M);
        Assert.IsTrue(player.Inventory.Capacity is >= 15M and <= 25M);
        Assert.AreEqual(0, player.Inventory.Items.Count);
        Assert.AreEqual(0, player.Inventory.Runes.Count);
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void RecoverResource_CallsArchetypeRecover()
    {
        var player = CreatePlayer();
        player.Archetype.UseResource(10);

        var oldResource = player.Archetype.CurrentResource;

        Assert.IsTrue(oldResource < player.Archetype.MaxResource);

        player.RecoverResource(5);

        Assert.AreEqual(5, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void Unequip_Armor_RemovesStatContribution()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 3;

        var armor = CreateArmor();
        armor.DefensePower = 15;
        armor.RequiredLevel = player.Level;

        player.Inventory.AddItem(armor);
        player.Equip(armor);

        Assert.AreEqual(18M, player.GetStat(StatType.Defense));

        player.Unequip(armor);

        Assert.AreEqual(3M, player.GetStat(StatType.Defense));
        Assert.IsFalse(player.Equipment.Contains(armor));
        Assert.IsFalse(armor.IsEquipped());
    }

    [TestMethod]
    public void Equip_AlreadyEquippedWeapon_DoesNotDuplicate()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        player.Equip(weapon);

        Assert.AreEqual(1, player.Equipment.OfType<Weapon>().Count());
        Assert.IsTrue(player.Equipment.Contains(weapon));
        Assert.IsTrue(weapon.IsEquipped());
    }

    [TestMethod]
    public void Equip_CursedItem_DoesNotKillPlayer()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        weapon.Curse();
        player.Inventory.AddItem(weapon);

        player.Equip(weapon);

        Assert.AreEqual(90, player.CurrentHealth);
        Assert.AreEqual(90, player.MaxHealth);
        Assert.IsFalse(weapon.IsCursed());
    }

    [TestMethod]
    public void Equip_CursedItem_LethalCurse_ThrowsPlayerDeathException()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 5;

        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        weapon.Curse();
        player.Inventory.AddItem(weapon);

        Assert.ThrowsException<PlayerDeathException>(() => player.Equip(weapon));

        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.IsFalse(weapon.IsCursed());
    }

    [TestMethod]
    public void LevelUp_PreservesCooldownsAndSkills()
    {
        // Arrange
        var player = CreatePlayer();
        var attackSkill = CreateSkill("Test Skill", TestSkillType.Martial);
        var supportSkill = CreateSupportSkill(StatType.Speed, SupportEffectType.Boost);

        var ultimateSkill = (UltimateSkill)CreateSkill("Test Ultimate", TestSkillType.Ultimate);
        ultimateSkill.ElapsedTime = 1;

        attackSkill.ElapsedTime = 3;
        supportSkill.ElapsedTime = 2;

        player.Archetype.Skills.Add(attackSkill);
        player.Archetype.Skills.Add(supportSkill);
        player.Archetype.Skills.Add(ultimateSkill);

        // Act
        player.LevelUp();

        // Assert
        Assert.AreEqual(3, player.Archetype.Skills.Count);
        Assert.IsTrue(player.Archetype.Skills.Contains(attackSkill));
        Assert.IsTrue(player.Archetype.Skills.Contains(supportSkill));
        Assert.IsTrue(player.Archetype.Skills.Contains(ultimateSkill));
        Assert.AreEqual(3, attackSkill.ElapsedTime);
        Assert.AreEqual(2, supportSkill.ElapsedTime);
        Assert.AreEqual(1, ultimateSkill.ElapsedTime);
        Assert.IsFalse(ultimateSkill.IsReady);
    }

    [TestMethod]
    public void LevelUp_ClearsActiveEffects()
    {
        // Arrange
        var player = CreatePlayer();

        // Add an active effect using your existing test helper.
        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 4,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        // Act
        player.LevelUp();

        // Assert
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void LevelUp_GoldOverflow_DoesNotModifyPlayer()
    {
        var player = CreatePlayer();
        player.Level = 1;
        player.Inventory.Gold = decimal.MaxValue;

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalCurrentHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalAttackBonus = player.Archetype.AttackBonus;

        Assert.ThrowsException<OverflowException>(player.LevelUp);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCurrentHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreEqual(originalAttackBonus, player.Archetype.AttackBonus);
    }

    [TestMethod]
    public void LevelUp_HealthOverflow_DoesNotModifyPlayer()
    {
        var player = CreatePlayer();
        player.Level = 1;
        player.MaxHealth = int.MaxValue;
        player.CurrentHealth = 100;

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalCurrentHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalAttackBonus = player.Archetype.AttackBonus;

        Assert.ThrowsException<OverflowException>(player.LevelUp);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCurrentHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreEqual(originalAttackBonus, player.Archetype.AttackBonus);
    }

    [TestMethod]
    public void LevelUp_CapacityOverflow_DoesNotModifyPlayer()
    {
        var player = CreatePlayer();
        player.Level = 1;
        player.Inventory.Capacity = decimal.MaxValue;

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalCurrentHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalAttackBonus = player.Archetype.AttackBonus;

        Assert.ThrowsException<OverflowException>(player.LevelUp);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCurrentHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreEqual(originalAttackBonus, player.Archetype.AttackBonus);
    }

    [TestMethod]
    public void Loot_InventoryFailure_RestoresLootAndPreservesInnerException()
    {
        var player = CreatePlayer();
        player.Inventory.Capacity = 5M;

        var monster = CreateMonster();
        monster.CurrentHealth = 0;

        var weapon = CreateWeapon();
        weapon.Weight = 10M;

        monster.SetLoot(weapon);

        var originalActionCount = player.ActionItems.Count;

        var exception = Assert.ThrowsException<TreasureException>(() => player.Loot(monster));

        Assert.IsNotNull(exception.InnerException);
        Assert.IsInstanceOfType<OverweightException>(
            exception.InnerException);

        StringAssert.Contains(
            exception.Message,
            "Will exceed carrying capacity");

        Assert.AreSame(weapon, monster.Treasure);
        Assert.AreSame(monster, weapon.Monster);
        Assert.AreEqual(monster.Id, weapon.MonsterId);

        Assert.IsFalse(player.Inventory.Items.Contains(weapon));
        Assert.IsNull(weapon.Inventory);
        Assert.IsNull(weapon.InventoryId);

        Assert.AreEqual(
            originalActionCount,
            player.ActionItems.Count);
    }

    [TestMethod]
    public void Equip_NullItem_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => player.Equip(null!));

        Assert.AreEqual(0, player.Equipment.Count);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void Loot_NullMonster_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => player.Loot(null!));

        Assert.AreEqual(0, player.Inventory.Items.Count);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void Buy_NullItem_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();

        var originalGold = player.Inventory.Gold;

        Assert.ThrowsException<ArgumentNullException>(() => player.Buy(null!));

        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(0, player.Inventory.Items.Count);
    }

    [TestMethod]
    public void Sell_NullItem_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();

        var originalGold = player.Inventory.Gold;

        Assert.ThrowsException<ArgumentNullException>(() => player.Sell(null!));

        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(0, player.Inventory.Items.Count);
    }

    [TestMethod]
    public void Unequip_NullItem_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => player.Unequip(null!));

        Assert.AreEqual(0, player.Equipment.Count);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    public static IEnumerable<object[]> EffectiveDodgeChanceData =>
    [
        [0M, 0.01M],
        [5M, 0.06M],
        [10M, 0.11M],
        [20M, 0.21M],
        [30M, 0.31M],
        [31M, 0.32M],
        [32M, 0.33M],
        [33M, 0.33M],
        [100M, 0.33M],
        [(decimal)int.MaxValue, 0.33M]
    ];

    [DataTestMethod]
    [DynamicData(nameof(EffectiveDodgeChanceData), DynamicDataSourceType.Property)]
    public void GetEffectiveDodgeChance_ReturnsExpectedChance(decimal speed, decimal expected)
    {
        // Arrange
        var archetype = CreateArchetype("Test Warrior", ArchetypeType.Martial);
        archetype.Speed = speed;

        var player = new Player
        {
            Archetype = archetype
        };

        // Act
        var result = player.GetEffectiveDodgeChance();

        // Assert
        Assert.AreEqual(expected, result, 0.000001M);
    }

    [TestMethod]
    public void GetEffectiveDodgeChance_SpeedChanges_RecalculatesChance()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Test Warrior", ArchetypeType.Martial);

        archetype.Speed = 10;

        var player = new Player
        {
            Archetype = archetype
        };

        Assert.AreEqual(
            0.11M, player.GetEffectiveDodgeChance(), 0.000001M);

        // Act
        archetype.Speed = 20;

        // Assert
        Assert.AreEqual(
            0.21M, player.GetEffectiveDodgeChance(), 0.000001M);

        Assert.AreEqual(0.01M, player.DodgeChance, 0.000001M);
    }

    [TestMethod]
    public void LevelUp_MultipleLevels_BaseDodgeChanceRemainsUnchanged()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Test Warrior", ArchetypeType.Martial);

        var player = new Player
        {
            Archetype = archetype
        };

        player.Initialize();

        // Act
        for (var level = 2; level <= 20; level++)
        {
            player.LevelUp();
        }

        // Assert
        Assert.AreEqual(20, player.Level);

        Assert.AreEqual(
            0.01M, player.DodgeChance, 0.000001M);

        Assert.IsTrue(
            player.GetEffectiveDodgeChance() <= 0.33M);
    }

    [TestMethod]
    public void Initialize_ResetsBaseDodgeChance()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Test Warrior", ArchetypeType.Martial);

        var player = new Player
        {
            Archetype = archetype,
            DodgeChance = 0.25M
        };

        // Act
        player.Initialize();

        // Assert
        Assert.AreEqual(
            0.01M, player.DodgeChance, 0.000001M);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Martial, DamageType.Hybrid)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    [DataRow(ArchetypeType.Magical, DamageType.Hybrid)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Martial)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Magical)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Hybrid)]
    public void Equip_CompatibleWeaponDamageType_EquipsWeapon(ArchetypeType archetypeType, DamageType damageType)
    {
        var player = CreatePlayer(archetypeType);
        var weapon = CreateWeapon();
        weapon.DamageType = damageType;
        player.Inventory.AddItem(weapon);

        player.Equip(weapon);

        Assert.AreSame(weapon, player.Equipment.OfType<Weapon>().Single());
        Assert.IsTrue(weapon.IsEquipped());
        Assert.AreSame(player.Inventory, weapon.Inventory);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains($"equipped {weapon.Name}")));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, DamageType.Magical)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, DamageType.Martial)]
    public void Equip_IncompatibleReplacement_PreservesExistingWeapon(ArchetypeType archetypeType, DamageType existingDamageType, DamageType replacementDamageType)
    {
        var player = CreatePlayer(archetypeType);
        var existing = CreateWeapon();
        existing.DamageType = existingDamageType;
        var replacement = CreateWeapon();
        replacement.Id = 8;
        replacement.Name = "Replacement";
        replacement.DamageType = replacementDamageType;
        player.Inventory.AddItem(existing);
        player.Inventory.AddItem(replacement);
        player.Equip(existing);
        player.ClearActionItems();

        Assert.ThrowsException<EquipmentException>(() => player.Equip(replacement));

        Assert.AreSame(existing, player.Equipment.OfType<Weapon>().Single());
        Assert.IsTrue(existing.IsEquipped());
        Assert.IsFalse(replacement.IsEquipped());
        Assert.IsTrue(player.Inventory.Items.Contains(replacement));
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void Equip_HybridArchetype_SwitchesBetweenDifferentWeaponDamageTypes()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        var martial = CreateWeapon();
        martial.DamageType = DamageType.Martial;
        var magical = CreateWeapon();
        magical.Id = 8;
        magical.DamageType = DamageType.Magical;
        var hybrid = CreateWeapon();
        hybrid.Id = 9;
        hybrid.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(martial);
        player.Inventory.AddItem(magical);
        player.Inventory.AddItem(hybrid);

        player.Equip(martial);
        player.Equip(magical);

        Assert.IsFalse(martial.IsEquipped());
        Assert.AreSame(magical, player.Equipment.OfType<Weapon>().Single());

        player.Equip(hybrid);

        Assert.IsFalse(magical.IsEquipped());
        Assert.IsTrue(hybrid.IsEquipped());
        Assert.AreSame(hybrid, player.Equipment.OfType<Weapon>().Single());
        Assert.AreEqual(3, player.Inventory.Items.Count);
    }

    [TestMethod]
    public void RebuildEquipment_RestoresOnlyEquippedInventoryItems()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        var weapon = CreateWeapon();
        weapon.DamageType = DamageType.Hybrid;
        var armor = CreateArmor();
        var unequippedWeapon = CreateWeapon();
        unequippedWeapon.Id = 8;
        player.Inventory.AddItem(weapon);
        player.Inventory.AddItem(armor);
        player.Inventory.AddItem(unequippedWeapon);
        weapon.Equip();
        armor.Equip();

        // Simulate rebuilding the runtime list from persisted equipment flags.
        player.Equipment.Add(unequippedWeapon);

        player.RebuildEquipment();
        player.RebuildEquipment();

        Assert.AreEqual(2, player.Equipment.Count);
        Assert.IsTrue(player.Equipment.Contains(weapon));
        Assert.IsTrue(player.Equipment.Contains(armor));
        Assert.IsFalse(player.Equipment.Contains(unequippedWeapon));
        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(armor.IsEquipped());
        Assert.IsFalse(unequippedWeapon.IsEquipped());
    }

    [TestMethod]
    public void GetStat_SupportStatModifier_ZeroBaseSpeed_DoesNotIncreaseSpeed()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0M;
        var skill = CreateSupportSkill(StatType.Speed, SupportEffectType.Boost);
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power: 5M, duration: 3, sourceSkill: skill);
        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(0M, player.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void Initialize_InitializesRegularAndUltimateSkillsAndRefillsResource()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        var regular = CreateSkill("Basic", TestSkillType.Martial);
        regular.ElapsedTime = 0;
        var ultimate = (UltimateSkill)CreateSkill("Ultimate", TestSkillType.Ultimate);
        ultimate.ElapsedTime = ultimate.Cooldown;
        player.Archetype.Skills.Add(regular);
        player.Archetype.Skills.Add(ultimate);
        player.Archetype.UseResource(7);

        player.Initialize();

        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(25, player.MaxHealth);
        Assert.AreEqual(25, player.CurrentHealth);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(regular.Cooldown + 1, regular.ElapsedTime);
        Assert.IsFalse(regular.IsOnCooldown);
        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);
    }

    [TestMethod]
    public void LevelUp_HybridArchetype_AppliesOneLevelOfProgression()
    {
        var randomMock = new Mock<IRandomProvider>(MockBehavior.Strict);
        randomMock.Setup(r => r.Next(8, 13)).Returns(10);
        randomMock.Setup(r => r.Next(2, 11)).Returns(6);
        var player = CreatePlayer(ArchetypeType.Hybrid, randomMock.Object);
        player.CurrentHealth = 40;
        player.Archetype.AttackBonus = 2M;
        player.Archetype.MagicBonus = 3M;
        player.Archetype.UseResource(5);

        player.LevelUp();

        Assert.AreEqual(2, player.Level);
        Assert.AreEqual(106, player.MaxHealth);
        Assert.AreEqual(106, player.CurrentHealth);
        Assert.AreEqual(120M, player.Inventory.Gold);
        Assert.AreEqual(41M, player.Inventory.Capacity);
        Assert.AreEqual(3.5M, player.Archetype.AttackBonus);
        Assert.AreEqual(4.2M, player.Archetype.MagicBonus);
        Assert.AreEqual(1M, player.Archetype.DefenseBonus);
        Assert.AreEqual(0.5M, player.Archetype.ResistanceBonus);
        Assert.AreEqual(2M, player.Archetype.Speed);
        Assert.AreEqual(13, player.Archetype.MaxResource);
        Assert.AreEqual(13, player.Archetype.CurrentResource);
        Assert.AreEqual(3, player.Archetype.RecoveryRate);
        randomMock.Verify(r => r.Next(8, 13), Times.Once);
        randomMock.Verify(r => r.Next(2, 11), Times.Once);
    }

    [TestMethod]
    public void LevelUp_MultipleLevels_AccumulatesFractionalHybridGrowth()
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.Next(8, 13)).Returns(10);
        randomMock.Setup(r => r.Next(2, 11)).Returns(6);
        var player = CreatePlayer(ArchetypeType.Hybrid, randomMock.Object);
        player.Archetype.ResourceMultiplier = 0.8M;
        player.Archetype.RecoveryGrowth = 0.25M;

        for (var level = 2; level <= 5; level++)
            player.LevelUp();

        Assert.AreEqual(5, player.Level);
        Assert.AreEqual(124, player.MaxHealth);
        Assert.AreEqual(124, player.CurrentHealth);
        Assert.AreEqual(240M, player.Inventory.Gold);
        Assert.AreEqual(55.4M, player.Inventory.Capacity);
        Assert.AreEqual(6M, player.Archetype.AttackBonus);
        Assert.AreEqual(4.8M, player.Archetype.MagicBonus);
        Assert.AreEqual(4M, player.Archetype.DefenseBonus);
        Assert.AreEqual(2M, player.Archetype.ResistanceBonus);
        Assert.AreEqual(8M, player.Archetype.Speed);
        Assert.AreEqual(13, player.Archetype.MaxResource);
        Assert.AreEqual(13, player.Archetype.CurrentResource);
        Assert.AreEqual(3, player.Archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_ArchetypeProgressionFails_PreservesPlayerStateAndEffects()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.CurrentHealth = 55;
        player.Archetype.UseResource(4);
        player.Archetype.MagicMultiplier = -1M;
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Charred), power: 2M, duration: 3);
        player.ActiveEffectManager.Register(effect);

        Assert.ThrowsException<ArgumentOutOfRangeException>(player.LevelUp);

        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(100, player.MaxHealth);
        Assert.AreEqual(55, player.CurrentHealth);
        Assert.AreEqual(100M, player.Inventory.Gold);
        Assert.AreEqual(36.2M, player.Inventory.Capacity);
        Assert.AreEqual(0M, player.Archetype.AttackBonus);
        Assert.AreEqual(0M, player.Archetype.MagicBonus);
        Assert.AreEqual(10, player.Archetype.MaxResource);
        Assert.AreEqual(6, player.Archetype.CurrentResource);
        Assert.AreSame(effect, player.ActiveEffectManager.ActiveEffects.Single());
    }
}