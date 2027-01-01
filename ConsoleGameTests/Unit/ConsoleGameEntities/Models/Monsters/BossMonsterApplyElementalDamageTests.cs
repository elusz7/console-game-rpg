using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class BossMonsterApplyElementalDamageTests
{
    private static BossMonster CreateBoss()
    {
        return new BossMonster(new MonsterSkillSelector(), new Mock<IRandomProvider>(MockBehavior.Strict).Object)
        {
            Name = "Boss",
            Level = 1,
            ThreatLevel = ThreatLevel.Boss,
            AttackElement = ElementType.Fire,
            ElementalPower = 15,
            AttackPower = 100,
            DefensePower = 20,
            Resistance = 10,
            AggressionLevel = 5,
            MaxHealth = 300,
            CurrentHealth = 300,
            DodgeChance = 0,
            DamageType = DamageType.Martial,
            Skills = []
        };
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — non-lethal damage delegates to base (no phase change)
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_NonLethal_NoPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 100;

        var result = boss.ApplyElementalDamage(10, ElementType.Fire);

        Assert.AreEqual(90, boss.CurrentHealth);
        Assert.AreEqual(10M, result.InitialDamage);
        Assert.AreEqual(10M, result.MitigatedDamage);
        Assert.IsTrue(result.HasHealthAccounting);
        Assert.AreEqual(100, result.TargetHealthBefore);
        Assert.AreEqual(90, result.TargetHealthAfter);
        Assert.AreEqual(10, result.ActualHealthRemoved);
        Assert.AreEqual(0, result.Overkill);
        Assert.AreEqual(10, result.FinalDamage);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(1, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — lethal damage triggers phase change (phase 1 → 2)
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_LethalDamage_TransitionsToPhaseTwo()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 10;
        var originalMaxHealth = boss.MaxHealth;

        var result = boss.ApplyElementalDamage(50, ElementType.Fire);

        // Phase two health: 70% of original max plus the level-one bonus (0.2).
        Assert.AreEqual((int)Math.Round(originalMaxHealth * 0.70M + 0.20M, MidpointRounding.AwayFromZero), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(2, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void ApplyElementalDamage_LethalDamage_PhaseTwoHealthRestored()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;

        boss.ApplyElementalDamage(100, ElementType.Fire);

        // Boss should be alive with full phase 2 health
        Assert.IsTrue(boss.CurrentHealth > 0);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_LethalDamage_AttackPowerScalesDown()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        var originalAttack = boss.AttackPower;

        boss.ApplyElementalDamage(100, ElementType.Fire);

        // Phase two attack power is 75% of original plus the level-one bonus.
        Assert.AreEqual(originalAttack * 0.75M + 0.20M, boss.AttackPower);
    }

    [TestMethod]
    public void ApplyElementalDamage_LethalDamage_AggressionIncreases()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.AggressionLevel = 0;
        var originalAggression = boss.AggressionLevel;

        boss.ApplyElementalDamage(100, ElementType.Fire);

        Assert.AreEqual(originalAggression + 3M, boss.AggressionLevel);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 2, 1)]
    [DataRow(DamageType.Magical, 1, 2)]
    [DataRow(DamageType.Hybrid, 1, 2)]
    public void ApplyElementalDamage_LethalDamage_DefenseAndResistanceIncrease(DamageType damageType, int defenseIncrease, int resistanceIncrease)
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.DamageType = damageType;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;

        boss.ApplyElementalDamage(100, ElementType.Fire);

        Assert.AreEqual(originalDefense + defenseIncrease, boss.DefensePower);
        Assert.AreEqual(originalResistance + resistanceIncrease, boss.Resistance);
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — second lethal triggers phase 2 → 3
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_SecondLethalHit_TransitionsToPhaseThree()
    {
        var boss = CreateBoss();
        var originalMaxHealth = boss.MaxHealth;

        // First lethal hit transitions to phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Second lethal hit transitions to phase 3
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.AreEqual((int)Math.Round(originalMaxHealth * 0.50M + 0.20M, MidpointRounding.AwayFromZero), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 3")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — third lethal defeats the boss (phase 3 → death)
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_ThirdLethalHit_BossDies()
    {
        var boss = CreateBoss();

        // Enter phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Enter phase 3
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Final lethal hit — boss is defeated, no exception thrown
        var result = boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(3, result.BossPhaseBefore);
        Assert.AreEqual(3, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase 4")));
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void ApplyElementalDamage_ThirdLethalHit_BossReachesPhaseThreeBeforeDeath()
    {
        var boss = CreateBoss();

        // Enter phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Enter phase 3
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Verify the boss was in phase 3 before the final hit
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 3")));

        // Third lethal hit defeats the boss
        var result = boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.IsTrue(result.TargetDied);
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — resilience prevents phase change
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_ResilienceBlocksDamage_NoPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.Resilience = ElementType.Fire;

        var result = boss.ApplyElementalDamage(100, ElementType.Fire);

        // Resilience blocks all damage, health unchanged, no phase change
        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.AreEqual(0, result.FinalDamage);
        Assert.AreEqual(100M, result.DamagePrevented);
        Assert.AreEqual(0M, result.MitigatedDamage);
        Assert.AreEqual(1, result.TargetHealthBefore);
        Assert.AreEqual(1, result.TargetHealthAfter);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(1, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — vulnerability increases damage, still triggers phase
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_VulnerabilityIncreasesDamage_TriggersPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 10;
        boss.Vulnerability = ElementType.Fire;
        var originalMaxHealth = boss.MaxHealth;

        // 10 damage * 1.5 = 15, health goes to -5, triggers phase change
        var result = boss.ApplyElementalDamage(10, ElementType.Fire);

        Assert.AreEqual((int)Math.Round(originalMaxHealth * 0.70M + 0.20M, MidpointRounding.AwayFromZero), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.AreEqual(10M, result.InitialDamage);
        Assert.AreEqual(15M, result.MitigatedDamage);
        Assert.AreEqual(5M, result.DamageAmplified);
        Assert.AreEqual(10, result.TargetHealthBefore);
        Assert.AreEqual(-5, result.TargetHealthAfter);
        Assert.AreEqual(10, result.ActualHealthRemoved);
        Assert.AreEqual(5, result.Overkill);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(2, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void ApplyElementalDamage_Vulnerability_PreservesIncreasedDamageInResult()
    {
        var boss = CreateBoss();
        boss.Vulnerability = ElementType.Fire;

        var result = boss.ApplyElementalDamage(10, ElementType.Fire);

        Assert.AreEqual(10M, result.InitialDamage);
        Assert.AreEqual(15M, result.MitigatedDamage);
        Assert.AreEqual(5M, result.DamageAmplified);
        Assert.AreEqual(15, result.FinalDamage);
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — multiple non-lethal hits do not trigger phase
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_MultipleNonLethalHits_NoPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 100;

        boss.ApplyElementalDamage(10, ElementType.Fire);
        boss.ApplyElementalDamage(10, ElementType.Fire);
        boss.ApplyElementalDamage(10, ElementType.Fire);

        Assert.AreEqual(70, boss.CurrentHealth);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — action items on phase change
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_PhaseChange_AddsPhaseActionItem()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;

        boss.ApplyElementalDamage(100, ElementType.Fire);

        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("Boss [Boss] has entered phase 2")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — result targetDied is false after phase change
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_LethalDamage_ResultTargetDiedIsFalse_AfterPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;

        var result = boss.ApplyElementalDamage(1000, ElementType.Fire);

        // Even though base result had targetDied=true, phase change makes it false
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(2, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.IsTrue(boss.CurrentHealth > 0);
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — element preserved in result
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_ElementPreservedInResult()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;

        var result = boss.ApplyElementalDamage(100, ElementType.Ice);

        Assert.AreEqual(ElementType.Ice, result.Element);
    }

    [TestMethod]
    public void ApplyElementalDamage_AllElements_TriggerPhaseChange()
    {
        var elements = new[]
        {
            ElementType.Fire,
            ElementType.Lightning,
            ElementType.Ice,
            ElementType.Nature,
            ElementType.Radiance,
            ElementType.Abyssal
        };

        foreach (var element in elements)
        {
            var boss = CreateBoss();
            boss.CurrentHealth = 1;

            var result = boss.ApplyElementalDamage(100, element);

            Assert.IsFalse(result.TargetDied, $"Element {element} should trigger phase change");
            Assert.AreEqual(1, result.BossPhaseBefore);
            Assert.AreEqual(2, result.BossPhaseAfter);
            Assert.IsTrue(result.BossPhaseTransitioned);
            Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")),
                $"Element {element} should trigger phase change");
        }
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — phase 2 lethal damage triggers phase 3
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_PhaseTwoLethalDamage_TransitionsToPhaseThree()
    {
        var boss = CreateBoss();
        var originalMaxHealth = boss.MaxHealth;

        // Enter phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Now in phase 2, apply lethal damage again
        var result = boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.AreEqual((int)Math.Round(originalMaxHealth * 0.50M + 0.20M, MidpointRounding.AwayFromZero), boss.MaxHealth);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(2, result.BossPhaseBefore);
        Assert.AreEqual(3, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 3")));
    }

    // ---------------------------------------------------------------------------
    // ApplyElementalDamage — phase 3 scaling verification
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ApplyElementalDamage_PhaseThree_AttackPowerAt60PercentPlusLevelBonus()
    {
        var boss = CreateBoss();
        var originalAttack = boss.AttackPower;

        // Enter phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Enter phase 3
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Phase three attack power is 60% of original plus the level-one bonus.
        Assert.AreEqual(originalAttack * 0.60M + 0.20M, boss.AttackPower);
    }

    [TestMethod]
    public void ApplyElementalDamage_PhaseThree_MaxHealthAt50PercentPlusLevelBonus()
    {
        var boss = CreateBoss();
        var originalMaxHealth = boss.MaxHealth;

        // Enter phase 2
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Enter phase 3
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.AreEqual((int)Math.Round(originalMaxHealth * 0.50M + 0.20M, MidpointRounding.AwayFromZero), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_ResilienceAndVulnerabilitySameElement_ResiliencePreventsPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.Resilience = ElementType.Fire;
        boss.Vulnerability = ElementType.Fire;

        var result = boss.ApplyElementalDamage(100, ElementType.Fire);

        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.AreEqual(0, result.FinalDamage);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(1, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    // ---------------------------------------------------------------------------
    // Decimal damage and phase accounting
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(0.49, 0, false)]
    [DataRow(0.5, 1, true)]
    public void ApplyElementalDamage_FractionalDamage_TransitionsOnlyWhenRoundedDamageIsLethal(double damage, int finalDamage, bool transitions)
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;

        var result = boss.ApplyElementalDamage((decimal)damage, ElementType.Fire);

        Assert.AreEqual((decimal)damage, result.MitigatedDamage);
        Assert.AreEqual(finalDamage, result.FinalDamage);
        Assert.AreEqual(1, result.TargetHealthBefore);
        Assert.AreEqual(1 - finalDamage, result.TargetHealthAfter);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(transitions ? 2 : 1, result.BossPhaseAfter);
        Assert.AreEqual(transitions, result.BossPhaseTransitioned);
        Assert.AreEqual(transitions ? 210 : 1, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
    }

    [TestMethod]
    public void ApplyElementalDamage_FractionalVulnerability_RecordsAmplificationRoundingAndOverkill()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 2;
        boss.Vulnerability = ElementType.Fire;

        var result = boss.ApplyElementalDamage(2.5M, ElementType.Fire);

        Assert.AreEqual(2.5M, result.InitialDamage);
        Assert.AreEqual(3.75M, result.MitigatedDamage);
        Assert.AreEqual(1.25M, result.DamageAmplified);
        Assert.AreEqual(0.25M, result.RoundingAdjustment);
        Assert.AreEqual(4, result.FinalDamage);
        Assert.AreEqual(2, result.TargetHealthBefore);
        Assert.AreEqual(-2, result.TargetHealthAfter);
        Assert.AreEqual(2, result.ActualHealthRemoved);
        Assert.AreEqual(2, result.Overkill);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.AreEqual(210, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
    }

    [TestMethod]
    public void ApplyElementalDamage_Overkill_DoesNotCarryIntoNextPhase()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 5;

        var result = boss.ApplyElementalDamage(10000M, ElementType.Fire);

        Assert.AreEqual(5, result.ActualHealthRemoved);
        Assert.AreEqual(9995, result.Overkill);
        Assert.AreEqual(-9995, result.TargetHealthAfter);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(210, boss.CurrentHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, boss.ActionItems.Values.Count(a => a.Contains("entered phase")));
    }

    [DataTestMethod]
    [DataRow(9, 1.0, 1.8)]
    [DataRow(10, 1.075, 2.0)]
    [DataRow(15, 1.15, 9.0)]
    [DataRow(16, 1.156, 10.4)]
    [DataRow(30, 1.24, 30.0)]
    public void ApplyElementalDamage_PhaseTransitions_ApplyLevelBonusesAndRetainDecimalAttack(int level, double attackFactor, double levelBonus)
    {
        var boss = CreateBoss();
        boss.Level = level;
        boss.AttackPower = 100.25M;

        // These are unscaled reference stats captured on the first phase transition.
        var baseAttack = boss.AttackPower;
        var baseHealth = boss.MaxHealth;
        var baseElementalPower = boss.ElementalPower!.Value;

        var healthMultipliers = new[] { 0.70M, 0.50M };
        var attackMultipliers = new[] { 0.75M, 0.60M };

        for (var i = 0; i < 2; i++)
        {
            var result = boss.ApplyElementalDamage(100000M, ElementType.Ice);
            var expectedHealth = (int)Math.Round(baseHealth * healthMultipliers[i] + (decimal)levelBonus, MidpointRounding.AwayFromZero);
            var expectedAttack = baseAttack * (decimal)attackFactor * attackMultipliers[i] + (decimal)levelBonus;
            var expectedElementalPower = (int)Math.Round(baseElementalPower * attackMultipliers[i] + (decimal)levelBonus, MidpointRounding.AwayFromZero);

            Assert.AreEqual(i + 2, boss.CurrentPhase);
            Assert.AreEqual(expectedHealth, boss.MaxHealth);
            Assert.AreEqual(expectedHealth, boss.CurrentHealth);
            Assert.AreEqual(expectedAttack, boss.AttackPower);
            Assert.AreEqual(expectedElementalPower, boss.ElementalPower);
            Assert.AreEqual(5M + 3M * (i + 1), boss.AggressionLevel);
            Assert.AreEqual(i + 1, result.BossPhaseBefore);
            Assert.AreEqual(i + 2, result.BossPhaseAfter);
            Assert.IsTrue(result.BossPhaseTransitioned);
        }
    }

    [TestMethod]
    public void ApplyElementalDamage_PhaseChangedEvent_ObservesRestoredHealthAndUpdatedSkills()
    {
        var boss = CreateBoss();
        var skill = new BossSkill { Phase = 1 };
        boss.Skills.Add(skill);

        var phases = new List<int>();

        boss.PhaseChanged += changedBoss =>
        {
            phases.Add(changedBoss.CurrentPhase);
            Assert.AreSame(boss, changedBoss);
            Assert.AreEqual(changedBoss.MaxHealth, changedBoss.CurrentHealth);
            Assert.AreEqual(changedBoss.CurrentPhase, skill.Phase);
            Assert.IsTrue(changedBoss.ActionItems.Values.Any(a => a.Contains($"entered phase {changedBoss.CurrentPhase}")));
        };

        boss.ApplyElementalDamage(100000M, ElementType.Ice);
        boss.ApplyElementalDamage(100000M, ElementType.Ice);

        var result = boss.ApplyElementalDamage(100000M, ElementType.Ice);

        CollectionAssert.AreEqual(new[] { 2, 3 }, phases.ToArray());
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void ApplyElementalDamage_InvalidInputs_DoNotChangePhaseHealthOrSkillState()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        var skill = new BossSkill { Phase = 1 };
        boss.Skills.Add(skill);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => boss.ApplyElementalDamage(-0.25M, ElementType.Fire));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => boss.ApplyElementalDamage(100M, (ElementType)999));

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.AreEqual(300, boss.MaxHealth);
        Assert.AreEqual(1, skill.Phase);
        Assert.AreEqual(0, boss.ActionItems.Count);
    }

    [TestMethod]
    public void ApplyElementalDamage_DecimalVulnerabilityOverflow_DoesNotTriggerPhaseChange()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.Vulnerability = ElementType.Fire;

        Assert.ThrowsException<OverflowException>(() => boss.ApplyElementalDamage(decimal.MaxValue, ElementType.Fire));

        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(0, boss.ActionItems.Count);
    }

    // ---------------------------------------------------------------------------
    // Boss-specific DoT manager integration
    // ---------------------------------------------------------------------------

    private static ActiveEffect RegisterDoT(BossMonster boss, ElementType element, decimal power, int duration)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(element), power, duration);
        boss.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void ProcessDoTTicks_PhaseTransition_ContinuesWithRemainingEffects()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 5;

        var first = RegisterDoT(boss, ElementType.Fire, 10M, 2);
        var second = RegisterDoT(boss, ElementType.Ice, 3.5M, 2);

        var results = boss.ActiveEffectManager.ProcessDoTTicks(boss);

        Assert.AreEqual(2, results.TickCount);
        Assert.AreEqual(first.EffectId, results.EffectResults[0].EffectId);
        Assert.IsTrue(results.EffectResults[0].BossPhaseTransitioned);
        Assert.AreEqual(5, results.EffectResults[0].ActualHealthRemoved);
        Assert.AreEqual(5, results.EffectResults[0].Overkill);
        Assert.AreEqual(second.EffectId, results.EffectResults[1].EffectId);
        Assert.AreEqual(2, results.EffectResults[1].BossPhaseBefore);
        Assert.AreEqual(2, results.EffectResults[1].BossPhaseAfter);
        Assert.AreEqual(210, results.EffectResults[1].TargetHealthBefore);
        Assert.AreEqual(206, results.EffectResults[1].TargetHealthAfter);
        Assert.AreEqual(206, boss.CurrentHealth);
        Assert.AreEqual(9L, results.TotalActualHealthRemoved);
        Assert.AreEqual(5L, results.TotalOverkill);
        Assert.AreEqual(1, first.RemainingDuration);
        Assert.AreEqual(1, second.RemainingDuration);
        Assert.IsTrue(results.HasCompleteHealthAccounting);
        Assert.IsFalse(results.TargetDied);
        Assert.IsNull(results.LethalTick);
    }

    [TestMethod]
    public void ProcessDoTTicks_FinalPhaseDeath_StopsBeforeRemainingEffects()
    {
        var boss = CreateBoss();
        boss.ApplyElementalDamage(100000M, ElementType.Ice);
        boss.ApplyElementalDamage(100000M, ElementType.Ice);
        boss.CurrentHealth = 2;

        var lethal = RegisterDoT(boss, ElementType.Fire, 3M, 1);
        var unprocessed = RegisterDoT(boss, ElementType.Ice, 10M, 2);

        var results = boss.ActiveEffectManager.ProcessDoTTicks(boss);

        Assert.AreEqual(1, results.TickCount);
        Assert.IsTrue(results.TargetDied);
        Assert.IsNotNull(results.LethalTick);
        Assert.AreEqual(lethal.EffectId, results.LethalTick.EffectId);
        Assert.AreEqual(3, results.LethalTick.BossPhaseBefore);
        Assert.AreEqual(3, results.LethalTick.BossPhaseAfter);
        Assert.IsFalse(results.LethalTick.BossPhaseTransitioned);
        Assert.AreEqual(2L, results.TotalActualHealthRemoved);
        Assert.AreEqual(1L, results.TotalOverkill);
        Assert.AreEqual(-1, boss.CurrentHealth);
        Assert.AreEqual(1, results.ExpiredEffects.Count);
        Assert.AreSame(lethal, results.ExpiredEffects.Single());
        Assert.AreEqual(2, unprocessed.RemainingDuration);
        Assert.AreSame(unprocessed, boss.ActiveEffectManager.GetById(unprocessed.EffectId));
    }
}