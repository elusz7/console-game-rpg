using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Enums;
using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class ItemIntegrityTests : GenerateLootTestBase
{
    [TestMethod]
    public void GeneratedItems_AreDifferentInstancesFromTemplates()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Test Weapon", 10);
        var armorTemplate = CreateArmor("Test Armor", 10);
        var consumableTemplate = CreateConsumable("Test Consumable", 10);
        var valuableTemplate = CreateValuable("Test Valuable");

        SetupAvailableItems(
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate);

        // Alternate weapon and armor selection.
        SetupWeaponAndArmorSelection();

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.AreEqual(1, loot.OfType<Weapon>().Count());
        Assert.AreEqual(1, loot.OfType<Armor>().Count());
        Assert.AreEqual(1, loot.OfType<Consumable>().Count());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        Assert.AreNotSame(
            weaponTemplate,
            loot.OfType<Weapon>().Single());

        Assert.AreNotSame(
            armorTemplate,
            loot.OfType<Armor>().Single());

        Assert.AreNotSame(
            consumableTemplate,
            loot.OfType<Consumable>().Single());

        foreach (var valuable in loot.OfType<Valuable>())
        {
            Assert.AreNotSame(
                valuableTemplate,
                valuable);
        }
    }

    [TestMethod]
    public void GeneratedItems_AreNotCoreItems()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Test Weapon", 10);
        var armorTemplate = CreateArmor("Test Armor", 10);
        var consumableTemplate = CreateConsumable("Test Consumable", 10);
        var valuableTemplate = CreateValuable("Test Valuable");

        var templates = new List<Item>
        {
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate
        };

        SetupAvailableItems([.. templates]);

        SetupWeaponAndArmorSelection();

        // Verify the test setup.
        Assert.IsTrue(
            templates.All(item => item.IsCore));

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.IsTrue(loot.Count > 0);

        Assert.IsTrue(loot.OfType<Weapon>().Any());
        Assert.IsTrue(loot.OfType<Armor>().Any());
        Assert.IsTrue(loot.OfType<Consumable>().Any());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        Assert.IsTrue(
            loot.All(item => !item.IsCore));

        Assert.IsTrue(
            templates.All(item => item.IsCore));
    }

    [TestMethod]
    public void GeneratedItems_DoNotRetainTemplateIds()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Test Weapon", 10);
        weaponTemplate.Id = 101;

        var armorTemplate = CreateArmor("Test Armor", 10);
        armorTemplate.Id = 102;

        var consumableTemplate = CreateConsumable("Test Consumable", 10);
        consumableTemplate.Id = 103;

        var valuableTemplate = CreateValuable("Test Valuable");
        valuableTemplate.Id = 104;

        SetupAvailableItems(
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate);

        SetupWeaponAndArmorSelection();

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.IsTrue(loot.OfType<Weapon>().Any());
        Assert.IsTrue(loot.OfType<Armor>().Any());
        Assert.IsTrue(loot.OfType<Consumable>().Any());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        Assert.IsTrue(
            loot.All(item => item.Id == 0));

        Assert.AreEqual(101, weaponTemplate.Id);
        Assert.AreEqual(102, armorTemplate.Id);
        Assert.AreEqual(103, consumableTemplate.Id);
        Assert.AreEqual(104, valuableTemplate.Id);
    }

    [TestMethod]
    public void RepeatedTemplateSelection_CreatesDistinctInstances()
    {
        // Arrange
        var template = CreateValuable("Test Valuable");

        SetupAvailableItems(template);

        // Act
        var loot = _factory.GenerateLoot(20, 5, false);

        // Assert
        Assert.AreEqual(5, loot.Count);

        Assert.IsTrue(
            loot.All(item => item.Name == template.Name));

        Assert.IsTrue(
            loot.All(item => !ReferenceEquals(item, template)));

        Assert.AreEqual(
            loot.Count,
            loot.Distinct(ReferenceEqualityComparer.Instance).Count());

        // Verify that modifying one generated item
        // does not affect any other generated item.
        loot[0].Value = 999M;
        loot[0].Name = "Modified Valuable";

        foreach (var item in loot.Skip(1))
        {
            Assert.AreEqual(9M, item.Value);
            Assert.AreEqual("Test Valuable", item.Name);
        }

        Assert.AreEqual("Test Valuable", template.Name);
    }

    [TestMethod]
    public void DoesNotModifyCoreTemplates()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Test Weapon", 10);
        weaponTemplate.Id = 101;
        weaponTemplate.AttackPower = 1;
        weaponTemplate.Durability = 1;
        weaponTemplate.Value = 1M;

        var armorTemplate = CreateArmor("Test Armor", 10);
        armorTemplate.Id = 102;
        armorTemplate.DefensePower = 1;
        armorTemplate.Resistance = 1;
        armorTemplate.Durability = 1;
        armorTemplate.Value = 1M;

        var consumableTemplate = CreateConsumable("Test Consumable", 10);
        consumableTemplate.Id = 103;
        consumableTemplate.Power = 1;
        consumableTemplate.Durability = 1;
        consumableTemplate.Value = 1M;

        var valuableTemplate = CreateValuable("Test Valuable");
        valuableTemplate.Id = 104;
        valuableTemplate.Durability = 1;
        valuableTemplate.Value = 1M;

        var templates = new List<Item>
        {
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate
        };

        var originalProperties = templates
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Description,
                item.Weight,
                item.RequiredLevel,
                item.ItemType,
                item.IsCore,
                item.Durability,
                item.Value
            })
            .ToArray();

        SetupAvailableItems([.. templates]);

        SetupWeaponAndArmorSelection();

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.IsTrue(loot.OfType<Weapon>().Any());
        Assert.IsTrue(loot.OfType<Armor>().Any());
        Assert.IsTrue(loot.OfType<Consumable>().Any());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        for (int i = 0; i < templates.Count; i++)
        {
            var template = templates[i];
            var original = originalProperties[i];

            Assert.AreEqual(original.Id, template.Id);
            Assert.AreEqual(original.Name, template.Name);
            Assert.AreEqual(original.Description, template.Description);
            Assert.AreEqual(original.Weight, template.Weight);
            Assert.AreEqual(original.RequiredLevel, template.RequiredLevel);
            Assert.AreEqual(original.ItemType, template.ItemType);
            Assert.AreEqual(original.IsCore, template.IsCore);
            Assert.AreEqual(original.Durability, template.Durability);
            Assert.AreEqual(original.Value, template.Value);
        }

        // Verify subtype-specific stats.
        Assert.AreEqual(1, weaponTemplate.AttackPower);

        Assert.AreEqual(1, armorTemplate.DefensePower);
        Assert.AreEqual(1, armorTemplate.Resistance);

        Assert.AreEqual(1, consumableTemplate.Power);

        // Verify subtype-specific properties.
        Assert.AreEqual(
            ModelEnums.DamageType.Martial,
            weaponTemplate.DamageType);

        Assert.AreEqual(
            ModelEnums.ArmorType.Chest,
            armorTemplate.ArmorType);

        Assert.AreEqual(
            ModelEnums.ConsumableType.Health,
            consumableTemplate.ConsumableType);
    }

    [TestMethod]
    public void GeneratedItems_PreserveBaseProperties()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Unique Weapon", 7);
        weaponTemplate.Description = "A unique weapon description.";
        weaponTemplate.Weight = 5;

        var armorTemplate = CreateArmor("Unique Armor", 8);
        armorTemplate.Description = "A unique armor description.";
        armorTemplate.Weight = 7;

        var consumableTemplate = CreateConsumable("Unique Consumable", 9);
        consumableTemplate.Description = "A unique consumable description.";
        consumableTemplate.Weight = 2;

        var valuableTemplate = CreateValuable("Unique Valuable");
        valuableTemplate.Description = "A unique valuable description.";
        valuableTemplate.Weight = 3;

        var templates = new List<Item>
        {
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate
        };

        SetupAvailableItems([.. templates]);

        SetupWeaponAndArmorSelection();

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.IsTrue(loot.OfType<Weapon>().Any());
        Assert.IsTrue(loot.OfType<Armor>().Any());
        Assert.IsTrue(loot.OfType<Consumable>().Any());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        foreach (var item in loot)
        {
            var template = templates.Single(candidate => candidate.Name == item.Name);

            Assert.AreEqual(template.Name, item.Name);
            Assert.AreEqual(template.Description, item.Description);
            Assert.AreEqual(template.Weight, item.Weight);
            Assert.AreEqual(template.RequiredLevel, item.RequiredLevel);
            Assert.AreEqual(template.ItemType, item.ItemType);
            Assert.AreEqual(template.GetType(), item.GetType());
        }
    }

    [DataTestMethod]
    [DataRow(ModelEnums.DamageType.Martial)]
    [DataRow(ModelEnums.DamageType.Magical)]
    [DataRow(ModelEnums.DamageType.Hybrid)]
    public void GeneratedWeapon_PreservesDamageType(
        ModelEnums.DamageType damageType)
    {
        // Arrange
        var template = CreateWeapon(
            "Test Weapon",
            requiredLevel: 5,
            damageType: damageType);

        SetupAvailableItems(template);

        // Act
        var loot = _factory.GenerateLoot(5, 2, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var weapon = loot.OfType<Weapon>().Single();

        Assert.AreEqual(
            damageType,
            weapon.DamageType);

        Assert.AreEqual(
            damageType,
            template.DamageType);

        Assert.AreNotSame(template, weapon);
    }

    [DataTestMethod]
    [DataRow(ModelEnums.ArmorType.Head)]
    [DataRow(ModelEnums.ArmorType.Chest)]
    [DataRow(ModelEnums.ArmorType.Arms)]
    [DataRow(ModelEnums.ArmorType.Legs)]
    public void GeneratedArmor_PreservesArmorType(
        ModelEnums.ArmorType armorType)
    {
        // Arrange
        var template = CreateArmor(
            "Test Armor",
            requiredLevel: 5,
            armorType: armorType);

        SetupAvailableItems(template);

        // Act
        var loot = _factory.GenerateLoot(5, 2, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var armor = loot.OfType<Armor>().Single();

        Assert.AreEqual(
            armorType,
            armor.ArmorType);

        Assert.AreEqual(
            armorType,
            template.ArmorType);

        Assert.AreNotSame(template, armor);
    }

    [DataTestMethod]
    [DataRow(ModelEnums.ConsumableType.Health)]
    [DataRow(ModelEnums.ConsumableType.Resource)]
    [DataRow(ModelEnums.ConsumableType.Durability)]
    public void GeneratedConsumables_PreserveConsumableType(
        ModelEnums.ConsumableType consumableType)
    {
        // Arrange
        var template = CreateConsumable(
            "Test Consumable",
            requiredLevel: 5,
            consumableType: consumableType);

        SetupAvailableItems(template);

        // Act
        var loot = _factory.GenerateLoot(5, 10, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var consumable = loot.OfType<Consumable>().Single();

        Assert.AreEqual(
            consumableType,
            consumable.ConsumableType);

        Assert.AreEqual(
            consumableType,
            template.ConsumableType);

        Assert.AreNotSame(template, consumable);
    }

    [TestMethod]
    public void GeneratedValuable_IsCalculatedOnlyOnce()
    {
        // Arrange
        var template = CreateValuable("Test Valuable");

        SetupAvailableItems(template);

        _randomProviderMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.5) // Budget variance.
            .Returns(0.5) // Accepted valuable value.
            .Returns(0.0); // Must not be consumed.

        // Act
        var loot = _factory.GenerateLoot(1, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var valuable = loot.OfType<Valuable>().Single();

        Assert.AreEqual(9M, valuable.Value);
        Assert.AreNotSame(template, valuable);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }

    [TestMethod]
    public void MultipleAcceptedValuables_AreEachCalculatedOnlyOnce()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Test Valuable"));

        int randomCallCount = 0;

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(() =>
            {
                randomCallCount++;

                return randomCallCount <= 3
                    ? 0.5
                    : 0.0;
            });

        // Act
        var loot = _factory.GenerateLoot(5, 2, false);

        // Assert
        Assert.AreEqual(2, loot.Count);

        Assert.IsTrue(
            loot.All(item => item is Valuable));

        Assert.IsTrue(
            loot.All(item => item.Value == 9M),
            $"Generated values: {string.Join(", ",
                loot.Select(item => item.Value))}");

        Assert.AreEqual(
            18M,
            loot.Sum(item => item.Value));

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Exactly(2));

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Exactly(3));
    }

    [TestMethod]
    public void GeneratedItems_HaveGeneratedStatsAndValue()
    {
        // Arrange
        var weaponTemplate = CreateWeapon("Test Weapon", 10);
        weaponTemplate.AttackPower = 0;
        weaponTemplate.Durability = 0;
        weaponTemplate.Value = 0M;

        var armorTemplate = CreateArmor("Test Armor", 10);
        armorTemplate.DefensePower = 0;
        armorTemplate.Resistance = 0;
        armorTemplate.Durability = 0;
        armorTemplate.Value = 0M;

        var consumableTemplate = CreateConsumable("Test Consumable", 10);
        consumableTemplate.Power = 0;
        consumableTemplate.Durability = 0;
        consumableTemplate.Value = 0M;

        var valuableTemplate = CreateValuable("Test Valuable");
        valuableTemplate.Durability = 0;
        valuableTemplate.Value = 0M;

        SetupAvailableItems(
            weaponTemplate,
            armorTemplate,
            consumableTemplate,
            valuableTemplate);

        SetupWeaponAndArmorSelection();

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        var weapon = loot.OfType<Weapon>().Single();
        var armor = loot.OfType<Armor>().Single();
        var consumable = loot.OfType<Consumable>().Single();
        var valuables = loot.OfType<Valuable>().ToList();

        Assert.IsTrue(valuables.Count > 0);

        // All generated items must have value and durability.
        Assert.IsTrue(
            loot.All(item => item.Value > 0M));

        Assert.IsTrue(
            loot.All(item => item.Durability > 0));

        // Weapon stats.
        Assert.IsTrue(weapon.AttackPower > 0);

        // Armor stats.
        Assert.IsTrue(armor.DefensePower >= 0);
        Assert.IsTrue(armor.Resistance >= 0);

        Assert.IsTrue(
            armor.DefensePower + armor.Resistance > 0);

        // Consumable stats.
        Assert.IsTrue(consumable.Power > 0);

        // Valuable stats and value.
        foreach (var valuable in valuables)
        {
            Assert.AreEqual(9M, valuable.Value);
            Assert.AreEqual(2, valuable.Durability);
        }

        // Original templates remain unchanged.
        Assert.AreEqual(0, weaponTemplate.AttackPower);
        Assert.AreEqual(0, armorTemplate.DefensePower);
        Assert.AreEqual(0, armorTemplate.Resistance);
        Assert.AreEqual(0, consumableTemplate.Power);

        Assert.AreEqual(0M, weaponTemplate.Value);
        Assert.AreEqual(0M, armorTemplate.Value);
        Assert.AreEqual(0M, consumableTemplate.Value);
        Assert.AreEqual(0M, valuableTemplate.Value);
    }
}