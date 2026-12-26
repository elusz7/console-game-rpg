using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities.PlayerTests;

[TestClass]
public class PlayerGetStatTests
{
    private static Player CreatePlayer(ArchetypeType type = ArchetypeType.Martial)
    {
        var player = new Player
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

        player.Archetype = archetype;
        player.Inventory = inventory;
        inventory.Player = player;

        return player;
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
    public void GetStat_ReturnsCorrectStat()
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = 10;

        var attack = player.GetStat(StatType.Attack);

        Assert.AreEqual(10M, attack);
    }

    [TestMethod]
    public void GetStat_InvalidStat_Throws()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<StatTypeException>(() => player.GetStat((StatType)999));
    }

    [TestMethod]
    public void GetStat_Attack_IncludesWeaponAndArchetypeBonus()
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = 5;

        var weapon = CreateWeapon();
        weapon.AttackPower = 12;
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        Assert.AreEqual(17M, player.GetStat(StatType.Attack));
    }

    [TestMethod]
    public void GetStat_Magic_IncludesWeaponAndArchetypeBonus()
    {
        var player = CreatePlayer();
        player.Archetype.MagicBonus = 4;

        var weapon = CreateWeapon();
        weapon.AttackPower = 12;
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        Assert.AreEqual(16M, player.GetStat(StatType.Magic));
    }

    [TestMethod]
    public void GetStat_Defense_UsesHighestArmorAndQuarterOfRemainingArmor()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 3;

        var headArmor = CreateArmor();
        headArmor.DefensePower = 10;
        headArmor.RequiredLevel = player.Level;

        var chestArmor = CreateArmor();
        chestArmor.DefensePower = 20;
        chestArmor.ArmorType = ArmorType.Chest;
        chestArmor.RequiredLevel = player.Level;

        player.Inventory.AddItem(headArmor);
        player.Inventory.AddItem(chestArmor);

        player.Equip(headArmor);
        player.Equip(chestArmor);

        Assert.AreEqual(25.5M, player.GetStat(StatType.Defense)); // 3 + 20 + (10 * 0.25)
    }

    [TestMethod]
    public void GetStat_Resistance_UsesHighestArmorAndQuarterOfRemainingArmor()
    {
        var player = CreatePlayer();
        player.Archetype.ResistanceBonus = 2;

        var headArmor = CreateArmor();
        headArmor.Resistance = 8;
        headArmor.RequiredLevel = player.Level;

        var chestArmor = CreateArmor();
        chestArmor.Resistance = 18;
        chestArmor.ArmorType = ArmorType.Chest;
        chestArmor.RequiredLevel = player.Level;

        player.Inventory.AddItem(headArmor);
        player.Inventory.AddItem(chestArmor);

        player.Equip(headArmor);
        player.Equip(chestArmor);

        Assert.AreEqual(22M, player.GetStat(StatType.Resistance)); // 2 + 18 + (8 * 0.25)
    }

    [TestMethod]
    public void GetStat_WithoutEquipment_ReturnsArchetypeBonus()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 5;
        player.Archetype.ResistanceBonus = 3;
        player.Archetype.AttackBonus = 7;
        player.Archetype.MagicBonus = 4;

        Assert.AreEqual(5M, player.GetStat(StatType.Defense));
        Assert.AreEqual(3M, player.GetStat(StatType.Resistance));
        Assert.AreEqual(7M, player.GetStat(StatType.Attack));
        Assert.AreEqual(4M, player.GetStat(StatType.Magic));
    }
    
    [TestMethod]
    public void GetStat_Charred_ReducesDefense()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 10;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 4,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, player.GetStat(StatType.Defense));
    }
    
    [TestMethod]
    public void GetStat_Shocked_ReducesResistance()
    {
        var player = CreatePlayer();
        player.Archetype.ResistanceBonus = 10;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Shocked),
            power: 4,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, player.GetStat(StatType.Resistance));
    }
    
    [TestMethod]
    public void GetStat_Snared_ReducesSpeed()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 10;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Snared),
            power: 4,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, player.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetStat_ActiveEffectCannotReduceStatBelowZero()
    {
        var player = CreatePlayer();
        player.Archetype.ResistanceBonus = 2;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Shocked),
            power: 5,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(0M, player.GetStat(StatType.Resistance));
    }
    
    [TestMethod]
    public void GetStat_Charred_CombinesWithSupportStatModifier()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 10;

        var skill = CreateSupportSkill(StatType.Defense, SupportEffectType.Reduce);

        var supportEffect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill), // Unique identity key
            power: 2,
            duration: 3,
            sourceSkill: skill);

        player.ActiveEffectManager.Register(supportEffect);

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 3,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(5M, player.GetStat(StatType.Defense));
    }
    
    [TestMethod]
    public void GetStat_AfterRemovingCharred_UsesUpdatedDefense()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 10;

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 4,
            duration: 3);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, player.GetStat(StatType.Defense));

        player.ActiveEffectManager.RemoveById(effect.EffectId);

        Assert.AreEqual(10M, player.GetStat(StatType.Defense));
    }
    
    [TestMethod]
    public void GetStat_NoActiveEffects_PreservesBaseStatCalculations()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 5;
        player.Archetype.ResistanceBonus = 3;
        player.Archetype.Speed = 8;

        Assert.AreEqual(5M, player.GetStat(StatType.Defense));
        Assert.AreEqual(3M, player.GetStat(StatType.Resistance));
        Assert.AreEqual(8M, player.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetStat_Attack_CombinesWeaponArchetypeAndSupportModifier()
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = 5;

        var weapon = CreateWeapon();
        weapon.AttackPower = 12;
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var skill = CreateSupportSkill(StatType.Attack, SupportEffectType.Boost);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 4,
            duration: 3,
            sourceSkill: skill);

        player.ActiveEffectManager.Register(effect);

        Assert.AreEqual(21M, player.GetStat(StatType.Attack));
    }
    
    [TestMethod]
    public void GetStat_SupportBoostAndReduction_Combine()
    {
        // Arrange
        var player = CreatePlayer();
        player.Archetype.Speed = 10;

        var boostSkill = CreateSupportSkill(StatType.Speed, SupportEffectType.Boost);
        var boost = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(boostSkill),
            power: 5,
            duration: 3,
            sourceSkill: boostSkill);

        var reductionSkill = CreateSupportSkill(StatType.Speed, SupportEffectType.Reduce);
        var reduction = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(reductionSkill),
            power: 3,
            duration: 3,
            sourceSkill: reductionSkill);

        player.ActiveEffectManager.Register(boost);
        player.ActiveEffectManager.Register(reduction);

        // Act
        var result = player.GetStat(StatType.Speed);

        // Assert
        Assert.AreEqual(12M, result); // 10 + 5 - 3
    }

    private static ActiveEffect RegisterSupportEffect(Player player, StatType stat, SupportEffectType type, decimal power)
    {
        var skill = CreateSupportSkill(stat, type);
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power: power, duration: 3, sourceSkill: skill);
        player.ActiveEffectManager.Register(effect);
        return effect;
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void GetStat_HybridArchetype_WeaponContributesToAttackAndMagic(DamageType damageType)
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.Archetype.AttackBonus = 2.75M;
        player.Archetype.MagicBonus = 4.25M;
        var weapon = CreateWeapon();
        weapon.DamageType = damageType;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        Assert.AreEqual(14.75M, player.GetBaseStat(StatType.Attack));
        Assert.AreEqual(16.25M, player.GetBaseStat(StatType.Magic));
        Assert.AreEqual(14.75M, player.GetStat(StatType.Attack));
        Assert.AreEqual(16.25M, player.GetStat(StatType.Magic));
    }

    [TestMethod]
    public void GetStat_HybridArchetype_AttackBuffDoesNotIncreaseMagic()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 4.75M;
        var weapon = CreateWeapon();
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        RegisterSupportEffect(player, StatType.Attack, SupportEffectType.Boost, 3.25M);

        Assert.AreEqual(17.75M, player.GetStat(StatType.Attack));
        Assert.AreEqual(16.75M, player.GetStat(StatType.Magic));
        Assert.AreEqual(14.5M, player.GetBaseStat(StatType.Attack));
    }

    [TestMethod]
    public void GetStat_FourArmorSlots_UsesIndependentHighestDefenseAndResistance()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 3.5M;
        player.Archetype.ResistanceBonus = 2.25M;

        var armorStats = new[]
        {
            (ArmorType.Head, 20, 3),
            (ArmorType.Chest, 10, 8),
            (ArmorType.Arms, 6, 18),
            (ArmorType.Legs, 4, 7)
        };

        foreach (var (slot, defense, resistance) in armorStats)
        {
            var armor = CreateArmor();
            armor.ArmorType = slot;
            armor.DefensePower = defense;
            armor.Resistance = resistance;
            player.Inventory.AddItem(armor);
            player.Equip(armor);
        }

        Assert.AreEqual(28.5M, player.GetStat(StatType.Defense)); // 3.5 + 20 + (10 + 6 + 4) * 0.25
        Assert.AreEqual(24.75M, player.GetStat(StatType.Resistance)); // 2.25 + 18 + (3 + 8 + 7) * 0.25
    }

    [TestMethod]
    public void GetStat_ArmorValuesTie_OnlyOnePieceReceivesFullContribution()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 1.25M;
        var head = CreateArmor();
        head.DefensePower = 16;
        var chest = CreateArmor();
        chest.ArmorType = ArmorType.Chest;
        chest.DefensePower = 16;
        player.Inventory.AddItem(head);
        player.Inventory.AddItem(chest);
        player.Equip(head);
        player.Equip(chest);

        Assert.AreEqual(21.25M, player.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_UnequipHighestArmor_NextHighestContributesFully()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 2.5M;
        var head = CreateArmor();
        head.DefensePower = 20;
        var chest = CreateArmor();
        chest.ArmorType = ArmorType.Chest;
        chest.DefensePower = 12;
        var arms = CreateArmor();
        arms.ArmorType = ArmorType.Arms;
        arms.DefensePower = 6;
        player.Inventory.AddItem(head);
        player.Inventory.AddItem(chest);
        player.Inventory.AddItem(arms);
        player.Equip(head);
        player.Equip(chest);
        player.Equip(arms);

        Assert.AreEqual(27M, player.GetStat(StatType.Defense));

        player.Unequip(head);

        Assert.AreEqual(16M, player.GetStat(StatType.Defense));
        Assert.IsTrue(player.Inventory.Items.Contains(head));
    }

    [TestMethod]
    public void GetStat_ArmorInInventoryButNotEquipped_DoesNotContribute()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 2.5M;
        player.Archetype.ResistanceBonus = 3.25M;
        var equippedArmor = CreateArmor();
        equippedArmor.DefensePower = 8;
        equippedArmor.Resistance = 6;
        var unequippedArmor = CreateArmor();
        unequippedArmor.ArmorType = ArmorType.Chest;
        unequippedArmor.DefensePower = 50;
        unequippedArmor.Resistance = 40;
        player.Inventory.AddItem(equippedArmor);
        player.Inventory.AddItem(unequippedArmor);
        player.Equip(equippedArmor);

        Assert.AreEqual(10.5M, player.GetStat(StatType.Defense));
        Assert.AreEqual(9.25M, player.GetStat(StatType.Resistance));
    }

    [TestMethod]
    public void GetBaseStat_ActiveEffects_DoNotModifyArchetypeOrEquipmentContribution()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 4.25M;
        var armor = CreateArmor();
        armor.DefensePower = 12;
        player.Inventory.AddItem(armor);
        player.Equip(armor);
        RegisterSupportEffect(player, StatType.Defense, SupportEffectType.Boost, 3.5M);
        var charred = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Charred), power: 2.25M, duration: 3);
        player.ActiveEffectManager.Register(charred);

        Assert.AreEqual(16.25M, player.GetBaseStat(StatType.Defense));
        Assert.AreEqual(17.5M, player.GetStat(StatType.Defense));
        Assert.AreEqual(4.25M, player.Archetype.DefenseBonus);
        Assert.AreEqual(12, armor.DefensePower);
    }

    [TestMethod]
    public void GetBaseStat_InvalidStat_Throws()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<StatTypeException>(() => player.GetBaseStat((StatType)999));
    }

    [DataTestMethod]
    [DataRow(63)]
    [DataRow(0)]
    [DataRow(-5)]
    public void GetStat_Health_ReturnsActualCurrentHealthRegardlessOfStatModifiers(int health)
    {
        var player = CreatePlayer();
        player.CurrentHealth = health;
        RegisterSupportEffect(player, StatType.Health, SupportEffectType.Boost, 20M);

        Assert.AreEqual((decimal)health, player.GetBaseStat(StatType.Health));
        Assert.AreEqual((decimal)health, player.GetStat(StatType.Health));
        Assert.AreEqual(100, player.MaxHealth);
        Assert.AreEqual(health, player.CurrentHealth);
    }

    [TestMethod]
    public void GetStat_NegativeBaseStat_ClampsToZero()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = -2.75M;
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Boost, 5M);

        Assert.AreEqual(-2.75M, player.GetBaseStat(StatType.Speed));
        Assert.AreEqual(0M, player.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_ZeroBaseStat_CannotBeIncreasedBySupportBoost()
    {
        var player = CreatePlayer();
        RegisterSupportEffect(player, StatType.Magic, SupportEffectType.Boost, 10M);

        Assert.AreEqual(0M, player.GetBaseStat(StatType.Magic));
        Assert.AreEqual(0M, player.GetStat(StatType.Magic));
    }

    [TestMethod]
    public void GetStat_StackedSupportBoosts_CapAtOneHundredPercentOfBaseStat()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 12.5M;
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Boost, 8M);
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Boost, 9M);

        Assert.AreEqual(12.5M, player.GetBaseStat(StatType.Speed));
        Assert.AreEqual(25M, player.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_StackedSupportReductions_CapAtSixtyPercentOfBaseStat()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 12.5M;
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Reduce, 5M);
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Reduce, 6M);

        Assert.AreEqual(12.5M, player.GetBaseStat(StatType.Speed));
        Assert.AreEqual(5M, player.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_SupportBoostAndReductionCaps_AreAppliedIndependently()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 12.5M;
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Boost, 20M);
        RegisterSupportEffect(player, StatType.Speed, SupportEffectType.Reduce, 15M);

        Assert.AreEqual(17.5M, player.GetStat(StatType.Speed)); // 12.5 + 12.5 - 7.5
    }

    [TestMethod]
    public void GetStat_SupportCap_RecalculatesWhenWeaponIsUnequipped()
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = 4.5M;
        var weapon = CreateWeapon();
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        RegisterSupportEffect(player, StatType.Attack, SupportEffectType.Boost, 20M);

        Assert.AreEqual(33M, player.GetStat(StatType.Attack));

        player.Unequip(weapon);

        Assert.AreEqual(4.5M, player.GetBaseStat(StatType.Attack));
        Assert.AreEqual(9M, player.GetStat(StatType.Attack));
    }

    [TestMethod]
    public void GetStat_RemovingSupportEffect_RestoresUnmodifiedStat()
    {
        var player = CreatePlayer();
        player.Archetype.MagicBonus = 7.5M;
        var effect = RegisterSupportEffect(player, StatType.Magic, SupportEffectType.Boost, 2.75M);

        Assert.AreEqual(10.25M, player.GetStat(StatType.Magic));

        player.ActiveEffectManager.RemoveById(effect.EffectId);

        Assert.AreEqual(7.5M, player.GetStat(StatType.Magic));
    }
}