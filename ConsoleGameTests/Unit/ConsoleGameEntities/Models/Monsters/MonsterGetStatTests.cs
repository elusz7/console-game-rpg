using System.IO;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterGetStatTests
{
    private static Monster CreateMonster()
    {
        return new Monster
        {
            Level = 1,
            AttackPower = 100,
            DefensePower = 50,
            Resistance = 30,
            AggressionLevel = 10,
            MaxHealth = 200,
            CurrentHealth = 200,
            DodgeChance = 0
        };
    }
    
    private static ActiveEffect CreateStatusEffect(
        ElementalStatusEffectType statusType,
        decimal power,
        int duration = 3)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(statusType),
            power,
            duration);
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

    private static ActiveEffect RegisterSupportModifier(Monster monster, StatType stat, SupportEffectType type, decimal power, int duration = 3)
    {
        var skill = CreateSupportSkill(stat, type);
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill),
            power, duration, sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void GetStat_ReturnsCorrectStat()
    {
        var monster = CreateMonster();
        monster.AttackPower = 10;

        var attack = monster.GetStat(StatType.Attack);

        Assert.AreEqual(10M, attack);
    }

    [TestMethod]
    public void GetStat_InvalidStat_Throws()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<StatTypeException>(() => monster.GetStat((StatType)999));
    }
    
    [TestMethod]
    public void GetStat_ReturnsBaseDefense()
    {
        var monster = CreateMonster();

        Assert.AreEqual(50M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_ReturnsBaseResistance()
    {
        var monster = CreateMonster();

        Assert.AreEqual(30M, monster.GetStat(StatType.Resistance));
    }

    [TestMethod]
    public void GetStat_ReturnsBaseSpeed()
    {
        var monster = CreateMonster();

        Assert.AreEqual(10M, monster.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_ReturnsCurrentHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 75;

        Assert.AreEqual(75M, monster.GetStat(StatType.Health));
    }
    
    [TestMethod]
    public void GetStat_Charred_ReducesDefense()
    {
        var monster = CreateMonster();

        var effect = CreateStatusEffect(ElementalStatusEffectType.Charred, 15);
        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(35M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_Shocked_ReducesResistance()
    {
        var monster = CreateMonster();

        var effect = CreateStatusEffect(ElementalStatusEffectType.Shocked, 10);
        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(20M, monster.GetStat(StatType.Resistance));
    }

    [TestMethod]
    public void GetStat_Snared_ReducesSpeed()
    {
        var monster = CreateMonster();

        var effect = CreateStatusEffect(ElementalStatusEffectType.Snared, 4);
        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, monster.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetStat_Charred_CannotReduceDefenseBelowZero()
    {
        var monster = CreateMonster();

        monster.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Charred, 100));

        Assert.AreEqual(0M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_Shocked_CannotReduceResistanceBelowZero()
    {
        var monster = CreateMonster();

        monster.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Shocked, 100));

        Assert.AreEqual(0M, monster.GetStat(StatType.Resistance));
    }

    [TestMethod]
    public void GetStat_Snared_CannotReduceSpeedBelowZero()
    {
        var monster = CreateMonster();

        monster.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Snared, 100));

        Assert.AreEqual(0M, monster.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetStat_AfterRemovingEffect_RestoresBaseStat()
    {
        var monster = CreateMonster();

        var effect = CreateStatusEffect(ElementalStatusEffectType.Charred, 15);
        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(35M, monster.GetStat(StatType.Defense));

        monster.ActiveEffectManager.RemoveById(effect.EffectId);

        Assert.AreEqual(50M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_AfterStrongerEffectRefresh_UsesUpdatedPower()
    {
        var monster = CreateMonster();

        var original = CreateStatusEffect(ElementalStatusEffectType.Charred, 10);
        monster.ActiveEffectManager.Register(original);

        Assert.AreEqual(40M, monster.GetStat(StatType.Defense));

        var stronger = CreateStatusEffect(ElementalStatusEffectType.Charred, 20);
        monster.ActiveEffectManager.Register(stronger);

        Assert.AreEqual(30M, monster.GetStat(StatType.Defense));
    }
    
    [TestMethod]
    public void GetStat_Martial_UsesAttackModifier()
    {
        var monster = CreateMonster();
        monster.DamageType = DamageType.Martial;

        var skill = CreateSupportSkill(StatType.Attack, SupportEffectType.Boost);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 10,
            duration: 3,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(110M, monster.GetStat(StatType.Attack));
    }

    [TestMethod]
    public void GetStat_Magical_UsesMagicModifier()
    {
        var monster = CreateMonster();
        monster.DamageType = DamageType.Magical;

        var skill = CreateSupportSkill(StatType.Magic, SupportEffectType.Boost);


        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 10,
            duration: 3,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(110M, monster.GetStat(StatType.Magic));
    }

    [TestMethod]
    public void GetEffectiveOffensiveStat_Hybrid_AveragesAttackAndMagicModifiers()
    {
        var monster = CreateMonster();
        monster.DamageType = DamageType.Hybrid;
        monster.AttackPower = 100;

        var attackSkill = CreateSupportSkill(StatType.Attack, SupportEffectType.Boost);
        var attackEffect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(attackSkill),
            power: 10,
            duration: 3,
            sourceSkill: attackSkill);
        
        var magicSkill = CreateSupportSkill(StatType.Magic, SupportEffectType.Boost);
        var magicEffect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(magicSkill),
            power: 30,
            duration: 3,
            sourceSkill: magicSkill);

        monster.ActiveEffectManager.Register(attackEffect);
        monster.ActiveEffectManager.Register(magicEffect);

        Assert.AreEqual(110M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(130M, monster.GetStat(StatType.Magic));
        Assert.AreEqual(120M, monster.GetEffectiveOffensiveStat(DamageType.Hybrid));
    }
    
    [TestMethod]
    public void GetStat_SupportStatModifier_ZeroBaseSpeed_CannotBoost()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 50;
        monster.AggressionLevel = 0;

        var skill = CreateSupportSkill(StatType.Speed, SupportEffectType.Boost);
        
        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 5,
            duration: 3,
            sourceSkill: skill);
        
        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(0M, monster.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetStat_SupportStatModifier_AppliesSpeedReduction()
    {
        var monster = CreateMonster();
        monster.AggressionLevel = 10;

        var skill = CreateSupportSkill(StatType.Speed, SupportEffectType.Reduce);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 4,
            duration: 3,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        Assert.AreEqual(6M, monster.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void GetEffectiveOffensiveStat_Hybrid_CombinesAttackAndMagicBoostsAndReductions()
    {
        var monster = CreateMonster();
        monster.DamageType = DamageType.Hybrid;
        monster.AttackPower = 100;

        var attackBoostSkill = CreateSupportSkill(StatType.Attack, SupportEffectType.Boost);
        var attackBoost = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(attackBoostSkill),
            power: 10,
            duration: 3,
            sourceSkill: attackBoostSkill);

        var magicReductionSkill = CreateSupportSkill(StatType.Magic, SupportEffectType.Reduce);
        var magicReduction = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(magicReductionSkill),
            power: 10,
            duration: 3,
            sourceSkill: magicReductionSkill);

        monster.ActiveEffectManager.Register(attackBoost);
        monster.ActiveEffectManager.Register(magicReduction);

        Assert.AreEqual(110M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(90M, monster.GetStat(StatType.Magic));
        Assert.AreEqual(100M, monster.GetEffectiveOffensiveStat(DamageType.Hybrid));
    }

    [TestMethod]
    public void GetStat_SupportStatModifier_PositiveBaseSpeed_AppliesFractionalBonus()
    {
        var monster = CreateMonster();
        monster.AggressionLevel = 10.25M;

        RegisterSupportModifier(monster, StatType.Speed, SupportEffectType.Boost, 4.5M);

        Assert.AreEqual(14.75M, monster.GetStat(StatType.Speed));
        Assert.AreEqual(10.25M, monster.AggressionLevel);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, 100.25)]
    [DataRow(StatType.Magic, 100.25)]
    [DataRow(StatType.Defense, 50.5)]
    [DataRow(StatType.Resistance, 30.75)]
    [DataRow(StatType.Speed, 10.125)]
    [DataRow(StatType.Health, 75.0)]
    public void GetBaseStat_ReturnsUnmodifiedStatWithDecimalPrecision(StatType stat, double expected)
    {
        var monster = CreateMonster();
        monster.AttackPower = 100.25M;
        monster.DefensePower = 50.5M;
        monster.Resistance = 30.75M;
        monster.AggressionLevel = 10.125M;
        monster.CurrentHealth = 75;

        RegisterSupportModifier(monster, stat, SupportEffectType.Boost, 5.25M);

        Assert.AreEqual((decimal)expected, monster.GetBaseStat(stat));
    }

    [TestMethod]
    public void GetBaseStat_InvalidStat_ThrowsStatTypeException()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<StatTypeException>(() => monster.GetBaseStat((StatType)999));
    }

    [TestMethod]
    public void GetStat_NegativeNonHealthBaseStats_ClampToZero()
    {
        var monster = CreateMonster();
        monster.AttackPower = -1.25M;
        monster.DefensePower = -2M;
        monster.Resistance = -3M;
        monster.AggressionLevel = -4M;

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 10M);

        Assert.AreEqual(-1.25M, monster.GetBaseStat(StatType.Attack));
        Assert.AreEqual(0M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(0M, monster.GetStat(StatType.Magic));
        Assert.AreEqual(0M, monster.GetStat(StatType.Defense));
        Assert.AreEqual(0M, monster.GetStat(StatType.Resistance));
        Assert.AreEqual(0M, monster.GetStat(StatType.Speed));
    }

    [TestMethod]
    public void GetStat_Health_IgnoresSupportModifiersAndPreservesCurrentHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = -5;

        RegisterSupportModifier(monster, StatType.Health, SupportEffectType.Boost, 25M);
        RegisterSupportModifier(monster, StatType.Health, SupportEffectType.Reduce, 15M);

        Assert.AreEqual(-5M, monster.GetBaseStat(StatType.Health));
        Assert.AreEqual(-5M, monster.GetStat(StatType.Health));
        Assert.AreEqual(200, monster.MaxHealth);

        monster.CurrentHealth = 75;

        Assert.AreEqual(75M, monster.GetStat(StatType.Health));
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 112.75)]
    [DataRow(DamageType.Magical, 92.75)]
    [DataRow(DamageType.Hybrid, 102.75)]
    public void GetEffectiveOffensiveStat_UsesRequestedDamageTypeAndIndependentModifiers(DamageType damageType, double expected)
    {
        var monster = CreateMonster();
        monster.DamageType = DamageType.Hybrid;
        monster.AttackPower = 100.25M;

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 12.5M);
        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Reduce, 7.5M);

        Assert.AreEqual(112.75M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(92.75M, monster.GetStat(StatType.Magic));
        Assert.AreEqual((decimal)expected, monster.GetEffectiveOffensiveStat(damageType));
        Assert.AreEqual(100.25M, monster.AttackPower);
    }

    [TestMethod]
    public void GetEffectiveOffensiveStat_InvalidDamageType_ThrowsInvalidDataException()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<InvalidDataException>(() => monster.GetEffectiveOffensiveStat((DamageType)999));
    }

    [TestMethod]
    public void GetStat_AggregateBoostsAndReductions_AreCappedIndependently()
    {
        var monster = CreateMonster();
        monster.AttackPower = 10.5M;

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 7M);
        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 8M);

        // Boosts are capped at 100% of base power.
        Assert.AreEqual(21M, monster.GetStat(StatType.Attack));

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Reduce, 4M);
        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Reduce, 5M);

        // Reductions are capped separately at 60% of base power.
        Assert.AreEqual(14.7M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(10.5M, monster.GetStat(StatType.Magic));
    }

    [TestMethod]
    public void GetStat_FractionalReductionCap_PreservesDecimalPrecision()
    {
        var monster = CreateMonster();
        monster.AttackPower = 1.25M;

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Reduce, 2M);

        Assert.AreEqual(0.5M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(1.25M, monster.AttackPower);
    }

    [TestMethod]
    public void GetStat_SupportAndElementalStatusModifiers_CombineAndClamp()
    {
        var monster = CreateMonster();
        monster.DefensePower = 10.5M;

        RegisterSupportModifier(monster, StatType.Defense, SupportEffectType.Boost, 20M);
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Charred, 15.25M));

        Assert.AreEqual(5.75M, monster.GetStat(StatType.Defense));

        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Charred, 30M));

        Assert.AreEqual(0M, monster.GetStat(StatType.Defense));
        Assert.AreEqual(10.5M, monster.DefensePower);
    }

    [TestMethod]
    public void GetStat_SupportAndElementalEffectsExpireOnSeparateSchedules()
    {
        var monster = CreateMonster();

        RegisterSupportModifier(monster, StatType.Defense, SupportEffectType.Boost, 7.25M, duration: 1);
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Charred, 3.5M, duration: 1));

        Assert.AreEqual(53.75M, monster.GetStat(StatType.Defense));

        var roundStartEffectIds = monster.ActiveEffectManager.CaptureRoundBasedEffects();
        monster.ActiveEffectManager.TickTurnBased();

        Assert.AreEqual(57.25M, monster.GetStat(StatType.Defense));

        monster.ActiveEffectManager.TickRoundBased(roundStartEffectIds);

        Assert.AreEqual(50M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void GetStat_CorruptedAndBlinded_DoNotChangeEffectiveOffensiveStats()
    {
        var monster = CreateMonster();
        monster.AttackPower = 100.25M;

        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Corrupted, 10.5M));
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Blinded, 7.25M));

        Assert.AreEqual(100.25M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(100.25M, monster.GetStat(StatType.Magic));
        Assert.AreEqual(100.25M, monster.GetEffectiveOffensiveStat(DamageType.Hybrid));
    }

    [TestMethod]
    public void GetEffectiveDodgeChance_UsesEffectiveSpeedWithoutEarlyRounding()
    {
        var monster = CreateMonster();
        monster.DodgeChance = 0.025M;
        monster.AggressionLevel = 10.5M;

        RegisterSupportModifier(monster, StatType.Speed, SupportEffectType.Boost, 2.25M);
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Snared, 1.5M));

        Assert.AreEqual(11.25M, monster.GetStat(StatType.Speed));
        Assert.AreEqual(0.1375M, monster.GetEffectiveDodgeChance());
        Assert.AreEqual(0.025M, monster.DodgeChance);
    }

    [TestMethod]
    public void GetEffectiveDodgeChance_ZeroEffectiveSpeed_ReturnsBaseDodgeChance()
    {
        var monster = CreateMonster();
        monster.DodgeChance = 0.025M;

        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Snared, 20M));

        Assert.AreEqual(0M, monster.GetStat(StatType.Speed));
        Assert.AreEqual(0.025M, monster.GetEffectiveDodgeChance());
    }

    [TestMethod]
    public void GetDamageModifiers_UsesEffectiveMitigationAndPreservesElements()
    {
        var monster = CreateMonster();
        monster.Resilience = ElementType.Fire;
        monster.Vulnerability = ElementType.Ice;

        RegisterSupportModifier(monster, StatType.Defense, SupportEffectType.Boost, 10.25M);
        RegisterSupportModifier(monster, StatType.Resistance, SupportEffectType.Reduce, 7.25M);
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Charred, 12.5M));
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Shocked, 5.5M));

        var modifiers = monster.GetDamageModifiers();

        Assert.AreEqual(47.75M, modifiers.Defense);
        Assert.AreEqual(17.25M, modifiers.Resistance);
        Assert.AreEqual(ElementType.Fire, modifiers.Resilience);
        Assert.AreEqual(ElementType.Ice, modifiers.Vulnerability);
        Assert.AreEqual(50M, monster.DefensePower);
        Assert.AreEqual(30M, monster.Resistance);
    }
}