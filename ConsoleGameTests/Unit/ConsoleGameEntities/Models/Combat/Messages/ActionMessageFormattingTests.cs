using ConsoleGameEntities.Models.Combat.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Combat.Messages;

[TestClass]
public class ActionMessageFormattingTests
{
    #region Equipment Messages

    [TestMethod]
    public void PlayerEquips_IdentifiesItemAndAction()
    {
        var result = EquipmentActionMessages.PlayerEquips("Iron Sword");

        StringAssert.Contains(result, "equipped");
        StringAssert.Contains(result, "Iron Sword");
    }

    [TestMethod]
    public void PlayerUnequips_IdentifiesItemAndAction()
    {
        var result = EquipmentActionMessages.PlayerUnequips("Iron Sword");

        StringAssert.Contains(result, "unequipped");
        StringAssert.Contains(result, "Iron Sword");
    }

    [TestMethod]
    public void EquipmentBreaks_IdentifiesItemAndConsequence()
    {
        var result = EquipmentActionMessages.EquipmentBreaks("Iron Sword");

        StringAssert.Contains(result, "Iron Sword");
        StringAssert.Contains(result, "broke");
        StringAssert.Contains(result, "can't be used");
    }

    [TestMethod]
    public void PlayerCursed_IdentifiesCurseAndHealthPenalty()
    {
        var result = EquipmentActionMessages.PlayerCursed(15);

        StringAssert.Contains(result, "cursed");
        StringAssert.Contains(result, "max health");
        StringAssert.Contains(result, "15");
    }

    #endregion

    #region Inventory Messages

    [TestMethod]
    public void PlayerLootsItem_IdentifiesItemAndSource()
    {
        var result = InventoryActionMessages.PlayerLootsItem("Iron Sword", "Goblin");

        StringAssert.Contains(result, "found");
        StringAssert.Contains(result, "Iron Sword");
        StringAssert.Contains(result, "Goblin");
    }

    #endregion

    #region Combat Messages

    [TestMethod]
    public void PlayerTakesDamage_DisplaysDamageAndRemainingHealth()
    {
        var result = CombatActionMessages.PlayerTakesDamage(10, 40, 50);

        StringAssert.Contains(result, "10 damage");
        StringAssert.Contains(result, "[40 / 50]");
    }

    [TestMethod]
    public void PlayerDodges_ExplicitlyIdentifiesNoDamage()
    {
        var result = CombatActionMessages.PlayerDodges();

        StringAssert.Contains(result, "dodged");
        StringAssert.Contains(result, "no damage");
    }

