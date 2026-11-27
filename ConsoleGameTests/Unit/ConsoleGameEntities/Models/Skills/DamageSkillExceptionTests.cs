using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class DamageSkillExceptionTests
{
    private static DamageSkill CreateSkill(bool magical = false)
    {
        DamageSkill skill = magical
            ? new MagicSkill()
            : new MartialSkill();

        skill.Name = magical ? "Test Magic" : "Test Martial";
        skill.RequiredLevel = 1;
        skill.Cooldown = 3;
        skill.ElapsedTime = 10;
        skill.Power = 10;
        skill.Cost = 2;
        skill.TargetType = TargetType.SingleEnemy;
        skill.DamageType = magical
            ? DamageType.Magical
            : DamageType.Martial;

        return skill;
    }

    private static Player CreatePlayer(int resource = 10)
    {
        return new Player
        {
            Name = "Test Player",
            Level = 5,
            Archetype = new Archetype(resource)
        };
    }

    private sealed class ThrowingMonster : Monster
    {
        public override AttackResolutionResult TakeDamage(
            AttackDamage attack)
        {
            throw new InvalidOperationException(
                "Simulated target failure.");
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Activate_NullCaster_ThrowsArgumentNullException(
        bool magical)
    {
        // Arrange
        var skill = CreateSkill(magical);
        var monster = new Monster();

        var originalElapsedTime = skill.ElapsedTime;
        var originalPower = skill.Power;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => skill.Activate(null!, monster));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalPower, skill.Power);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Activate_NegativePower_ThrowsWithoutConsumingResources(
        bool magical)
    {
        // Arrange
        var skill = CreateSkill(magical);
        skill.Power = -10;

        var player = CreatePlayer();
        var monster = new Monster();

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.Activate(player, monster));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
        Assert.AreEqual(-10, skill.Power);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Activate_InsufficientResources_DoesNotResetCooldown(
        bool magical)
    {
        // Arrange
        var skill = CreateSkill(magical);
        skill.Cost = 10;

        var player = CreatePlayer(resource: 5);
        var monster = new Monster();

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<SkillResourceException>(
            () => skill.Activate(player, monster));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Activate_TargetThrows_ResourcesConsumedAndCooldownReset(
        bool magical)
    {
        // Arrange
        var skill = CreateSkill(magical);
        var player = CreatePlayer(resource: 10);
        var monster = new ThrowingMonster();

        var originalResource = player.Archetype.CurrentResource;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(player, monster));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated target failure");

        Assert.AreEqual(
            originalResource - skill.Cost,
            player.Archetype.CurrentResource);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }
}