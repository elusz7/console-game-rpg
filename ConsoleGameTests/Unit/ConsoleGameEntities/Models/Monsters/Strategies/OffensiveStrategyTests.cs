using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class OffensiveStrategyTests
{
    private const decimal ExpectedMultiplier = 1.2M;
    private const decimal ExpectedBasicDamage = 60M;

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

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayer(int defense = 50, int resistance = 25)
    {
        var recorder = new DummyPlayer { CurrentHealth = 500 };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);

        player.SetupSet(p => p.CurrentHealth = It.IsAny<int>())
            .Callback<int>(value => recorder.CurrentHealth = value);

        player.Setup(p => p.GetStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetStat(StatType.Resistance)).Returns(resistance);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => recorder.CurrentHealth);

        player.Setup(p => p.GetBaseStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetBaseStat(StatType.Resistance)).Returns(resistance);
        player.Setup(p => p.GetDamageModifiers(It.IsAny<ElementType?>()))
            .Returns(() => new PlayerDamageModifiers(player.Object.GetStat(StatType.Defense), player.Object.GetStat(StatType.Resistance), 0));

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
        Assert.ThrowsException<ArgumentNullException>(() => new OffensiveStrategy(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, player.AttackCount);
        Assert.AreEqual(0M, player.DamageTaken);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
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
        var strategy = new OffensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);
        Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_HybridMonsterWithBothOffensiveBuffs_PrioritizesAttackBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack);
        var magicBuff = CreateBuffSkill(StatType.Magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Attack)).Returns(attackBuff);
        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Magic)).Returns(magicBuff);

        var strategy = new OffensiveStrategy(selector.Object);

        var monster = new DummyMonster { DamageType = DamageType.Hybrid };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(magicBuff.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetBuffSkill(monster, StatType.Attack), Times.Once);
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
        var strategy = new OffensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_OffensiveBuffAvailable_HasNoHealthRestriction(int health)
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(buffSkill: buffSkill, healingSkill: healingSkill);
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuffAvailable_PrioritizesBuffOverAllyBuff()
    {
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var allyBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfBuff.Activated);
        Assert.IsFalse(allyBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuffAvailable_PrioritizesBuffOverMitigationDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(buffSkill: buffSkill, debuffSkill: debuffSkill);
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(buffSkill: buffSkill, damageSkill: damageSkill);
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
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

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);
        Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    public void ExecuteAttack_OffensiveGroupBuffAvailable_TargetsSelectedAllies(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.AllAllies);

        var damageType = stat == StatType.Attack ? DamageType.Martial : DamageType.Magical;

        var first = new DummyMonster { DamageType = damageType };
        var second = new DummyMonster { DamageType = damageType };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Attack)]
    [DataRow(50, 100, StatType.Magic)]
    public void ExecuteAttack_MultipleOffensiveAllyBuffs_SelectsHighestBenefit(int attackBenefit, int magicBenefit, StatType expectedStat)
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var magicBuff = CreateBuffSkill(StatType.Magic, TargetType.SingleAlly);

        var ally = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Attack, null, 1))
            .Returns(new SupportSkillSelection(attackBuff, [ally], attackBenefit));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Magic, null, 1))
            .Returns(new SupportSkillSelection(magicBuff, [ally], magicBenefit));

        var strategy = new OffensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedStat == StatType.Attack, attackBuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Magic, magicBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAllyBuffsHaveEqualBenefit_PrefersShorterCooldown()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        attackBuff.Cooldown = 8;
        attackBuff.ElapsedTime = 8;

        var magicBuff = CreateBuffSkill(StatType.Magic, TargetType.SingleAlly);
        magicBuff.Cooldown = 5;
        magicBuff.ElapsedTime = 5;

        var ally = new DummyMonster { DamageType = DamageType.Hybrid };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Attack, null, 1))
            .Returns(new SupportSkillSelection(attackBuff, [ally], 75));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Magic, null, 1))
            .Returns(new SupportSkillSelection(magicBuff, [ally], 75));

        var strategy = new OffensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(attackBuff.Activated);
        Assert.IsTrue(magicBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_PrioritizesBuffOverMitigationDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Damage-amplifying debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Magical, StatType.Resistance)]
    public void ExecuteAttack_CompatibleMitigationDebuffAvailable_TargetsPlayer(DamageType damageType, StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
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
    public void ExecuteAttack_IncompatibleMitigationDebuffAvailable_DoesNotActivateDebuff(DamageType damageType, StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster { DamageType = damageType };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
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

        var strategy = new OffensiveStrategy(selector.Object);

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
        var strategy = new OffensiveStrategy(selector);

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
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonMitigationDebuffAvailable_DoesNotActivateDebuff(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var strategy = new OffensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(140, 70)]
    [DataRow(160, 80)]
    [DataRow(200, 100)]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyOffensiveMultiplier(int power, int expectedDamage)
    {
        var damageSkill = new DummyAttackSkill { Power = power };
        var strategy = new OffensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var strategy = new OffensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesOffensiveBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(ExpectedMultiplier, selector.LastBasicAttackMultiplier.Value, 0.0001M);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(25)]
    [DataRow(50)]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverSelfHealing(int health)
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(damageSkill: damageSkill, healingSkill: healingSkill);
        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(health, monster.CurrentHealth);

        Assert.AreEqual(70M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverAllySpeedBuff()
    {
        var damageSkill = new DummyAttackSkill();
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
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

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(25, true)]
    [DataRow(49, true)]
    [DataRow(50, true)]
    [DataRow(51, false)]
    [DataRow(67, false)]
    [DataRow(75, false)]
    [DataRow(99, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var strategy = new OffensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedHealing)
        {
            Assert.AreSame(monster, healingSkill.LastCaster);
            Assert.IsNull(healingSkill.LastSingleTarget);
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(99, true)]
    [DataRow(100, true)]
    [DataRow(101, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var strategy = new OffensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingSelected_RequestsMissingHealth()
    {
        var healingSkill = CreateHealingSkill();

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = 80
        };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetHealingSkill(monster, 120)).Returns(healingSkill);

        var strategy = new OffensiveStrategy(selector.Object);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetHealingSkill(monster, 120), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingAvailable_PrioritizesHealingOverAllySpeedBuff()
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingAvailable_PrioritizesSelfOverAllyHealing()
    {
        var selfHeal = CreateHealingSkill();
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            healingSkill: selfHeal,
            allyHealingSkill: new SupportSkillSelection(allyHeal, [ally], 25));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfHeal.Activated);
        Assert.IsFalse(allyHeal.Activated);
        Assert.AreEqual(1, player.AttackCount);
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

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);

        if (targetType == TargetType.SingleAlly)
        {
            Assert.AreSame(ally, buffSkill.LastSingleTarget);
            Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);
        }
        else
        {
            Assert.IsNull(buffSkill.LastSingleTarget);
            Assert.AreSame(ally, buffSkill.LastMultipleTargets.Single());
        }

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_AllySpeedGroupBuffAvailable_TargetsAllSelectedRecipients()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new OffensiveStrategy(selector);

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

    [TestMethod]
    public void ExecuteAttack_AllySpeedBuffAvailable_PrioritizesBuffOverAllyHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAndSpeedAllyBuffsAvailable_PrioritizesOffensiveBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var speedBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Attack, null, 1))
            .Returns(new SupportSkillSelection(attackBuff, [ally], 50));

        selector.Setup(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Speed, null, 1))
            .Returns(new SupportSkillSelection(speedBuff, [ally], 100));

        var strategy = new OffensiveStrategy(selector.Object);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(speedBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetAllyBuffSkill(It.IsAny<MonsterCombatContext>(), StatType.Speed, null, 1), Times.Never);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(29, true)]
    [DataRow(30, true)]
    [DataRow(31, false)]
    [DataRow(50, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedHealing)
        {
            Assert.AreSame(ally, healingSkill.LastSingleTarget);
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(59, true)]
    [DataRow(60, true)]
    [DataRow(61, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SingleAllyHealingSelected_TargetsCorrectAlly()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingSelected_TargetsSelectedAllies()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster { CurrentHealth = 60 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 50));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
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
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var selfBuff = CreateBuffSkill(StatType.Attack);
        var offensiveAllyBuff = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var selfHeal = CreateHealingSkill();
        var allySpeedBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);
        var allyHeal = CreateHealingSkill(TargetType.SingleAlly);

        var monster = new DummyMonster
        {
            CurrentHealth = 20,
            DamageType = DamageType.Martial
        };

        var ally = new DummyMonster { CurrentHealth = 20 };
        var player = new DummyPlayer();
        var context = CreateCombatContext(monster, player, ally);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority <= 1)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Attack))
                .Returns(selfBuff);
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Attack, null, 1))
                .Returns(new SupportSkillSelection(offensiveAllyBuff, [ally], 75));
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
                .Returns(mitigationDebuff);
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetHealingSkill(monster, 80))
                .Returns(selfHeal);
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Speed, null, 1))
                .Returns(new SupportSkillSelection(allySpeedBuff, [ally], 75));
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetAllyHealingSkill(context, 0.30M))
                .Returns(new SupportSkillSelection(allyHeal, [ally], 25));
        }

        var strategy = new OffensiveStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority == 1, selfBuff.Activated);
        Assert.AreEqual(expectedPriority == 2, offensiveAllyBuff.Activated);
        Assert.AreEqual(expectedPriority == 3, mitigationDebuff.Activated);
        Assert.AreEqual(expectedPriority == 4, damageSkill.Activated);
        Assert.AreEqual(expectedPriority == 5, selfHeal.Activated);
        Assert.AreEqual(expectedPriority == 6, allySpeedBuff.Activated);
        Assert.AreEqual(expectedPriority == 7, allyHeal.Activated);

        var totalActivations = selfBuff.ActivationCount
                               + offensiveAllyBuff.ActivationCount
                               + mitigationDebuff.ActivationCount
                               + damageSkill.ActivationCount
                               + selfHeal.ActivationCount
                               + allySpeedBuff.ActivationCount
                               + allyHeal.ActivationCount;

        Assert.AreEqual(expectedPriority == 8 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 4 ? 70 : ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedPriority == 8)
        {
            Assert.IsNull(result.SkillResult);
        }
        else
        {
            Assert.IsNotNull(result.SkillResult);

            Skill expectedSkill = expectedPriority switch
            {
                1 => selfBuff,
                2 => offensiveAllyBuff,
                3 => mitigationDebuff,
                4 => damageSkill,
                5 => selfHeal,
                6 => allySpeedBuff,
                7 => allyHeal,
                _ => throw new ArgumentOutOfRangeException(nameof(expectedPriority))
            };

            Assert.AreSame(expectedSkill, result.SkillResult.Skill);
        }
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsEnhancedBasicAttack()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10, 12)]
    [DataRow(20, 24)]
    [DataRow(33, 40)]
    [DataRow(50, 60)]
    [DataRow(75, 90)]
    [DataRow(100, 120)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var player = new DummyPlayer { CurrentHealth = 500 };

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Specialized skills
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

        var strategy = new OffensiveStrategy(selector);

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
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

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
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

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
    public void ExecuteAttack_ElementalPower_DoesNotReceiveOffensiveMultiplier(int elementalPower)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual((decimal)elementalPower, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveSelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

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
    public void ExecuteAttack_MitigationDebuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster(ElementType.Lightning, 6);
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
        var strategy = new OffensiveStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster(ElementType.Nature, 7)
        {
            CurrentHealth = 50
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_AllyBuff_FollowUpAttackIncludesElementalDamage(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster(ElementType.Radiance, 8);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster(ElementType.Abyssal, 8);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Abyssal, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterOffensiveMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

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

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(player.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 84)]
    [DataRow(SupportEffectType.Boost, 100, 120)]
    [DataRow(SupportEffectType.Reduce, 20, 36)]
    [DataRow(SupportEffectType.Reduce, 100, 24)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500 };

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
            sourceCaster: effectType == SupportEffectType.Boost ? monster : player,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveMagicBoost_MagicalAttackUsesEffectiveMagic()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = DamageType.Magical };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var skill = CreateBuffSkill(StatType.Magic);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(84M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveAttackBoost_DamageSkillUsesEffectiveAttackWithoutStrategyMultiplier()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };
        var strategy = new OffensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500 };

        var buffSkill = CreateBuffSkill(StatType.Attack);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(buffSkill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: buffSkill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        // Effective Attack = 50 + 20 = 70
        // Damage skill = 70 * 2.0 = 140
        // Offensive basic attack multiplier is not applied.
        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(140M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 100 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(40, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 60 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var strategy = new OffensiveStrategy(new FakeSkillSelector(damageSkill: damageSkill));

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
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var strategy = new OffensiveStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 60 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            debuffSkill: debuffSkill,
            damageSkill: damageSkill,
            healingSkill: healingSkill);

        var strategy = new OffensiveStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var player = new DummyPlayer { CurrentHealth = 500 };

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        strategy.ExecuteAttack(context);

        selector.HealingSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);

        // Offensive buff follow-up: 60
        // Mitigation debuff follow-up: 60
        // Damage skill: 70
        // Self-healing follow-up: 60
        // Basic attack: 60
        Assert.AreEqual(310M, player.DamageTaken);
        Assert.AreEqual(5, player.AttackCount);
        Assert.AreEqual(190, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_RepeatedBasicAttacks_PerformsOneAttackPerExecution()
    {
        var strategy = new OffensiveStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 500 };

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);

        Assert.AreEqual(180M, player.DamageTaken);
        Assert.AreEqual(3, player.AttackCount);
        Assert.AreEqual(320, player.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(120, false, 60)]
    [DataRow(121, true, 61)]
    public void ExecuteAttack_RealSelector_RequiresDamageSkillToOutperformEnhancedBasicAttack(int power, bool usesSkill, int expectedDamage)
    {
        var skill = CreateReadyDamageSkill(power);
        var monster = new DummyMonster { Skills = [skill] };
        var player = CreateCombatPlayer();

        var result = new OffensiveStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);
        Assert.AreEqual(500 - expectedDamage, player.CurrentHealth);
        Assert.AreEqual(usesSkill, skill.IsOnCooldown);
        if (usesSkill)
            Assert.AreSame(skill, result.SkillResult!.Skill);
        else
            Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_UsesBuffThenDamageSkillWhileBuffIsOnCooldown()
    {
        var buff = new SupportSkill
        {
            Name = "Strengthen", Power = 50, RequiredLevel = 1, StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support, Duration = 2, Cooldown = 5, ElapsedTime = 5
        };
        var skill = CreateReadyDamageSkill(150);
        var monster = new DummyMonster { Skills = [buff, skill] };
        var player = CreateCombatPlayer();
        var strategy = new OffensiveStrategy(new MonsterSkillSelector());
        var context = CreateCombatContext(monster, player);

        var first = strategy.ExecuteAttack(context);
        var second = strategy.ExecuteAttack(context);

        Assert.AreSame(buff, first.SkillResult!.Skill);
        Assert.AreEqual(90, first.FinalStandardDamage);
        Assert.AreEqual(75M, monster.GetStat(StatType.Attack));
        Assert.AreSame(skill, second.SkillResult!.Skill);
        Assert.AreEqual(112.5M, second.IncomingStandardDamage);
        Assert.AreEqual(113, second.FinalStandardDamage);
        Assert.AreEqual(297, player.CurrentHealth);
        Assert.IsTrue(buff.IsOnCooldown);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void ExecuteAttack_FractionalAllyBenefit_PrefersHigherBenefitBeforeCooldown()
    {
        var attack = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        attack.Cooldown = 3;
        var magic = CreateBuffSkill(StatType.Magic, TargetType.SingleAlly);
        magic.Cooldown = 6;
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { DamageType = DamageType.Hybrid };
        var context = CreateCombatContext(monster, player, ally);
        var selector = new Mock<IMonsterSkillSelector>();
        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Attack, null, 1)).Returns(new SupportSkillSelection(attack, [ally], 75.1M));
        selector.Setup(s => s.GetAllyBuffSkill(context, StatType.Magic, null, 1)).Returns(new SupportSkillSelection(magic, [ally], 75.2M));

        var result = new OffensiveStrategy(selector.Object).ExecuteAttack(context);

        Assert.IsFalse(attack.Activated);
        Assert.IsTrue(magic.Activated);
        Assert.AreSame(ally, magic.LastSingleTarget);
        Assert.AreSame(magic, result.SkillResult!.Skill);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_RealDamageResolution_AppliesMitigationBeforeRounding()
    {
        var monster = new DummyMonster { AttackPower = 33M };
        var player = CreateCombatPlayer(defense: 0.5M);

        var result = new OffensiveStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(39.6M, result.IncomingStandardDamage);
        Assert.AreEqual(39, result.FinalStandardDamage);
        Assert.AreEqual(461, player.CurrentHealth);
    }

    [TestMethod]
    public void ExecuteAttack_SupportFollowUpDodged_PreservesSkillResultAndHealth()
    {
        var buff = CreateBuffSkill(StatType.Attack);
        var player = CreateCombatPlayer(dodgeRoll: 0);
        player.DodgeChance = 0.2M;
        var monster = new DummyMonster(ElementType.Fire, 10);

        var result = new OffensiveStrategy(new FakeSkillSelector(buffSkill: buff)).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buff.Activated);
        Assert.IsTrue(result.IsDodged);
        Assert.AreSame(buff, result.SkillResult!.Skill);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(500, player.CurrentHealth);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    private static Player CreateCombatPlayer(int health = 500, decimal defense = 0M, double dodgeRoll = 0.99)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(dodgeRoll);
        return new Player(random.Object)
        {
            Name = "Combat Target",
            CurrentHealth = health,
            MaxHealth = health,
            DodgeChance = 0M,
            Archetype = new Archetype { DefenseBonus = defense }
        };
    }

    private static MartialSkill CreateReadyDamageSkill(int power)
    {
        return new MartialSkill
        {
            Name = "Power Strike", Power = power, RequiredLevel = 1,
            DamageType = DamageType.Martial, TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic, Cooldown = 3, ElapsedTime = 3
        };
    }
}