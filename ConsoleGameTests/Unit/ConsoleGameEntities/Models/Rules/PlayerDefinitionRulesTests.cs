using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rules;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Rules;

[TestClass]
public class PlayerDefinitionRulesTests
{
    private static PlayerDefinitionValues Valid() => new("Hero", 25, 1, 2, 10M, 20M);

    [TestMethod]
    public void GetError_ValidDefinition_ReturnsNull() =>
        Assert.IsNull(PlayerDefinitionRules.GetError(Valid()));

    [DataTestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void GetError_BlankName_RejectsDefinition(string name) =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { Name = name })!, "name");

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetError_InvalidHealth_RejectsDefinition(int health) =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { MaxHealth = health })!, "health");

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(PlayerDefinitionRules.MaximumAdministrativeLevel + 1)]
    public void GetError_InvalidLevel_RejectsDefinition(int level) =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { Level = level })!, "Level");

    [TestMethod]
    public void GetError_MaximumAdministrativeLevel_IsAllowed() =>
        Assert.IsNull(PlayerDefinitionRules.GetError(Valid() with { Level = PlayerDefinitionRules.MaximumAdministrativeLevel }));

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetError_UnsavedArchetype_RejectsDefinition(int id) =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { ArchetypeId = id })!, "archetype");

    [TestMethod]
    public void IsStoredDecimal_ZeroAndMaximum_AreAllowed()
    {
        Assert.IsTrue(PlayerDefinitionRules.IsStoredDecimal(0M));
        Assert.IsTrue(PlayerDefinitionRules.IsStoredDecimal(PlayerDefinitionRules.MaximumStoredDecimal));
        Assert.IsTrue(PlayerDefinitionRules.IsStoredDecimal(1.2300M));
    }

    [TestMethod]
    public void IsStoredDecimal_NegativeExcessPrecisionAndOverflow_AreRejected()
    {
        Assert.IsFalse(PlayerDefinitionRules.IsStoredDecimal(-0.01M));
        Assert.IsFalse(PlayerDefinitionRules.IsStoredDecimal(1.001M));
        Assert.IsFalse(PlayerDefinitionRules.IsStoredDecimal(PlayerDefinitionRules.MaximumStoredDecimal + 0.01M));
    }

    [TestMethod]
    public void GetError_InvalidGold_RejectsDefinition() =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { Gold = -1M })!, "Gold");

    [TestMethod]
    public void GetError_InvalidCapacity_RejectsDefinition() =>
        StringAssert.Contains(PlayerDefinitionRules.GetError(Valid() with { Capacity = 1.001M })!, "capacity");

    [TestMethod]
    public void Validate_InvalidDefinition_ThrowsArgumentException() =>
        Assert.ThrowsException<ArgumentException>(() => PlayerDefinitionRules.Validate(Valid() with { Level = 0 }));

    [TestMethod]
    public void From_CapturesOnlyEditableValues()
    {
        var player = new Player
        {
            Id = 99, Name = "Hero", MaxHealth = 25, CurrentHealth = 2, Level = 1,
            ArchetypeId = 2, RoomId = 7, Inventory = new Inventory { Id = 12, Gold = 10M, Capacity = 20M }
        };

        var values = PlayerDefinitionValues.From(player);

        Assert.AreEqual(Valid(), values);
        Assert.AreEqual(2, player.CurrentHealth);
        Assert.AreEqual(7, player.RoomId);
    }
}