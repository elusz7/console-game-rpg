using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Runes;
using Moq;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.PlayerTests;

[TestClass]
public class PlayerTakeDamageTests
{
    private static Player CreatePlayer(double dodgeRoll = 0.99)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(dodgeRoll);
        var player = new Player(random.Object)
        {
            CurrentHealth = 100,
            MaxHealth = 100,
            DodgeChance = 0
        };

        var archetype = new Archetype(10)
        {
            Name = "Test",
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

    private static ActiveEffect CreateBlindedEffect(int power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Blinded),
            power: power,
            duration: 3);
    }

    [TestMethod]
    public void TakeDamage_ActionLogShowsRemainingHealth()
    {
        // Arrange
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var attack = new AttackDamage(
            10,
            DamageType.Martial,
            0,
            null);

        // Act
        var result = player.TakeDamage(attack);

        // Assert
        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(90, player.CurrentHealth);

        Assert.IsTrue(player.ActionItems.Values.Any(
            action => action.Contains(
                "You've taken 10 damage! [90 / 100]")));
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_ReducesHealth()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(90, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("You've taken")));
    }

    [TestMethod]
    public void TakeDamage_Martial_WithArmor_UsesUpDurability()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var armor = CreateArmor();
        armor.Durability = 1;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("broke and can't be used")));
        Assert.IsFalse(armor.IsEquipped());
    }

    [TestMethod]
    public void TakeDamage_Magical_WithArmor_UsesUpDurability()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.ResistanceBonus = 0;

        var armor = CreateArmor();
        armor.Durability = 1;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        player.TakeDamage(attack);

        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("broke and can't be used")));
        Assert.IsFalse(armor.IsEquipped());
    }

    [TestMethod]
    public void TakeDamage_Martial_ArmorHasNoDefense_ArmorNotUsed()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var armor = CreateArmor();
        armor.DefensePower = 0;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        var oldDurability = armor.Durability;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(armor.Durability, oldDurability);
    }

    [TestMethod]
    public void TakeDamage_Magical_ArmorHasNoResistance_ArmorNotUsed()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.ResistanceBonus = 0;

        var armor = CreateArmor();
        armor.Resistance = 0;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        var oldDurability = armor.Durability;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(armor.Durability, oldDurability);
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_ReducesHealth()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.ResistanceBonus = 0;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(90, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("You've taken")));
    }

    [TestMethod]
    public void TakeDamage_HealthBelowZero_ReturnsTargetDied()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 0;

        var attack = new AttackDamage(250, DamageType.Magical, 0, null);

        var result = player.TakeDamage(attack);

        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void TakeDamage_Blinded_StandardDamageOnly_AppliesEntireBonusToStandard()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        // Blinded bonus 5 added to standard 10 = 15, defense 0, so 15 damage taken
        Assert.AreEqual(85, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_ElementalDamageOnly_AppliesEntireBonusToElemental()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);

        var attack = new AttackDamage(0, DamageType.Martial, 8, ElementType.Fire);
        player.TakeDamage(attack);

        // Blinded bonus 5 added entirely to elemental damage: 8 + 5 = 13.
        // No matching armor resilience, so 13 damage taken.
        Assert.AreEqual(87, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_CombinedDamage_EvenBonus_SplitsEvenly()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(6);
        player.ActiveEffectManager.Register(blindedEffect);

        var attack = new AttackDamage(10, DamageType.Martial, 8, ElementType.Fire);
        player.TakeDamage(attack);

        // Blinded bonus 6 split: standard = 3, elemental = 3
        // Standard: 10 + 3 = 13, defense 0 = 13; Elemental: 8 + 3 = 11, no armor resilience = 11
        // Total: 13 + 11 = 24 damage taken
        Assert.AreEqual(76, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_CombinedDamage_OddBonus_SplitsFractionallyBeforeRounding()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);

        var attack = new AttackDamage(10, DamageType.Martial, 8, ElementType.Fire);
        var result = player.TakeDamage(attack);

        // Each component receives 2.5; then 12.5 and 10.5 round to 13 and 11.
        Assert.AreEqual(12.5M, result.IncomingStandardDamage);
        Assert.AreEqual(10.5M, result.IncomingElementalDamage);
        Assert.AreEqual(13, result.FinalStandardDamage);
        Assert.AreEqual(11, result.FinalElementalDamage);
        Assert.AreEqual(76, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_StandardDamage_AppliesDefenseAfterBonus()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 8;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        // Blinded bonus 5 added to standard 10 = 15, then defense 8 applied: max(1, 15-8) = 7
        Assert.AreEqual(93, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_ElementalDamage_AppliesResilienceAfterBonus()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);

        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);
        player.AddRune(new ArmorRune { Id = 10, Name = "Fire Rune", Element = ElementType.Fire, Power = 3 }, 1);
        player.EquipRune(armor, player.Inventory.Runes.Single());

        var attack = new AttackDamage(0, DamageType.Magical, 8, ElementType.Fire);
        var result = player.TakeDamage(attack);

        // Elemental-only bonus: 8 + 5 - (3 + 1) = 9.
        Assert.AreEqual(91, player.CurrentHealth);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(13M, result.IncomingElementalDamage);
        Assert.AreEqual(9, result.FinalElementalDamage);
    }

    [TestMethod]
    public void TakeDamage_OtherElementalStatuses_DoNotIncreaseIncomingDamage()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var charredEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 5,
            duration: 3);
        var shockedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Shocked),
            power: 5,
            duration: 3);
        var frozenEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            power: 5,
            duration: 3);
        player.ActiveEffectManager.Register(charredEffect);
        player.ActiveEffectManager.Register(shockedEffect);
        player.ActiveEffectManager.Register(frozenEffect);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        // No Blinded effect, so no bonus — same as normal: 10 damage
        Assert.AreEqual(90, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_RemovedBeforeAttack_AppliesNoBonus()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var blindedEffect = CreateBlindedEffect(5);
        player.ActiveEffectManager.Register(blindedEffect);
        player.ActiveEffectManager.RemoveById(blindedEffect.EffectId);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        // Blinded removed before attack, so no bonus — 10 damage
        Assert.AreEqual(90, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_NoDamageComponents_ThrowsArgumentOutOfRangeException()
    {
        var player = CreatePlayer();
        player.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(0, DamageType.Martial, 0, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => player.TakeDamage(attack));
    }

    [TestMethod]
    public void TakeDamage_Hybrid_DefenseHigher_DamagesDefenseArmor()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;
        player.Archetype.ResistanceBonus = 0;

        var headArmor = new Armor
        {
            Name = "Head Armor",
            ArmorType = ArmorType.Head,
            Durability = 5,
            DefensePower = 10,
            RequiredLevel = player.Level
        };

        var chestArmor = new Armor
        {
            Name = "Chest Armor",
            ArmorType = ArmorType.Chest,
            Durability = 5,
            Resistance = 5,
            RequiredLevel = player.Level
        };

        player.Inventory.AddItem(headArmor);
        player.Inventory.AddItem(chestArmor);

        player.Equip(headArmor);
        player.Equip(chestArmor);

        var attack = new AttackDamage(20, DamageType.Hybrid, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(4, headArmor.Durability);
        Assert.AreEqual(5, chestArmor.Durability);
    }

    [TestMethod]
    public void TakeDamage_Hybrid_ResistanceHigher_DamagesResistanceArmor()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;
        player.Archetype.ResistanceBonus = 0;

        var headArmor = new Armor
        {
            Name = "Head Armor",
            ArmorType = ArmorType.Head,
            Durability = 5,
            DefensePower = 5,
            RequiredLevel = player.Level
        };

        var chestArmor = new Armor
        {
            Name = "Chest Armor",
            ArmorType = ArmorType.Chest,
            Durability = 5,
            Resistance = 10,
            RequiredLevel = player.Level
        };

        player.Inventory.AddItem(headArmor);
        player.Inventory.AddItem(chestArmor);

        player.Equip(headArmor);
        player.Equip(chestArmor);

        var attack = new AttackDamage(20, DamageType.Hybrid, 0, null);
        player.TakeDamage(attack);

        Assert.AreEqual(5, headArmor.Durability);
        Assert.AreEqual(4, chestArmor.Durability);
    }

    [TestMethod]
    public void TakeDamage_Hybrid_StatsEqual_DamagesEitherArmorType()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;
        player.Archetype.ResistanceBonus = 0;

        var headArmor = new Armor
        {
            Name = "Head Armor",
            ArmorType = ArmorType.Head,
            Durability = 5,
            DefensePower = 10,
            RequiredLevel = player.Level
        };

        var chestArmor = new Armor
        {
            Name = "Chest Armor",
            ArmorType = ArmorType.Chest,
            Durability = 5,
            Resistance = 10,
            RequiredLevel = player.Level
        };

        player.Inventory.AddItem(headArmor);
        player.Inventory.AddItem(chestArmor);

        player.Equip(headArmor);
        player.Equip(chestArmor);

        var attack = new AttackDamage(20, DamageType.Hybrid, 0, null);
        player.TakeDamage(attack);

        var headDamaged = headArmor.Durability == 4;
        var chestDamaged = chestArmor.Durability == 4;

        Assert.IsTrue(headDamaged ^ chestDamaged,
            "Exactly one armor piece should lose durability.");
    }

    private static ActiveEffect CreateStatusEffect(
        ElementalStatusEffectType status,
        int power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(status),
            power,
            duration: 3);
    }

    [TestMethod]
    public void TakeDamage_Charred_ReducesEffectiveDefense_IncreasesDamageTaken()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.DefenseBonus = 0;

        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        player.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Charred, 5));

        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        player.TakeDamage(attack);

        // Defense: 10 armor - 5 Charred = 5.
        // Damage: 20 - 5 = 15.
        Assert.AreEqual(85, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Shocked_ReducesEffectiveResistance_IncreasesDamageTaken()
    {
        var player = CreatePlayer();
        player.Archetype.Speed = 0;
        player.Archetype.ResistanceBonus = 0;

        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        player.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Shocked, 5));

        var attack = new AttackDamage(20, DamageType.Magical, 0, null);
        player.TakeDamage(attack);

        // Resistance: 10 armor - 5 Shocked = 5.
        // Damage: 20 - 5 = 15.
        Assert.AreEqual(85, player.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_NullAttack_ThrowsWithoutMutation()
    {
        var player = CreatePlayer();

        var exception = Assert.ThrowsException<ArgumentNullException>(() => player.TakeDamage(null!));

        Assert.AreEqual("attack", exception.ParamName);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void TakeDamage_InvalidAttack_DoesNotChangeHealthArmorOrActions()
    {
        var player = CreatePlayer();
        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);
        player.ClearActionItems();

        var invalidAttacks = new[]
        {
            new AttackDamage(-1, DamageType.Martial, 0, null),
            new AttackDamage(10, DamageType.Martial, -1, ElementType.Fire),
            new AttackDamage(10, (DamageType)int.MaxValue, 0, null),
            new AttackDamage(10, DamageType.Martial, 5, null),
            new AttackDamage(10, DamageType.Martial, 5, (ElementType)int.MaxValue)
        };

        foreach (var attack in invalidAttacks)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => player.TakeDamage(attack));
            Assert.AreEqual(100, player.CurrentHealth);
            Assert.AreEqual(3, armor.Durability);
            Assert.IsTrue(armor.IsEquipped());
            Assert.AreEqual(0, player.ActionItems.Count);
        }
    }

    [TestMethod]
    public void TakeDamage_DodgedCombinedAttack_PreservesHealthAndArmor()
    {
        var player = CreatePlayer(dodgeRoll: 0);
        player.DodgeChance = 0.2M;
        var armor = CreateArmor();
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);
        player.ClearActionItems();

        var result = player.TakeDamage(new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire));

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(20M, result.IncomingStandardDamage);
        Assert.AreEqual(10M, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(3, armor.Durability);
        Assert.IsTrue(armor.IsEquipped());
        Assert.AreEqual("You dodged the attack and took no damage!", player.ActionItems.Values.Single());
    }

    [TestMethod]
    public void TakeDamage_FractionalCombinedAttack_AppliesRoundedComponentsAndLogsBoth()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 0;

        var result = player.TakeDamage(new AttackDamage(10.5M, DamageType.Martial, 2.5M, ElementType.Fire));

        Assert.AreEqual(10.5M, result.IncomingStandardDamage);
        Assert.AreEqual(2.5M, result.IncomingElementalDamage);
        Assert.AreEqual(11, result.FinalStandardDamage);
        Assert.AreEqual(3, result.FinalElementalDamage);
        Assert.AreEqual(DamageType.Martial, result.StandardDamageType);
        Assert.AreEqual(ElementType.Fire, result.Element!.Value);
        Assert.IsFalse(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(86, player.CurrentHealth);
        CollectionAssert.AreEqual(new[] { "You've taken 11 damage! [86 / 100]", "You've taken 3 Fire damage! [86 / 100]" }, player.ActionItems.Values.ToArray());
    }

    [TestMethod]
    public void TakeDamage_CompleteElementalResilience_ReportsNegatedDamage()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 0;
        var armor = CreateArmor();
        armor.DefensePower = 0;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);
        player.AddRune(new ArmorRune { Id = 10, Name = "Fire Rune", Element = ElementType.Fire, Power = 5 }, 2);
        player.EquipRune(armor, player.Inventory.Runes.Single());
        player.ClearActionItems();

        var result = player.TakeDamage(new AttackDamage(10, DamageType.Martial, 7, ElementType.Fire));

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.AreEqual(7M, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(90, player.CurrentHealth);
        Assert.AreEqual(3, armor.Durability);
        Assert.IsTrue(player.ActionItems.Values.Contains("You shrug off the Fire damage! [90 / 100]"));
    }

    [TestMethod]
    public void TakeDamage_ExactlyLethalDamage_ReturnsTargetDied()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 0;
        player.CurrentHealth = 10;

        var result = player.TakeDamage(new AttackDamage(7, DamageType.Martial, 3, ElementType.Fire));

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void TakeDamage_CombinedIntegerMaximumDamage_ClampsHealthWithoutOverflow()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 0;

        var result = player.TakeDamage(new AttackDamage(int.MaxValue, DamageType.Martial, int.MaxValue, ElementType.Fire));

        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        Assert.AreEqual(int.MinValue, player.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void TakeDamage_ArmorBreaks_RemovesArmorFromEquipmentButNotInventory()
    {
        var player = CreatePlayer();
        var armor = CreateArmor();
        armor.Durability = 1;
        armor.RequiredLevel = player.Level;
        player.Inventory.AddItem(armor);
        player.Equip(armor);

        player.TakeDamage(new AttackDamage(20, DamageType.Martial, 0, null));

        Assert.AreEqual(0, armor.Durability);
        Assert.IsFalse(armor.IsEquipped());
        Assert.IsFalse(player.Equipment.Contains(armor));
        Assert.IsTrue(player.Inventory.Items.Contains(armor));
    }
}