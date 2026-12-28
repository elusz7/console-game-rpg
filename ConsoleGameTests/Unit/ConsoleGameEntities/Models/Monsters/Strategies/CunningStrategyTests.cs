using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class CunningStrategyTests
{
    private const decimal ExpectedMultiplier = 1.1M;
    private const decimal ExpectedBasicDamage = 55M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummySupportSkill CreateHealingSkill(TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target,
            Duration = 0
        };
    }

    private static DummySupportSkill CreateBuffSkill(StatType stat, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };
    }

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayer(int defense = 50, int resistance = 25, int health = 500)
    {
        var recorder = new DummyPlayer { CurrentHealth = health, MaxHealth = health };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        player.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);

        player.SetupSet(p => p.CurrentHealth = It.IsAny<int>())
            .Callback<int>(value => recorder.CurrentHealth = value);

        player.Setup(p => p.GetStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetStat(StatType.Resistance)).Returns(resistance);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => (decimal)recorder.CurrentHealth);

        player.Setup(p => p.GetBaseStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetBaseStat(StatType.Resistance)).Returns(resistance);

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return (player.Object, recorder);
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new CunningStrategy(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(100L, monster.CurrentHealth);
    }

    // -------------------------------------------------------
    // Emergency self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(24, true)]
    [DataRow(25, true)]
    [DataRow(26, false)]
    [DataRow(50, false)]
    [DataRow(65, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_ControlsPriorityOverDebuff(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(healingSkill: healingSkill, debuffSkill: debuffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = health,
            TookMoreMartial = true
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(49, true)]
    [DataRow(50, true)]
    [DataRow(51, false)]
    public void ExecuteAttack_EmergencyHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill, damageSkill: damageSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_EmergencyHealingSelected_TargetsSelfAndPerformsBasicAttack()
    {
        var healingSkill = CreateHealingSkill();
        var strategy = new CunningStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = 20 };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Adaptive offensive debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(true, StatType.Attack)]
    [DataRow(false, StatType.Magic)]
    public void ExecuteAttack_IncomingDamageHistory_SelectsMatchingOffensiveDebuff(bool tookMoreMartial, StatType expectedStat)
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Attack))
            .Returns(attackDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Magic))
            .Returns(magicDebuff);

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(tookMoreMartial, attackDebuff.Activated);
        Assert.AreEqual(!tookMoreMartial, magicDebuff.Activated);

        var selectedSkill = tookMoreMartial ? attackDebuff : magicDebuff;

        Assert.AreSame(player, selectedSkill.LastSingleTarget);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetDebuffSkill(monster, player, expectedStat), Times.Once);

        var oppositeStat = tookMoreMartial ? StatType.Magic : StatType.Attack;

        selector.Verify(s => s.GetDebuffSkill(monster, player, oppositeStat), Times.Never);
    }

    [DataTestMethod]
    [DataRow(true, StatType.Magic)]
    [DataRow(false, StatType.Attack)]
    public void ExecuteAttack_PreferredAdaptiveDebuffUnavailable_DoesNotUseOppositeOffensiveDebuff(bool tookMoreMartial, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AdaptiveDebuffAvailable_PrioritizesDebuffOverMitigationReduction()
    {
        var adaptiveDebuff = CreateDebuffSkill(StatType.Attack);
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Attack))
            .Returns(adaptiveDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Defense))
            .Returns(mitigationDebuff);

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster
        {
            DamageType = DamageType.Martial,
            TookMoreMartial = true
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(adaptiveDebuff.Activated);
        Assert.IsFalse(mitigationDebuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetDebuffSkill(monster, player, StatType.Defense), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_AdaptiveDebuffAvailable_PrioritizesDebuffOverOffensiveBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, buffSkill: buffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage-amplifying debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Magical, StatType.Resistance)]
    public void ExecuteAttack_DamageAmplifyingDebuff_TargetsMatchingMitigationStat(DamageType damageType, StatType affectedStat)
    {
        var debuffSkill = CreateDebuffSkill(affectedStat);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Resistance)]
    [DataRow(DamageType.Magical, StatType.Defense)]
    public void ExecuteAttack_IncompatibleMitigationDebuffAvailable_DoesNotActivateDebuff(DamageType damageType, StatType affectedStat)
    {
        var debuffSkill = CreateDebuffSkill(affectedStat);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Defense)]
    [DataRow(50, 100, StatType.Resistance)]
    [DataRow(100, 100, StatType.Defense)]
    public void ExecuteAttack_HybridMonster_PrioritizesHigherPlayerMitigation(int defense, int resistance, StatType expectedStat)
    {
        var defenseDebuff = CreateDebuffSkill(StatType.Defense);
        var resistanceDebuff = CreateDebuffSkill(StatType.Resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Defense))
            .Returns(defenseDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Resistance))
            .Returns(resistanceDebuff);

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster { DamageType = DamageType.Hybrid };
        var (player, recorder) = CreatePlayer(defense, resistance);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceDebuff.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Resistance)]
    [DataRow(50, 100, StatType.Defense)]
    public void ExecuteAttack_HybridPreferredMitigationDebuffUnavailable_UsesAlternativeDebuff(int defense, int resistance, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = DamageType.Hybrid };
        var (player, recorder) = CreatePlayer(defense, resistance);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverSelfBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, buffSkill: buffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = DamageType.Martial };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Offensive self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Attack)]
    [DataRow(DamageType.Magical, StatType.Magic)]
    [DataRow(DamageType.Hybrid, StatType.Attack)]
    [DataRow(DamageType.Hybrid, StatType.Magic)]
    public void ExecuteAttack_CompatibleOffensiveBuffAvailable_ActivatesBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_HybridMonsterWithBothOffensiveBuffs_PrioritizesAttackBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack);
        var magicBuff = CreateBuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Attack))
            .Returns(attackBuff);

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Magic))
            .Returns(magicBuff);

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster { DamageType = DamageType.Hybrid };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(magicBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);

        selector.Verify(s => s.GetBuffSkill(monster, StatType.Magic), Times.Never);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Magic)]
    [DataRow(DamageType.Magical, StatType.Attack)]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Martial, StatType.Resistance)]
    [DataRow(DamageType.Martial, StatType.Speed)]
    public void ExecuteAttack_UnsupportedSelfBuff_DoesNotActivateBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuffAvailable_PrioritizesBuffOverOffensiveAllyBuff()
    {
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var allyBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfBuff.Activated);
        Assert.IsFalse(allyBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Offensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_TargetsSelectedAlly(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            DamageType = stat == StatType.Attack ? DamageType.Martial : DamageType.Magical
        };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveGroupBuffAvailable_TargetsSelectedAllies()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.IsNull(buffSkill.LastSingleTarget);
        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);

        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Attack)]
    [DataRow(50, 100, StatType.Magic)]
    public void ExecuteAttack_MultipleOffensiveAllyBuffs_SelectsHighestBenefit(long attackBenefit, long magicBenefit, StatType expectedStat)
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var magicBuff = CreateBuffSkill(StatType.Magic, TargetType.SingleAlly);

        var ally = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Attack, null, 1))
            .Returns(new SupportSkillSelection(attackBuff, [ally], attackBenefit));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Magic, null, 1))
            .Returns(new SupportSkillSelection(magicBuff, [ally], magicBenefit));

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedStat == StatType.Attack, attackBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Magic, magicBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_PrioritizesBuffOverAllySpeedBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var speedBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Attack, null, 1))
            .Returns(new SupportSkillSelection(attackBuff, [ally], 50));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Speed, null, 1))
            .Returns(new SupportSkillSelection(speedBuff, [ally], 100));

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(speedBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Speed, null, 1), Times.Never);
    }

    // -------------------------------------------------------
    // Ally Speed buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_AllySpeedBuffAvailable_ActivatesBuff(TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, targetType);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreSame(ally,
            targetType == TargetType.SingleAlly ? buffSkill.LastSingleTarget : buffSkill.LastMultipleTargets.Single());

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_AllySpeedBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyBasicAttackMultiplier()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new CunningStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new CunningStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesCunningBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(ExpectedMultiplier, selector.LastBasicAttackMultiplier.Value);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverSecondarySelfHealing()
    {
        var damageSkill = new DummyAttackSkill();
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(damageSkill: damageSkill, healingSkill: healingSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverAllyHealing()
    {
        var damageSkill = new DummyAttackSkill();
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Secondary self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(26, true)]
    [DataRow(40, true)]
    [DataRow(50, true)]
    [DataRow(64, true)]
    [DataRow(65, true)]
    [DataRow(66, false)]
    [DataRow(90, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        // Damage selection occurs before secondary healing.
        Assert.IsNotNull(selector.LastBasicAttackMultiplier);

        if (expectedHealing)
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(129, true)]
    [DataRow(130, true)]
    [DataRow(131, false)]
    public void ExecuteAttack_SecondaryHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new CunningStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SecondaryHealingAvailable_PrioritizesSelfHealingOverAllyHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(39, true)]
    [DataRow(40, true)]
    [DataRow(41, false)]
    [DataRow(65, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SingleAllyHealingSelected_TargetsCorrectAlly()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 30 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingSelected_TargetsSelectedAllies()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 30 };
        var second = new DummyMonster { CurrentHealth = 80 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 45));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);

        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverSpeedDebuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var ally = new DummyMonster { CurrentHealth = 40 };

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Speed debuffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesSpeedDebuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var strategy = new CunningStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverSpeedDebuff()
    {
        var damageSkill = new DummyAttackSkill();
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var selector = new FakeSkillSelector(damageSkill: damageSkill, debuffSkill: debuffSkill);
        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedDebuffAvailable_PrioritizesDebuffOverDefensiveAllyBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Defensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense, TargetType.SingleAlly)]
    [DataRow(StatType.Resistance, TargetType.SingleAlly)]
    [DataRow(StatType.Defense, TargetType.AllAllies)]
    [DataRow(StatType.Resistance, TargetType.AllAllies)]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDefensiveAllyBuff(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreSame(ally,
            targetType == TargetType.SingleAlly ? buffSkill.LastSingleTarget : buffSkill.LastMultipleTargets.Single());

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverDefensiveAllyBuff()
    {
        var damageSkill = new DummyAttackSkill();
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Complete action priority chain
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    [DataRow(12)]
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var selfHeal = CreateHealingSkill();
        var adaptiveDebuff = CreateDebuffSkill(StatType.Attack);
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var offensiveAllyBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var allySpeedBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);
        var speedDebuff = CreateDebuffSkill(StatType.Speed);
        var defensiveAllyBuff = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 20 };

        var monster = new DummyMonster
        {
            CurrentHealth = expectedPriority == 1 ? 20 : 50,
            DamageType = DamageType.Martial,
            TookMoreMartial = true
        };

        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority <= 8)
        {
            selector.Setup(s => s.GetHealingSkill(monster, It.IsAny<decimal>()))
                .Returns(selfHeal);
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack))
                .Returns(adaptiveDebuff);
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
                .Returns(mitigationDebuff);
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Attack))
                .Returns(selfBuff);
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Attack, null, 1))
                .Returns(new SupportSkillSelection(offensiveAllyBuff, [ally], 75));
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Speed, null, 1))
                .Returns(new SupportSkillSelection(allySpeedBuff, [ally], 75));
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        if (expectedPriority <= 9)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.40M))
                .Returns(new SupportSkillSelection(allyHeal, [ally], 25));
        }

        if (expectedPriority <= 10)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed))
                .Returns(speedDebuff);
        }

        if (expectedPriority <= 11)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Defense, null, 1))
                .Returns(new SupportSkillSelection(defensiveAllyBuff, [ally], 75));
        }

        var strategy = new CunningStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority is 1 or 8, selfHeal.Activated);
        Assert.AreEqual(expectedPriority == 2, adaptiveDebuff.Activated);
        Assert.AreEqual(expectedPriority == 3, mitigationDebuff.Activated);
        Assert.AreEqual(expectedPriority == 4, selfBuff.Activated);
        Assert.AreEqual(expectedPriority == 5, offensiveAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 6, allySpeedBuff.Activated);
        Assert.AreEqual(expectedPriority == 7, damageSkill.Activated);
        Assert.AreEqual(expectedPriority == 9, allyHeal.Activated);
        Assert.AreEqual(expectedPriority == 10, speedDebuff.Activated);
        Assert.AreEqual(expectedPriority == 11, defensiveAllyBuff.Activated);

        var totalActivations = selfHeal.ActivationCount
                               + adaptiveDebuff.ActivationCount
                               + mitigationDebuff.ActivationCount
                               + selfBuff.ActivationCount
                               + offensiveAllyBuff.ActivationCount
                               + allySpeedBuff.ActivationCount
                               + damageSkill.ActivationCount
                               + allyHeal.ActivationCount
                               + speedDebuff.ActivationCount
                               + defensiveAllyBuff.ActivationCount;

        Assert.AreEqual(expectedPriority == 12 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 7 ? damageSkill.CalculateDamagePower(monster) : ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedPriority == 12)
            Assert.IsNull(result.SkillResult);
        else
            Assert.IsNotNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsEnhancedBasicAttack()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10, 11)]
    [DataRow(20, 22)]
    [DataRow(35, 39)]
    [DataRow(50, 55)]
    [DataRow(75, 83)]
    [DataRow(100, 110)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(65)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual((long)health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Specialized skill selection
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_OnlySpecializedSkillsAvailable_PerformsBasicAttack()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var bossSkill = new DummyBossSkill();
        var finishingSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            ultimateSkill: ultimateSkill,
            bossSkill: bossSkill,
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.IsFalse(bossSkill.Activated);
        Assert.IsFalse(finishingSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Elemental damage
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void ExecuteAttack_ElementalBasicAttack_PreservesElementAndPower(ElementType element)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 5);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void ExecuteAttack_ElementalPower_DoesNotReceiveCunningMultiplier(int elementalPower)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual((decimal)elementalPower, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AdaptiveDebuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var strategy = new CunningStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster(ElementType.Lightning, 6)
        {
            TookMoreMartial = true
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(6M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new CunningStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster(ElementType.Nature, 7)
        {
            CurrentHealth = 20
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var strategy = new CunningStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster(ElementType.Ice, 4);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(4M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster(ElementType.Radiance, 8);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterCunningMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var player = new DummyPlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(45M, player.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(player.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 77)]
    [DataRow(SupportEffectType.Boost, 100, 110)]
    [DataRow(SupportEffectType.Reduce, 20, 33)]
    [DataRow(SupportEffectType.Reduce, 100, 22)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };

        var skill = new DummySupportSkill
        {
            StatAffected = StatType.Attack,
            SupportEffect = effectType,
            TargetType = effectType == SupportEffectType.Boost
                ? TargetType.Self
                : TargetType.SingleEnemy
        };

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            3,
            sourceCaster: monster,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 100 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(45L, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new CunningStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 55 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill();

        var strategy = new CunningStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var strategy = new CunningStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = new DummyPlayer { CurrentHealth = 50 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and adaptation
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_IncomingDamageHistoryChanges_AdaptsDebuffSelection()
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Attack))
            .Returns(attackDebuff);

        selector.Setup(s => s.GetDebuffSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), StatType.Magic))
            .Returns(magicDebuff);

        var strategy = new CunningStrategy(selector.Object);

        var monster = new DummyMonster { TookMoreMartial = true };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        monster.TookMoreMartial = false;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, attackDebuff.ActivationCount);
        Assert.AreEqual(1, magicDebuff.ActivationCount);
        Assert.AreEqual(110M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill();
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            buffSkill: buffSkill,
            damageSkill: damageSkill,
            healingSkill: healingSkill);

        var strategy = new CunningStrategy(selector);

        var monster = new DummyMonster
        {
            CurrentHealth = 50,
            TookMoreMartial = true
        };

        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500 };
        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        strategy.ExecuteAttack(context);

        selector.HealingSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);

        // Adaptive debuff follow-up: 55
        // Offensive buff follow-up: 55
        // Damage skill: 70
        // Secondary healing follow-up: 55
        // Basic attack: 55
        Assert.AreEqual(4 * ExpectedBasicDamage + damageSkill.CalculateDamagePower(monster), player.DamageTaken);
        Assert.AreEqual(5, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }
}