    [TestMethod]
    public void MonsterDodges_IdentifiesMonsterAndNoDamage()
    {
        var result = CombatActionMessages.MonsterDodges("Goblin");

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "dodged");
        StringAssert.Contains(result, "no damage");
    }

    [TestMethod]
    public void PlayerHeals_DisplaysRestoredAndCurrentHealth()
    {
        var result = CombatActionMessages.PlayerHeals(15, 40, 50);

        StringAssert.Contains(result, "15 health");
        StringAssert.Contains(result, "[40 / 50]");
    }

    [TestMethod]
    public void MonsterDies_IdentifiesMonsterAndDeath()
    {
        var result = CombatActionMessages.MonsterDies("Goblin");

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "dead");
    }

    [TestMethod]
    public void BossPhaseChanged_IdentifiesBossAndPhase()
    {
        var result = CombatActionMessages.BossPhaseChanged("Test Boss", 2);

        StringAssert.Contains(result, "Test Boss");
        StringAssert.Contains(result, "phase 2");
    }

    #endregion

    #region Known Element Messages

    [TestMethod]
    public void PlayerTakesElementalDamage_KnownElement_DisplaysElement()
    {
        var result = CombatActionMessages.PlayerTakesElementalDamage(
            10, ElementType.Fire, 40, 50);

        StringAssert.Contains(result, "10 Fire damage");
        StringAssert.Contains(result, "[40 / 50]");
    }

    [TestMethod]
    public void PlayerNegatesElementalDamage_KnownElement_DisplaysElement()
    {
        var result = CombatActionMessages.PlayerNegatesElementalDamage(
            ElementType.Fire, 50, 50);

        StringAssert.Contains(result, "shrug off the Fire damage");
    }

    [TestMethod]
    public void MonsterElementalAttack_KnownElement_DisplaysElement()
    {
        var result = CombatActionMessages.MonsterElementalAttack(
            "Goblin", 10M, ElementType.Fire);

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "10 Fire damage");
    }

    [TestMethod]
    public void MonsterTakesElementalDamage_KnownElement_DisplaysElement()
    {
        var result = CombatActionMessages.MonsterTakesElementalDamage(
            "Goblin", 10, ElementType.Fire);

        StringAssert.Contains(result, "10 Fire damage");
    }

    [TestMethod]
    public void MonsterNegatesElementalDamage_KnownElement_DisplaysElement()
    {
        var result = CombatActionMessages.MonsterNegatesElementalDamage(
            "Goblin", ElementType.Fire);

        StringAssert.Contains(result, "shrugs off the Fire damage");
    }

    #endregion

    #region Missing Element Messages

    [TestMethod]
    public void PlayerTakesElementalDamage_NullElement_DisplaysElementalFallback()
    {
        var result = CombatActionMessages.PlayerTakesElementalDamage(
            10, null, 40, 50);

        StringAssert.Contains(result, "10 elemental damage");
        StringAssert.Contains(result, "[40 / 50]");
    }

    [TestMethod]
    public void PlayerNegatesElementalDamage_NullElement_DisplaysElementalFallback()
    {
        var result = CombatActionMessages.PlayerNegatesElementalDamage(
            null, 50, 50);

        StringAssert.Contains(result, "shrug off the elemental damage");
    }

    [TestMethod]
    public void MonsterElementalAttack_NullElement_DisplaysElementalFallback()
    {
        var result = CombatActionMessages.MonsterElementalAttack(
            "Goblin", 10M, null);

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "10 elemental damage");
    }

    [TestMethod]
    public void MonsterTakesElementalDamage_NullElement_DisplaysElementalFallback()
    {
        var result = CombatActionMessages.MonsterTakesElementalDamage(
            "Goblin", 10, null);

        StringAssert.Contains(result, "10 elemental damage");
    }

    [TestMethod]
    public void MonsterNegatesElementalDamage_NullElement_DisplaysElementalFallback()
    {
        var result = CombatActionMessages.MonsterNegatesElementalDamage(
            "Goblin", null);

        StringAssert.Contains(result, "shrugs off the elemental damage");
    }

    #endregion

    #region Elemental Effects

    [TestMethod]
    public void MonsterTakesElementalDoTDamage_ExplicitlyIdentifiesDamage()
    {
        var result = CombatActionMessages.MonsterTakesElementalDoTDamage(
            "Goblin", ElementType.Fire, 5);

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "5 damage");
    }

    [TestMethod]
    public void MonsterResistsElementalDoT_IdentifiesResistance()
    {
        var result = CombatActionMessages.MonsterResistsElementalDoT(
            "Goblin", ElementType.Fire);

        StringAssert.Contains(result, "Goblin");
        StringAssert.Contains(result, "resists");
    }

    [TestMethod]
    public void MonsterStrengthensElementalDoT_IdentifiesStrengthenedEffect()
    {
        var result = CombatActionMessages.MonsterStrengthensElementalDoT(
            ElementType.Fire);

        StringAssert.Contains(result, "surges with power");
        Assert.IsTrue(result.EndsWith("!"));
    }

    [TestMethod]
    public void MonsterStrengthensElementalStatus_IdentifiesStrengthenedEffect()
    {
        var result = CombatActionMessages.MonsterStrengthensElementalStatus(
            ElementType.Fire);

        StringAssert.Contains(result, "surges with power");
        Assert.IsTrue(result.EndsWith("!"));
    }

    #endregion
}