using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities.PlayerTests;

[TestClass]
public class PlayerAttackTests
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

    private static Weapon CreateWeapon(bool? statusEffectSucceeds = null)
    {
        Weapon weapon = statusEffectSucceeds.HasValue
            ? new TestWeapon(statusEffectSucceeds.Value)
            : new Weapon();

        weapon.Id = 7;
        weapon.Name = "Test Weapon";
        weapon.Value = 4.6M;
        weapon.RequiredLevel = 1;
        weapon.AttackPower = 12;
        weapon.Durability = 3;

        return weapon;
    }
    
    private class TestWeapon(bool statusEffectSucceeds) : Weapon
    {
        public override bool ApplyEquippedRuneStatusEffect()
        {
            return statusEffectSucceeds;
        }
    }

    private static ActiveEffect CreateCorruptedEffect(decimal power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: power,
            duration: 3);
    }
    
    private static Mock<ITargetable> CreateTargetMock(
        AttackResolutionResult result,
        ActiveEffectManager effectManager)
    {
        var targetMock = new Mock<ITargetable>();

        targetMock.Setup(t => t.ActiveEffectManager)
            .Returns(effectManager);

        targetMock.Setup(t => t.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns(result);

        return targetMock;
    }

    private static Mock<ITargetable> CreateOutgoingAttackTargetMock(Action<AttackDamage>? capture = null)
    {
        var targetMock = new Mock<ITargetable>();
        targetMock.Setup(t => t.ActiveEffectManager).Returns(new ActiveEffectManager());
        targetMock.Setup(t => t.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage attack) =>
            {
                capture?.Invoke(attack);

                // These tests inspect outgoing damage, not the target's mitigation.
                return new AttackResolutionResult(attack.StandardDamage, 0, attack.DamageType, attack.ElementalDamage, 0, attack.Element, false, false);
            });

        return targetMock;
    }

    private static ActiveEffect RegisterSupportEffect(Player player, StatType stat, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = $"Test {stat} {type}", StatAffected = stat, SupportEffect = type };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power: power, duration: 3, sourceSkill: skill);
        player.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static Weapon CreateWeaponWithRune(
        ElementType element,
        int tier,
        int power,
        bool statusEffectSucceeds = false,
        RarityLevel rarity = RarityLevel.Common)
    {
        var weaponRune = new WeaponRune
        {
            Id = 1,
            Name = $"Rune of {element}",
            Element = element,
            Power = power,
            Rarity = rarity,
            Duration = 3
        };

        var inventoryRune = new InventoryRune
        {
            InventoryId = 1,
            Rune = weaponRune,
            Tier = tier,
            Quantity = 1
        };

        var equippedRune = new EquippedRune
        {
            Id = 1,
            Tier = tier,
            InventoryRune = inventoryRune
        };

        inventoryRune.EquippedRunes.Add(equippedRune);

        var weapon = CreateWeapon(statusEffectSucceeds);
        weapon.EquipRune(equippedRune);

        return weapon;
    }
    
    private static (Player Player, Weapon Weapon) CreatePlayerWithEquippedRune(
        ElementType element,
        int tier,
        int power)
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(element, tier, power);
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        return (player, weapon);
    }
    
    [TestMethod]
    public void Attack_NullTarget_ThrowsArgumentNullException()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var originalDurability = weapon.Durability;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => player.Attack(null!));

        // Assert
        Assert.AreEqual(originalDurability, weapon.Durability);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
        Assert.IsTrue(weapon.IsEquipped());
    }

    // ── Basic Attack Tests ──

    [TestMethod]
    public void Attack_WithWeapon_AttacksTarget()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var oldDurability = weapon.Durability;
        var targetMock = CreateOutgoingAttackTargetMock();

        player.Attack(targetMock.Object);

        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("You attack with")));
        Assert.IsTrue(weapon.Durability < oldDurability);
    }

    [TestMethod]
    public void Attack_WithWeapon_RaisesResolvedBasicAttackEvent()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        var target = new Monster
        {
            Name = "Test monster",
            CurrentHealth = 100,
            MaxHealth = 100,
            DefensePower = 0,
            Resistance = 0,
            AggressionLevel = 0,
            DodgeChance = 0
        };
        Player? observedPlayer = null;
        ITargetable? observedTarget = null;
        AttackResolutionResult observedResult = null!;
        var observedHealthBefore = 0;
        player.BasicAttackResolved += (attacker, defender, result, healthBefore) =>
        {
            observedPlayer = attacker;
            observedTarget = defender;
            observedResult = result;
            observedHealthBefore = healthBefore;
        };

        var actualResult = player.Attack(target);

        Assert.AreSame(player, observedPlayer);
        Assert.AreSame(target, observedTarget);
        Assert.AreEqual(actualResult.FinalStandardDamage, observedResult.FinalStandardDamage);
        Assert.AreEqual(100, observedHealthBefore);
    }

    [TestMethod]
    public void Attack_WithoutWeapon_ThrowsException()
    {
        var player = CreatePlayer();

        var targetMock = CreateOutgoingAttackTargetMock();

        var ex = Assert.ThrowsException<EquipmentException>(() => player.Attack(targetMock.Object));

        StringAssert.Contains(ex.Message, "need to equip a weapon");
    }

    [TestMethod]
    public void Attack_WithWeapon_UsesUpDurability()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        weapon.Durability = 1;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var targetMock = CreateOutgoingAttackTargetMock();

        player.Attack(targetMock.Object);

        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("broke and can't be used")));
        Assert.IsFalse(weapon.IsEquipped());
    }

    // ── Attack: No Rune ──

    [TestMethod]
    public void Attack_WithoutRune_ElementalDamageIsZero()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(0M, capturedAttack.ElementalDamage);
        Assert.IsNull(capturedAttack.Element);
    }

    [TestMethod]
    public void Attack_WithoutRune_StandardDamageDealt()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(12M, capturedAttack.StandardDamage);
    }

    // ── Attack: Each Elemental Rune ──

    [TestMethod]
    public void Attack_WithFireRune_DealsFireElementalDamage()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(5M, capturedAttack.ElementalDamage);
        Assert.AreEqual(ElementType.Fire, capturedAttack.Element);
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire, 5)]
    [DataRow(ElementType.Lightning, 5)]
    [DataRow(ElementType.Ice, 5)]
    [DataRow(ElementType.Nature, 5)]
    [DataRow(ElementType.Radiance, 5)]
    [DataRow(ElementType.Abyssal, 5)]
    public void Attack_WithElementalRune_AllElements(ElementType element, int expectedDamage)
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(element, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)(expectedDamage), capturedAttack.ElementalDamage);
        Assert.AreEqual(element, capturedAttack.Element);
    }

    // ── Attack: Tier-Based Damage ──

    [TestMethod]
    public void Attack_Tier1Rune_DealsTierTimesPower()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(5M, capturedAttack.ElementalDamage);
    }

    [TestMethod]
    public void Attack_Tier2Rune_DealsTierTimesPower()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 2, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(10M, capturedAttack.ElementalDamage);
    }

    [TestMethod]
    public void Attack_Tier3Rune_DealsTierTimesPower()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 3, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(15M, capturedAttack.ElementalDamage);
    }

    [DataTestMethod]
    [DataRow(1, 3, 3)]
    [DataRow(2, 3, 6)]
    [DataRow(3, 3, 9)]
    [DataRow(4, 3, 12)]
    [DataRow(5, 3, 15)]
    public void Attack_TierScaling_ElementalDamageScales(int tier, int power, int expectedDamage)
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: tier, power: power);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)(expectedDamage), capturedAttack.ElementalDamage);
    }

    // ── Attack: Combined Standard + Elemental ──

    [TestMethod]
    public void Attack_WithRune_BothStandardAndElementalDamage()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(12M, capturedAttack.StandardDamage);
        Assert.AreEqual(5M, capturedAttack.ElementalDamage);
    }

    // ── Attack: Dodge with Rune ──

    [TestMethod]
    public void Attack_WithRune_PassesBothDamageComponentsToTarget()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(12M, capturedAttack.StandardDamage);
        Assert.AreEqual(5M, capturedAttack.ElementalDamage);
        Assert.AreEqual(ElementType.Fire, capturedAttack.Element);
    }

    // ── Attack: Action Items with Rune ──

    [TestMethod]
    public void Attack_WithRune_ActionItemShowsElementalDamage()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var targetMock = CreateOutgoingAttackTargetMock();

        player.Attack(targetMock.Object);

        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("primordial energy")));
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("5 points of Fire")));
    }

    [TestMethod]
    public void Attack_WithoutRune_ActionItemDoesNotShowElementalDamage()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var targetMock = CreateOutgoingAttackTargetMock();

        player.Attack(targetMock.Object);

        Assert.IsFalse(player.ActionItems.Values.Any(a => a.Contains("primordial energy")));
    }

    // ── Attack: Magical Archetype with Rune ──

    [TestMethod]
    public void Attack_MagicalArchetype_WithRune_DealsElementalDamage()
    {
        var player = CreatePlayer(ArchetypeType.Magical);
        player.Archetype.AttackBonus = 2M;
        player.Archetype.MagicBonus = 4.75M;

        var weapon = CreateWeaponWithRune(ElementType.Ice, tier: 2, power: 4);
        weapon.RequiredLevel = player.Level;
        weapon.DamageType = DamageType.Magical;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(16.75M, capturedAttack.StandardDamage);
        Assert.AreEqual(8M, capturedAttack.ElementalDamage);
        Assert.AreEqual(ElementType.Ice, capturedAttack.Element);
        Assert.AreEqual(DamageType.Magical, capturedAttack.DamageType);
    }
    
    [TestMethod]
    public void Attack_WithCorruptedEffect_ReducesBothDamageComponents()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        player.ActiveEffectManager.Register(
            CreateCorruptedEffect(power: 3));

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)(weapon.AttackPower - 3), capturedAttack.StandardDamage);
        Assert.AreEqual(2M, capturedAttack.ElementalDamage);
        Assert.AreEqual(ElementType.Fire, capturedAttack.Element);
    }
    
    [TestMethod]
    public void Attack_WithCorruptedEffect_ElementalDamageReducedToZero()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        player.ActiveEffectManager.Register(
            CreateCorruptedEffect(power: 5));

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)(weapon.AttackPower - 5), capturedAttack.StandardDamage);
        Assert.AreEqual(0M, capturedAttack.ElementalDamage);
        Assert.IsNull(capturedAttack.Element);
    }
    
    [TestMethod]
    public void Attack_WithCorruptedEffect_ReducesBothComponentsToZero_ThrowsAttackException()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        player.ActiveEffectManager.Register(
            CreateCorruptedEffect(power: weapon.AttackPower));

        var targetMock = CreateOutgoingAttackTargetMock();
        var originalDurability = weapon.Durability;
        var originalActionCount = player.ActionItems.Count;
        var eventCount = 0;
        player.BasicAttackResolved += (_, _, _, _) => eventCount++;

        Assert.ThrowsException<AttackException>(
            () => player.Attack(targetMock.Object));

        targetMock.Verify(
            t => t.TakeDamage(It.IsAny<AttackDamage>()),
            Times.Never);
        Assert.AreEqual(originalDurability, weapon.Durability);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
        Assert.AreEqual(0, eventCount);
    }
    
    [TestMethod]
    public void Attack_WithCorruptedEffect_StandardDamageReducedToZero()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 3, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        player.ActiveEffectManager.Register(
            CreateCorruptedEffect(power: weapon.AttackPower));

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(0M, capturedAttack.StandardDamage);
        Assert.AreEqual(3M, capturedAttack.ElementalDamage);
    }
    
    [TestMethod]
    public void Attack_AfterCorruptedRemoval_RestoresOriginalDamage()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5);
        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effect = CreateCorruptedEffect(power: 3);
        player.ActiveEffectManager.Register(effect);

        player.ActiveEffectManager.RemoveById(effect.EffectId);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)(weapon.AttackPower), capturedAttack.StandardDamage);
        Assert.AreEqual(5M, capturedAttack.ElementalDamage);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_RegistersDamageOverTime()
    {
        var (player, _) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier: 1, power: 5);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effects = effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime);

        Assert.AreEqual(1, effects.Count);
    }
    
    [DataTestMethod]
    [DataRow(1, 1, 1)]
    [DataRow(3, 1, 2)]
    [DataRow(5, 1, 3)]
    [DataRow(5, 2, 5)]
    [DataRow(5, 3, 8)]
    [DataRow(10, 3, 15)]
    public void Attack_ElementalRuneHit_UsesExpectedDoTPower(
        int power,
        int tier,
        int expectedDoTPower)
    {
        var (player, _) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier, power);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                power * tier, power * tier, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Single();

        Assert.AreEqual((decimal)expectedDoTPower, effect.Power);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_UsesRuneDuration()
    {
        var (player, weapon) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier: 1, power: 5);

        ((WeaponRune)weapon.EquippedRune!.InventoryRune.Rune).Duration = 5;

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Single();

        Assert.AreEqual(5, effect.Duration);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_UsesRuneElement()
    {
        var (player, _) = CreatePlayerWithEquippedRune(
            ElementType.Ice, tier: 1, power: 5);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, ElementType.Ice,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Single();

        Assert.AreEqual(
            new ElementalDamageOverTimeEffectKey(ElementType.Ice),
            effect.EffectIdentityKey);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_SetsSourceCasterAndRune()
    {
        var (player, weapon) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier: 2, power: 5);

        var rune = weapon.GetEquippedRune();
        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                10, 10, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Single();

        Assert.AreSame(player, effect.SourceCaster);
        Assert.AreSame(rune, effect.SourceRune);
    }
    
    [TestMethod]
    public void Attack_DodgedElementalAttack_DoesNotRegisterEffects()
    {
        var (player, _) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier: 1, power: 5);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 0, DamageType.Martial,
                5, 0, ElementType.Fire,
                true, false),
            effectManager);

        player.Attack(targetMock.Object);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Count);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Count);
    }

    [TestMethod]
    public void Attack_NegatedElementalDamage_DoesNotRegisterEffects()
    {
        var (player, _) = CreatePlayerWithEquippedRune(
            ElementType.Fire, tier: 1, power: 5);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 0, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Count);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Count);
    }
    
    [TestMethod]
    public void Attack_WithoutEquippedRune_DoesNotRegisterElementalEffects()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon();
        weapon.RequiredLevel = player.Level;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                0, 0, null,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Count);

        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Count);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_StatusChanceSucceeds_DoesNotPreventDamageOverTime()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier: 1,
            power: 5,
            statusEffectSucceeds: true);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        Assert.AreEqual(1, effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Count);
        Assert.AreEqual(1, effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Count);
    }

    [TestMethod]
    public void Attack_ElementalRuneHit_StatusChanceFails_StillRegistersDamageOverTime()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier: 1,
            power: 5,
            statusEffectSucceeds: false);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        Assert.AreEqual(1, effectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime).Count);
        Assert.AreEqual(0, effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Count);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_StatusChanceSucceeds_RegistersStatusEffect()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier: 2,
            power: 5,
            statusEffectSucceeds: true);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                10, 10, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effects = effectManager.GetByType(
            ActiveEffectType.ElementalStatus);

        Assert.AreEqual(1, effects.Count);
    }
    
    [DataTestMethod]
    [DataRow(RarityLevel.Common, 1, 1)]
    [DataRow(RarityLevel.Common, 3, 3)]
    [DataRow(RarityLevel.Uncommon, 1, 2)]
    [DataRow(RarityLevel.Rare, 2, 4)]
    [DataRow(RarityLevel.Epic, 3, 6)]
    [DataRow(RarityLevel.Legendary, 2, 6)]
    [DataRow(RarityLevel.Mythic, 3, 8)]
    public void Attack_ElementalRuneHit_StatusEffectUsesRarityAndTierPower(
        RarityLevel rarity,
        int tier,
        int expectedPower)
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier,
            power: 5,
            statusEffectSucceeds: true,
            rarity: rarity);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var elementalDamage = 5 * tier;
        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                elementalDamage, elementalDamage, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Single();

        Assert.AreEqual((decimal)expectedPower, effect.Power);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_StatusEffectUsesRuneDuration()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier: 2,
            power: 5,
            statusEffectSucceeds: true);

        weapon.RequiredLevel = player.Level;
        ((WeaponRune)weapon.EquippedRune!.InventoryRune.Rune).Duration = 5;

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                10, 10, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Single();

        Assert.AreEqual(5, effect.Duration);
    }
    
    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementalStatusEffectType.Charred)]
    [DataRow(ElementType.Lightning, ElementalStatusEffectType.Shocked)]
    [DataRow(ElementType.Ice, ElementalStatusEffectType.Frozen)]
    [DataRow(ElementType.Nature, ElementalStatusEffectType.Snared)]
    [DataRow(ElementType.Radiance, ElementalStatusEffectType.Blinded)]
    [DataRow(ElementType.Abyssal, ElementalStatusEffectType.Corrupted)]
    public void Attack_ElementalRuneHit_StatusEffectUsesRuneElement(
        ElementType element,
        ElementalStatusEffectType expectedStatus)
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            element,
            tier: 1,
            power: 5,
            statusEffectSucceeds: true);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                5, 5, element,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Single();

        Assert.AreEqual(
            new ElementalStatusEffectKey(expectedStatus),
            effect.EffectIdentityKey);
    }
    
    [TestMethod]
    public void Attack_ElementalRuneHit_StatusEffectSetsSourceCasterAndRune()
    {
        var player = CreatePlayer();
        var weapon = CreateWeaponWithRune(
            ElementType.Fire,
            tier: 2,
            power: 5,
            statusEffectSucceeds: true);

        weapon.RequiredLevel = player.Level;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var rune = weapon.GetEquippedRune();
        var effectManager = new ActiveEffectManager();

        var targetMock = CreateTargetMock(
            new AttackResolutionResult(
                12, 12, DamageType.Martial,
                10, 10, ElementType.Fire,
                false, false),
            effectManager);

        player.Attack(targetMock.Object);

        var effect = effectManager.GetByType(
            ActiveEffectType.ElementalStatus).Single();

        Assert.AreSame(player, effect.SourceCaster);
        Assert.AreSame(rune, effect.SourceRune);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 14.5)]
    [DataRow(ArchetypeType.Martial, DamageType.Hybrid, 14.5)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 19.25)]
    [DataRow(ArchetypeType.Magical, DamageType.Hybrid, 19.25)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Martial, 14.5)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Magical, 19.25)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Hybrid, 16.875)]
    public void Attack_CompatibleArchetypeAndWeapon_UsesCorrectOffensiveStat(ArchetypeType archetypeType, DamageType damageType, double expectedDamage)
    {
        var player = CreatePlayer(archetypeType);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 7.25M;
        var weapon = CreateWeapon();
        weapon.DamageType = damageType;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        var result = player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)expectedDamage, capturedAttack.StandardDamage);
        Assert.AreEqual(damageType, capturedAttack.DamageType);
        Assert.AreEqual(0M, capturedAttack.ElementalDamage);
        Assert.IsNull(capturedAttack.Element);
        Assert.AreEqual((decimal)expectedDamage, result.IncomingStandardDamage);
        Assert.AreEqual(damageType, result.StandardDamageType);
        Assert.AreEqual(2, weapon.Durability);
        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Hybrid, 18.0)]
    [DataRow(ArchetypeType.Magical, DamageType.Hybrid, 15.0)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Martial, 18.0)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Magical, 15.0)]
    [DataRow(ArchetypeType.Hybrid, DamageType.Hybrid, 16.5)]
    public void Attack_SupportBuffAndDebuff_UseEffectiveOffensiveStats(ArchetypeType archetypeType, DamageType damageType, double expectedDamage)
    {
        var player = CreatePlayer(archetypeType);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 7.25M;
        var weapon = CreateWeapon();
        weapon.DamageType = damageType;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        RegisterSupportEffect(player, StatType.Attack, SupportEffectType.Boost, 3.5M);
        RegisterSupportEffect(player, StatType.Magic, SupportEffectType.Reduce, 4.25M);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual((decimal)expectedDamage, capturedAttack.StandardDamage);
        Assert.AreEqual(damageType, capturedAttack.DamageType);
        Assert.AreEqual(0M, capturedAttack.ElementalDamage);
        Assert.AreEqual(2.5M, player.Archetype.AttackBonus);
        Assert.AreEqual(7.25M, player.Archetype.MagicBonus);
    }

    [TestMethod]
    public void Attack_HybridWeaponWithRuneAndCorruption_PreservesFractionalDamage()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 7.25M;
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 2, power: 5);
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        RegisterSupportEffect(player, StatType.Attack, SupportEffectType.Boost, 3.5M);
        RegisterSupportEffect(player, StatType.Magic, SupportEffectType.Reduce, 4.25M);
        player.ActiveEffectManager.Register(CreateCorruptedEffect(2.25M));

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(14.25M, capturedAttack.StandardDamage); // (18 + 15) / 2 - 2.25
        Assert.AreEqual(7.75M, capturedAttack.ElementalDamage); // 10 - 2.25
        Assert.AreEqual(DamageType.Hybrid, capturedAttack.DamageType);
        Assert.AreEqual(ElementType.Fire, capturedAttack.Element);
    }

    [TestMethod]
    public void Attack_HybridWeapon_RemovingSupportEffectRestoresDamage()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 7.25M;
        var weapon = CreateWeapon();
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        var effect = RegisterSupportEffect(player, StatType.Magic, SupportEffectType.Boost, 4.5M);

        AttackDamage? capturedAttack = null;
        var targetMock = CreateOutgoingAttackTargetMock(a => capturedAttack = a);

        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(19.125M, capturedAttack.StandardDamage);

        player.ActiveEffectManager.RemoveById(effect.EffectId);
        player.Attack(targetMock.Object);

        Assert.IsNotNull(capturedAttack);
        Assert.AreEqual(16.875M, capturedAttack.StandardDamage);
        Assert.AreEqual(1, weapon.Durability);
        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Exactly(2));
    }

    [TestMethod]
    public void Attack_HybridWeapon_DecimalDamageIsRoundedOnlyAfterMitigation()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        player.Archetype.AttackBonus = 2.5M;
        player.Archetype.MagicBonus = 7.25M;
        var weapon = CreateWeapon();
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var monster = new Monster
        {
            Name = "Test Monster",
            CurrentHealth = 100,
            MaxHealth = 100,
            DefensePower = 4.5M,
            Resistance = 2M,
            AggressionLevel = 0M,
            DodgeChance = 0M
        };

        var result = player.Attack(monster);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(16.875M, result.IncomingStandardDamage);
        Assert.AreEqual(DamageType.Hybrid, result.StandardDamageType);
        Assert.AreEqual(15, result.FinalStandardDamage); // 16.875 - (4.5 * 0.5) = 14.625
        Assert.AreEqual(85, monster.CurrentHealth);
        Assert.AreEqual(2, weapon.Durability);
    }

    [TestMethod]
    public void Attack_NoStandardOrElementalPower_ThrowsWithoutConsumingDurability()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        var weapon = CreateWeapon();
        weapon.AttackPower = 0;
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        player.ClearActionItems();
        var targetMock = CreateOutgoingAttackTargetMock();
        var eventCount = 0;
        player.BasicAttackResolved += (_, _, _, _) => eventCount++;

        Assert.ThrowsException<AttackException>(() => player.Attack(targetMock.Object));

        Assert.AreEqual(3, weapon.Durability);
        Assert.AreEqual(0, player.ActionItems.Count);
        Assert.AreEqual(0, eventCount);
        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Never);
    }

    [TestMethod]
    public void Attack_DodgedAttack_ReturnsResolutionAndStillConsumesDurability()
    {
        var player = CreatePlayer(ArchetypeType.Hybrid);
        var weapon = CreateWeaponWithRune(ElementType.Fire, tier: 1, power: 5, statusEffectSucceeds: true);
        weapon.DamageType = DamageType.Hybrid;
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        var effects = new ActiveEffectManager();
        var dodgedResult = new AttackResolutionResult(12M, 0, DamageType.Hybrid, 5M, 0, ElementType.Fire, true, false);
        var targetMock = CreateTargetMock(dodgedResult, effects);
        var eventCount = 0;
        AttackResolutionResult? receivedResult = null;
        player.BasicAttackResolved += (_, _, result, _) =>
        {
            eventCount++;
            receivedResult = result;
        };

        var actualResult = player.Attack(targetMock.Object);

        Assert.AreSame(dodgedResult, actualResult);
        Assert.AreSame(dodgedResult, receivedResult);
        Assert.AreEqual(1, eventCount);
        Assert.AreEqual(2, weapon.Durability);
        Assert.AreEqual(0, effects.ActiveEffects.Count);
        targetMock.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
    }
}