using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class DamageCalculatorTests
{
    [TestMethod]
    public void MartialDamage_UsesDefense()
    {
        var damageType = DamageType.Martial;
        var power = 10M;
        var defense = 5M;
        var expectedDamage = 5M;

        var actualDamage = DamageCalculator.CalculateStandardDamage(power, damageType, defense, 0);
        
        Assert.AreEqual(expectedDamage, actualDamage);
    }
    
    [TestMethod]
    public void MagicDamage_UsesResistance()
    {
        var damageType = DamageType.Magical;
        var power = 10M;
        var resistance = 5M;
        var expectedDamage = 5M;

        var actualDamage = DamageCalculator.CalculateStandardDamage(power, damageType, 0, resistance);
        
        Assert.AreEqual(expectedDamage, actualDamage);
    }

    [TestMethod]
    public void HybridDamage_DefenseHigher_UsesHalfDefense()
    {
        var damageType = DamageType.Hybrid;
        var power = 10M;
        var defense = 10M;
        var resistance = 5M;
        var expectedDamage = 5M;

        var actualDamage = DamageCalculator.CalculateStandardDamage(power, damageType, defense, resistance);
        
        Assert.AreEqual(expectedDamage, actualDamage);
    }

    [TestMethod]
    public void HybridDamage_ResistanceHigher_UsesHalfResistance()
    {
        var damageType = DamageType.Hybrid;
        var power = 10M;
        var defense = 5M;
        var resistance = 10M;
        var expectedDamage = 5M;

        var actualDamage = DamageCalculator.CalculateStandardDamage(power, damageType, defense, resistance);
        
        Assert.AreEqual(expectedDamage, actualDamage);
    }

    [TestMethod]
    public void Damage_WhenFullyMitigated_ReturnsMinimumOne()
    {
        var damageType = DamageType.Magical;
        var power = 5M;
        var resistance = 10M;
        var expectedDamage = 1M;

        var actualDamage = DamageCalculator.CalculateStandardDamage(power, damageType, 0, resistance);
        
        Assert.AreEqual(expectedDamage, actualDamage);
    }

    [TestMethod]
    public void ZeroDamage_ThrowsArgumentOutOfRangeException()
    {
        var attack = new AttackDamage(0, DamageType.Magical, 0, null);
        
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => DamageCalculator.ValidateInputs(attack));
    }

    [TestMethod]
    public void NegativeDamage_ThrowsArgumentOutOfRangeException()
    {
        var attack = new AttackDamage(-10, DamageType.Magical, 0, null);
        
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => DamageCalculator.ValidateInputs(attack));
    }
    
    [TestMethod]
    public void UndefinedDamageType_ThrowsArgumentOutOfRangeException()
    {
        var attack = new AttackDamage(10, (DamageType)999, 0, null);
        
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => DamageCalculator.ValidateInputs(attack));
    }

    // ── Monster Primordial Damage: Neutral (1.0×) ──
    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Lightning, ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Ice, ElementType.Fire, ElementType.Nature)]
    [DataRow(ElementType.Nature, ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Radiance, ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Abyssal, ElementType.Fire, ElementType.Ice)]
    public void MonsterPrimordial_Neutral_ReturnsBaseDamage(
        ElementType incoming,
        ElementType resilience,
        ElementType vulnerability)
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(
            10, incoming, resilience, vulnerability);

        Assert.AreEqual(10M, actual);
    }

    // ── Monster Primordial Damage: Resilience (0.5×) ──
    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Lightning, ElementType.Ice)]
    [DataRow(ElementType.Ice, ElementType.Fire)]
    [DataRow(ElementType.Nature, ElementType.Fire)]
    [DataRow(ElementType.Radiance, ElementType.Fire)]
    [DataRow(ElementType.Abyssal, ElementType.Fire)]
    public void MonsterPrimordial_Resilient_AppliesHalfMultiplier(
        ElementType incoming,
        ElementType vulnerability)
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(
            10, incoming, incoming, vulnerability);

        Assert.AreEqual(5M, actual);
    }

    // ── Monster Primordial Damage: Vulnerability (1.5×) ──
    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Lightning, ElementType.Ice)]
    [DataRow(ElementType.Ice, ElementType.Fire)]
    [DataRow(ElementType.Nature, ElementType.Fire)]
    [DataRow(ElementType.Radiance, ElementType.Fire)]
    [DataRow(ElementType.Abyssal, ElementType.Fire)]
    public void MonsterPrimordial_Vulnerable_AppliesOnePointFiveMultiplier(
        ElementType incoming,
        ElementType resilience)
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(
            10, incoming, resilience, incoming);

        Assert.AreEqual(15M, actual);
    }

    // ── Monster Primordial Damage: Decimal Precision ──

    [TestMethod]
    public void MonsterPrimordial_Resilience_PreservesFractionalDamage()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(7, ElementType.Fire, ElementType.Fire, ElementType.Ice);
        Assert.AreEqual(3.5M, actual);
    }

    [TestMethod]
    public void MonsterPrimordial_Vulnerability_PreservesFractionalDamage()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(7M, ElementType.Fire, ElementType.Ice, ElementType.Fire);
        Assert.AreEqual(10.5M, actual);
    }

    // ── Monster Primordial Damage: Zero Damage Edge Cases ──

    [TestMethod]
    public void MonsterPrimordial_ZeroIncomingDamage_ReturnsZero()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(0, ElementType.Fire, ElementType.Fire, ElementType.Ice);
        Assert.AreEqual(0M, actual);
    }

    [TestMethod]
    public void MonsterPrimordial_ResilienceOneDamage_ReturnsHalf()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(1M, ElementType.Fire, ElementType.Fire, ElementType.Ice);
        Assert.AreEqual(0.5M, actual);
    }

    // ── Monster Primordial Damage: Null Resilience/Vulnerability ──

    [TestMethod]
    public void MonsterPrimordial_NullResilienceAndVulnerability_ReturnsBaseDamage()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(10, ElementType.Fire, null, null);
        Assert.AreEqual(10M, actual);
    }

    [TestMethod]
    public void MonsterPrimordial_NullResilience_AppliesVulnerability()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(10, ElementType.Fire, null, ElementType.Fire);
        Assert.AreEqual(15M, actual);
    }

    [TestMethod]
    public void MonsterPrimordial_NullVulnerability_AppliesResilience()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(10, ElementType.Fire, ElementType.Fire, null);
        Assert.AreEqual(5M, actual);
    }

    // ── Monster Primordial Damage: Resilience takes priority over Vulnerability ──

    [TestMethod]
    public void MonsterPrimordial_ResilienceMatchesIncoming_TakesPriorityOverVulnerability()
    {
        var actual = DamageCalculator.CalculateMonsterPrimordialDamage(10M, ElementType.Fire, ElementType.Fire, ElementType.Fire);
        Assert.AreEqual(5M, actual);
    }

    // ── Player Primordial Damage: No Mitigation ──

    [TestMethod]
    public void PlayerPrimordial_ZeroResilience_ReturnsBaseDamage()
    {
        var actual = DamageCalculator.CalculatePlayerPrimordialDamage(10, 0);
        Assert.AreEqual(10M, actual);
    }

    // ── Player Primordial Damage: Partial Mitigation ──

    [TestMethod]
    public void PlayerPrimordial_PartialMitigation_SubtractsResilience()
    {
        var actual = DamageCalculator.CalculatePlayerPrimordialDamage(10, 4);
        Assert.AreEqual(6M, actual);
    }

    // ── Player Primordial Damage: Full Mitigation ──

    [TestMethod]
    public void PlayerPrimordial_FullMitigation_ReturnsZero()
    {
        var actual = DamageCalculator.CalculatePlayerPrimordialDamage(10, 10);
        Assert.AreEqual(0M, actual);
    }

    [TestMethod]
    public void PlayerPrimordial_ExcessMitigation_ReturnsZero()
    {
        var actual = DamageCalculator.CalculatePlayerPrimordialDamage(10, 15);
        Assert.AreEqual(0M, actual);
    }

    // ── Player Primordial Damage: Zero Incoming ──

    [TestMethod]
    public void PlayerPrimordial_ZeroIncomingDamage_ReturnsZero()
    {
        var actual = DamageCalculator.CalculatePlayerPrimordialDamage(0, 5);
        Assert.AreEqual(0M, actual);
    }
    
    [TestMethod]
    public void StandardDamageOnly_IsValid()
    {
        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        DamageCalculator.ValidateInputs(attack);
    }

    [TestMethod]
    public void ElementalDamageOnly_IsValid()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 10, ElementType.Fire);

        DamageCalculator.ValidateInputs(attack);
    }

    [TestMethod]
    public void CombinedDamage_IsValid()
    {
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);

        DamageCalculator.ValidateInputs(attack);
    }
    
    [TestMethod]
    public void ElementalDamageWithoutElement_ThrowsArgumentOutOfRangeException()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 10, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => DamageCalculator.ValidateInputs(attack));
    }
    
    [TestMethod]
    public void NegativeElementalDamage_ThrowsArgumentOutOfRangeException()
    {
        var attack = new AttackDamage(0, DamageType.Magical, -10, ElementType.Fire);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => DamageCalculator.ValidateInputs(attack));
    }
    

    // ── Standard damage precision and validation ──

    [DataTestMethod]
    [DataRow(DamageType.Martial, 7.5)]
    [DataRow(DamageType.Magical, 3.75)]
    [DataRow(DamageType.Hybrid, 7.0)]
    public void CalculateStandardDamage_FractionalMitigation_PreservesPrecision(DamageType damageType, double expectedDamage)
    {
        var actual = DamageCalculator.CalculateStandardDamage(10.25M, damageType, 2.75M, 6.5M);

        Assert.AreEqual((decimal)expectedDamage, actual);
    }

    [TestMethod]
    public void CalculateStandardDamage_HybridEqualMitigation_UsesHalfOfEitherStat()
    {
        var actual = DamageCalculator.CalculateStandardDamage(10M, DamageType.Hybrid, 5.5M, 5.5M);

        Assert.AreEqual(7.25M, actual);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void CalculateStandardDamage_ZeroIncomingDamage_ReturnsZero(DamageType damageType)
    {
        Assert.AreEqual(0M, DamageCalculator.CalculateStandardDamage(0M, damageType, 50M, 30M));
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void CalculateStandardDamage_PositiveDamageBelowOne_ReturnsMinimumOne(DamageType damageType)
    {
        Assert.AreEqual(1M, DamageCalculator.CalculateStandardDamage(0.25M, damageType, 0M, 0M));
    }

    [TestMethod]
    public void CalculateStandardDamage_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateStandardDamage(-0.25M, DamageType.Martial, 0M, 0M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateStandardDamage(10M, DamageType.Martial, -0.25M, 0M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateStandardDamage(10M, DamageType.Magical, 0M, -0.25M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateStandardDamage(10M, (DamageType)999, 0M, 0M));
    }

    // ── Elemental precision and validation ──

    [TestMethod]
    public void MonsterPrimordial_FractionalIncomingDamage_PreservesPrecision()
    {
        const decimal incoming = 7.25M;

        Assert.AreEqual(7.25M, DamageCalculator.CalculateMonsterPrimordialDamage(incoming, ElementType.Fire, null, null));
        Assert.AreEqual(3.625M, DamageCalculator.CalculateMonsterPrimordialDamage(incoming, ElementType.Fire, ElementType.Fire, null));
        Assert.AreEqual(10.875M, DamageCalculator.CalculateMonsterPrimordialDamage(incoming, ElementType.Fire, null, ElementType.Fire));
    }

    [TestMethod]
    public void MonsterPrimordial_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateMonsterPrimordialDamage(-0.25M, ElementType.Fire, null, null));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateMonsterPrimordialDamage(10M, (ElementType)999, null, null));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateMonsterPrimordialDamage(10M, ElementType.Fire, (ElementType)999, null));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculateMonsterPrimordialDamage(10M, ElementType.Fire, null, (ElementType)999));
    }

    [TestMethod]
    public void MonsterPrimordial_VulnerabilityCanExceedIntMaxValue_BeforeFinalResolution()
    {
        var result = DamageCalculator.CalculateMonsterPrimordialDamage(int.MaxValue, ElementType.Fire, null, ElementType.Fire);

        Assert.AreEqual(3221225470.5M, result);
        Assert.AreEqual(int.MaxValue, DamageCalculator.RoundFinalDamage(result));
    }

    [TestMethod]
    public void MonsterPrimordial_VulnerabilityDecimalOverflow_Throws()
    {
        Assert.ThrowsException<OverflowException>(() =>
            DamageCalculator.CalculateMonsterPrimordialDamage(decimal.MaxValue, ElementType.Fire, null, ElementType.Fire));
    }

    [TestMethod]
    public void PlayerPrimordial_FractionalDamageAfterResilience_PreservesPrecision()
    {
        Assert.AreEqual(2.75M, DamageCalculator.CalculatePlayerPrimordialDamage(7.75M, 5));
        Assert.AreEqual(0.25M, DamageCalculator.CalculatePlayerPrimordialDamage(5.25M, 5));
        Assert.AreEqual(0M, DamageCalculator.CalculatePlayerPrimordialDamage(4.75M, 5));
    }

    [TestMethod]
    public void PlayerPrimordial_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculatePlayerPrimordialDamage(-0.25M, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.CalculatePlayerPrimordialDamage(10M, -1));
    }

    // ── Combined damage calculations ──

    [TestMethod]
    public void CalculateMonsterDamage_CombinedAttack_PreservesBothFractionalComponents()
    {
        var attack = new AttackDamage(10.25M, DamageType.Hybrid, 7.25M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(2.75M, 6.5M, null, ElementType.Fire);

        var result = DamageCalculator.CalculateMonsterDamage(attack, modifiers);

        Assert.AreEqual(7M, result.StandardDamage);
        Assert.AreEqual(10.875M, result.ElementalDamage);
        Assert.AreEqual(10.25M, attack.StandardDamage);
        Assert.AreEqual(7.25M, attack.ElementalDamage);
    }

    [TestMethod]
    public void CalculatePlayerDamage_CombinedAttack_PreservesBothFractionalComponents()
    {
        var attack = new AttackDamage(10.25M, DamageType.Martial, 7.75M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(2.75M, 6.5M, 5);

        var result = DamageCalculator.CalculatePlayerDamage(attack, modifiers);

        Assert.AreEqual(7.5M, result.StandardDamage);
        Assert.AreEqual(2.75M, result.ElementalDamage);
        Assert.AreEqual(10.25M, attack.StandardDamage);
        Assert.AreEqual(7.75M, attack.ElementalDamage);
    }

    [TestMethod]
    public void CalculateMonsterDamage_ElementalOnly_DoesNotIntroduceStandardDamage()
    {
        var attack = new AttackDamage(0M, DamageType.Martial, 7M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(50M, 30M, ElementType.Fire, null);

        var result = DamageCalculator.CalculateMonsterDamage(attack, modifiers);

        Assert.AreEqual(0M, result.StandardDamage);
        Assert.AreEqual(3.5M, result.ElementalDamage);
    }

    [TestMethod]
    public void CalculatePlayerDamage_ElementalOnly_DoesNotIntroduceStandardDamage()
    {
        var attack = new AttackDamage(0M, DamageType.Magical, 5.5M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(50M, 30M, 5);

        var result = DamageCalculator.CalculatePlayerDamage(attack, modifiers);

        Assert.AreEqual(0M, result.StandardDamage);
        Assert.AreEqual(0.5M, result.ElementalDamage);
    }

    [TestMethod]
    public void CalculateCombinedDamage_StandardOnly_ReturnsZeroElementalDamage()
    {
        var attack = new AttackDamage(10.5M, DamageType.Magical, 0M, null);

        var monster = DamageCalculator.CalculateMonsterDamage(attack, new MonsterDamageModifiers(5M, 2.25M, ElementType.Fire, null));
        var player = DamageCalculator.CalculatePlayerDamage(attack, new PlayerDamageModifiers(5M, 2.25M, 10));

        Assert.AreEqual(8.25M, monster.StandardDamage);
        Assert.AreEqual(0M, monster.ElementalDamage);
        Assert.AreEqual(8.25M, player.StandardDamage);
        Assert.AreEqual(0M, player.ElementalDamage);
    }

    [TestMethod]
    public void CalculateCombinedDamage_InvalidAttackOrModifiers_Throws()
    {
        var validAttack = new AttackDamage(10M, DamageType.Martial, 0M, null);
        var invalidAttack = new AttackDamage(0M, DamageType.Martial, 0M, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            DamageCalculator.CalculateMonsterDamage(invalidAttack, new MonsterDamageModifiers(0M, 0M, null, null)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            DamageCalculator.CalculatePlayerDamage(invalidAttack, new PlayerDamageModifiers(0M, 0M, 0)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            DamageCalculator.CalculateMonsterDamage(validAttack, new MonsterDamageModifiers(-1M, 0M, null, null)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            DamageCalculator.CalculatePlayerDamage(validAttack, new PlayerDamageModifiers(0M, 0M, -1)));
    }

    // ── Blinded bonus ──

    [TestMethod]
    public void ApplyBlindedBonus_ZeroBonus_ReturnsOriginalAttack()
    {
        var attack = new AttackDamage(10.5M, DamageType.Hybrid, 5.25M, ElementType.Fire);

        Assert.AreSame(attack, DamageCalculator.ApplyBlindedBonus(attack, 0M));
    }

    [TestMethod]
    public void ApplyBlindedBonus_StandardOnly_AppliesEntireFractionalBonus()
    {
        var attack = new AttackDamage(10.25M, DamageType.Martial, 0M, null);

        var result = DamageCalculator.ApplyBlindedBonus(attack, 2.5M);

        Assert.AreEqual(new AttackDamage(12.75M, DamageType.Martial, 0M, null), result);
        Assert.AreEqual(10.25M, attack.StandardDamage);
    }

    [TestMethod]
    public void ApplyBlindedBonus_ElementalOnly_AppliesEntireFractionalBonus()
    {
        var attack = new AttackDamage(0M, DamageType.Magical, 7.25M, ElementType.Ice);

        var result = DamageCalculator.ApplyBlindedBonus(attack, 2.5M);

        Assert.AreEqual(new AttackDamage(0M, DamageType.Magical, 9.75M, ElementType.Ice), result);
        Assert.AreEqual(7.25M, attack.ElementalDamage);
    }

    [DataTestMethod]
    [DataRow(5.0, 12.5, 10.5)]
    [DataRow(2.5, 11.25, 9.25)]
    public void ApplyBlindedBonus_CombinedDamage_SplitsBonusEvenlyWithoutRounding(double bonus, double standard, double elemental)
    {
        var attack = new AttackDamage(10M, DamageType.Hybrid, 8M, ElementType.Fire);

        var result = DamageCalculator.ApplyBlindedBonus(attack, (decimal)bonus);

        Assert.AreEqual((decimal)standard, result.StandardDamage);
        Assert.AreEqual((decimal)elemental, result.ElementalDamage);
        Assert.AreEqual((decimal)bonus, result.StandardDamage + result.ElementalDamage - 18M);
        Assert.AreEqual(DamageType.Hybrid, result.DamageType);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.AreEqual(new AttackDamage(10M, DamageType.Hybrid, 8M, ElementType.Fire), attack);
    }

    [TestMethod]
    public void ApplyBlindedBonus_NullAttackOrNegativeBonus_Throws()
    {
        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        Assert.ThrowsException<ArgumentNullException>(() => DamageCalculator.ApplyBlindedBonus(null!, 1M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ApplyBlindedBonus(attack, -0.25M));
    }

    [TestMethod]
    public void ApplyBlindedBonus_DecimalOverflow_DoesNotMutateOriginalAttack()
    {
        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        Assert.ThrowsException<OverflowException>(() => DamageCalculator.ApplyBlindedBonus(attack, decimal.MaxValue));

        Assert.AreEqual(new AttackDamage(10M, DamageType.Martial, 0M, null), attack);
    }

    // ── Final rounding ──

    [DataTestMethod]
    [DataRow(0.0, 0)]
    [DataRow(0.49, 0)]
    [DataRow(0.5, 1)]
    [DataRow(1.49, 1)]
    [DataRow(1.5, 2)]
    [DataRow(3.5, 4)]
    [DataRow(10.5, 11)]
    public void RoundFinalDamage_RoundsMidpointsAwayFromZero(double damage, int expected)
    {
        Assert.AreEqual(expected, DamageCalculator.RoundFinalDamage((decimal)damage));
    }

    [TestMethod]
    public void RoundFinalDamage_ExceedsIntMaxValue_ClampsSafely()
    {
        Assert.AreEqual(int.MaxValue - 1, DamageCalculator.RoundFinalDamage(2147483646.49M));
        Assert.AreEqual(int.MaxValue, DamageCalculator.RoundFinalDamage(2147483646.5M));
        Assert.AreEqual(int.MaxValue, DamageCalculator.RoundFinalDamage(2147483647.5M));
        Assert.AreEqual(int.MaxValue, DamageCalculator.RoundFinalDamage(decimal.MaxValue));
    }

    [TestMethod]
    public void RoundFinalDamage_NegativeDamage_Throws()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.RoundFinalDamage(-0.25M));
    }

    // ── Input and modifier validation ──

    [TestMethod]
    public void ValidateInputs_NullAttack_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => DamageCalculator.ValidateInputs(null!));
    }

    [TestMethod]
    public void ValidateInputs_UndefinedElementWithPositiveElementalDamage_Throws()
    {
        var attack = new AttackDamage(0M, DamageType.Martial, 0.25M, (ElementType)999);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidateInputs(attack));
    }

    [TestMethod]
    public void ValidateInputs_FractionalPositiveComponents_AreValid()
    {
        DamageCalculator.ValidateInputs(new AttackDamage(0.25M, DamageType.Martial, 0M, null));
        DamageCalculator.ValidateInputs(new AttackDamage(0M, DamageType.Magical, 0.25M, ElementType.Fire));
        DamageCalculator.ValidateInputs(new AttackDamage(0.25M, DamageType.Hybrid, 0.25M, ElementType.Fire));
    }

    [TestMethod]
    public void ValidateMonsterModifiers_NonnegativeFractionalMitigationAndValidElements_AreValid()
    {
        DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(0M, 0M, null, null));
        DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(2.75M, 6.5M, ElementType.Fire, ElementType.Ice));
    }

    [TestMethod]
    public void ValidateMonsterModifiers_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => DamageCalculator.ValidateMonsterModifiers(null!));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(-0.25M, 0M, null, null)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(0M, -0.25M, null, null)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(0M, 0M, (ElementType)999, null)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidateMonsterModifiers(new MonsterDamageModifiers(0M, 0M, null, (ElementType)999)));
    }

    [TestMethod]
    public void ValidatePlayerModifiers_NonnegativeFractionalMitigation_IsValid()
    {
        DamageCalculator.ValidatePlayerModifiers(new PlayerDamageModifiers(0M, 0M, 0));
        DamageCalculator.ValidatePlayerModifiers(new PlayerDamageModifiers(2.75M, 6.5M, 5));
    }

    [TestMethod]
    public void ValidatePlayerModifiers_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => DamageCalculator.ValidatePlayerModifiers(null!));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidatePlayerModifiers(new PlayerDamageModifiers(-0.25M, 0M, 0)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidatePlayerModifiers(new PlayerDamageModifiers(0M, -0.25M, 0)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => DamageCalculator.ValidatePlayerModifiers(new PlayerDamageModifiers(0M, 0M, -1)));
    }
}