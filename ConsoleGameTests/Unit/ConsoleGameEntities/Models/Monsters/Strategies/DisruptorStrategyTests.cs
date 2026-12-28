using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class DisruptorStrategyTests
{
    private const decimal ExpectedMultiplier = 0.9M;
    private const decimal ExpectedBasicDamage = 45M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummySupportSkill CreateDebuffSkill(StatType stat)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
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

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayer(int attack = 100, int magic = 50, int defense = 100, int resistance = 50, int health = 500)
    {
        var recorder = new DummyPlayer { CurrentHealth = health, MaxHealth = health };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        player.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);
        player.SetupSet(p => p.CurrentHealth = It.IsAny<int>())
            .Callback<int>(value => recorder.CurrentHealth = value);

        player.Setup(p => p.GetStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetStat(StatType.Magic)).Returns(magic);
        player.Setup(p => p.GetStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetStat(StatType.Resistance)).Returns(resistance);
        player.Setup(p => p.GetStat(StatType.Speed)).Returns(50);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => (decimal)recorder.CurrentHealth);

        player.Setup(p => p.GetBaseStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetBaseStat(StatType.Magic)).Returns(magic);
        player.Setup(p => p.GetBaseStat(StatType.Defense)).Returns(defense);
        player.Setup(p => p.GetBaseStat(StatType.Resistance)).Returns(resistance);
        player.Setup(p => p.GetBaseStat(StatType.Speed)).Returns(50);

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return (player.Object, recorder);
    }

    // -------------------------------------------------------
    // Offensive stat reduction
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 50, StatType.Attack)]
    [DataRow(50, 100, StatType.Magic)]
    [DataRow(100, 100, StatType.Attack)]
    public void ExecuteAttack_PlayerOffensiveStats_PrioritizesDominantOffensiveStat(int attack, int magic, StatType expectedStat)
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack: attack, magic: magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack)).Returns(attackDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Magic)).Returns(magicDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Attack, attackDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Magic, magicDebuff.Activated);

        var selectedSkill = expectedStat == StatType.Attack ? attackDebuff : magicDebuff;
        var alternativeStat = expectedStat == StatType.Attack ? StatType.Magic : StatType.Attack;

        Assert.AreEqual(1, selectedSkill.ActivationCount);
        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.AreSame(player, selectedSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetDebuffSkill(monster, player, expectedStat), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, alternativeStat), Times.Never);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Magic)]
    [DataRow(50, 100, StatType.Attack)]
    public void ExecuteAttack_PreferredOffensiveDebuffUnavailable_UsesAlternativeOffensiveDebuff(int attack, int magic, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack: attack, magic: magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, availableStat)).Returns(debuffSkill);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        var preferredStat = attack >= magic ? StatType.Attack : StatType.Magic;

        selector.Verify(s => s.GetDebuffSkill(monster, player, preferredStat), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, availableStat), Times.Once);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ExecuteAttack_OffensiveDebuffSelection_DoesNotDependOnIncomingDamageHistory(bool tookMoreMartial)
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var monster = new DummyMonster { TookMoreMartial = tookMoreMartial };
        var (player, recorder) = CreatePlayer(attack: 50, magic: 100);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack)).Returns(attackDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Magic)).Returns(magicDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(attackDebuff.Activated);
        Assert.IsTrue(magicDebuff.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverSpeedReduction()
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var speedDebuff = CreateDebuffSkill(StatType.Speed);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack)).Returns(attackDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed)).Returns(speedDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(attackDebuff.Activated);
        Assert.IsFalse(speedDebuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);

        selector.Verify(s => s.GetDebuffSkill(monster, player, StatType.Speed), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_AlternativeOffensiveDebuffAvailable_PrioritizesDebuffOverSpeedReduction()
    {
        var magicDebuff = CreateDebuffSkill(StatType.Magic);
        var speedDebuff = CreateDebuffSkill(StatType.Speed);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack: 100, magic: 50);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Magic)).Returns(magicDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed)).Returns(speedDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(magicDebuff.Activated);
        Assert.IsFalse(speedDebuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Speed reduction
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoOffensiveDebuffAvailable_UsesSpeedDebuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var strategy = new DisruptorStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_SpeedDebuffAvailable_PrioritizesDebuffOverMitigationReduction(StatType mitigationStat)
    {
        var speedDebuff = CreateDebuffSkill(StatType.Speed);
        var mitigationDebuff = CreateDebuffSkill(mitigationStat);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed)).Returns(speedDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, mitigationStat)).Returns(mitigationDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(speedDebuff.Activated);
        Assert.IsFalse(mitigationDebuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);

        selector.Verify(s => s.GetDebuffSkill(monster, player, mitigationStat), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Dominant mitigation reduction
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 50, StatType.Defense)]
    [DataRow(50, 100, StatType.Resistance)]
    [DataRow(100, 100, StatType.Defense)]
    public void ExecuteAttack_PlayerMitigationStats_PrioritizesDominantMitigationStat(int defense, int resistance, StatType expectedStat)
    {
        var defenseDebuff = CreateDebuffSkill(StatType.Defense);
        var resistanceDebuff = CreateDebuffSkill(StatType.Resistance);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(defense: defense, resistance: resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense)).Returns(defenseDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Resistance)).Returns(resistanceDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceDebuff.Activated);

        var selectedSkill = expectedStat == StatType.Defense ? defenseDebuff : resistanceDebuff;
        var alternativeStat = expectedStat == StatType.Defense ? StatType.Resistance : StatType.Defense;

        Assert.AreEqual(1, selectedSkill.ActivationCount);
        Assert.AreSame(monster, selectedSkill.LastCaster);
        Assert.AreSame(player, selectedSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(selectedSkill, result.SkillResult.Skill);

        selector.Verify(s => s.GetDebuffSkill(monster, player, expectedStat), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, alternativeStat), Times.Never);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Resistance)]
    [DataRow(50, 100, StatType.Defense)]
    public void ExecuteAttack_PreferredMitigationDebuffUnavailable_UsesAlternativeMitigationDebuff(int defense, int resistance, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(defense: defense, resistance: resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, availableStat)).Returns(debuffSkill);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        var preferredStat = defense >= resistance ? StatType.Defense : StatType.Resistance;

        selector.Verify(s => s.GetDebuffSkill(monster, player, preferredStat), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, availableStat), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, null), Times.Never);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_MitigationDebuffSelection_DoesNotDependOnMonsterDamageType(DamageType damageType)
    {
        var defenseDebuff = CreateDebuffSkill(StatType.Defense);
        var resistanceDebuff = CreateDebuffSkill(StatType.Resistance);

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer(defense: 50, resistance: 100);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense)).Returns(defenseDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Resistance)).Returns(resistanceDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(defenseDebuff.Activated);
        Assert.IsTrue(resistanceDebuff.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // General debuff fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSpecificDebuffAvailable_RequestsUnfilteredDebuff()
    {
        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetDebuffSkill(monster, player, null), Times.Once);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_GeneralDebuffAvailable_ActivatesSelectedDebuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, null)).Returns(debuffSkill);

        var strategy = new DisruptorStrategy(selector.Object);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GeneralDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Resistance);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, null)).Returns(debuffSkill);
        selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier)).Returns(damageSkill);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_NoDebuffsAvailable_EvaluatesDebuffsInExpectedOrder()
    {
        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(
            attack: 100, magic: 50, defense: 50, resistance: 100);

        var requestedStats = new List<StatType?>();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, It.IsAny<StatType?>()))
            .Callback<IMonster, IPlayer, StatType?>((_, _, stat) => requestedStats.Add(stat))
            .Returns((SupportSkill?)null);

        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        StatType?[] expectedOrder =
        [
            StatType.Attack,
            StatType.Magic,
            StatType.Speed,
            StatType.Resistance,
            StatType.Defense,
            null
        ];

        CollectionAssert.AreEqual(expectedOrder, requestedStats.ToArray());

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Debuff targeting and health independence
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_EligibleDebuffAvailable_TargetsPlayerAndPerformsBasicAttack(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new DisruptorStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(0, debuffSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_DebuffAvailable_HasNoHealthRestriction(int health)
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, healingSkill: healingSkill);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual((long)health, monster.CurrentHealth);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Unsupported self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelfBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new DisruptorStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(0, buffSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuffAndDamageSkillAvailable_UsesDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(buffSkill: buffSkill, damageSkill: damageSkill);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsTrue(damageSkill.Activated);

        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Healing and ally support restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    public void ExecuteAttack_SelfHealingAvailable_IgnoresHealingRegardlessOfHealth(int health)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new DisruptorStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual((long)health, monster.CurrentHealth);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_CriticallyInjuredAllies_DoesNotActivateAllyHealing(TargetType targetType)
    {
        var healingSkill = CreateHealingSkill(targetType);

        var first = new DummyMonster { CurrentHealth = 1 };
        var second = new DummyMonster { CurrentHealth = 10 };

        SupportSkillSelection selection = targetType == TargetType.SingleAlly
            ? new SupportSkillSelection(healingSkill, [first], 25)
            : new SupportSkillSelection(healingSkill, [first, second], 50);

        var selector = new FakeSkillSelector(allyHealingSkill: selection);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual((long)1, first.CurrentHealth);
        Assert.AreEqual((long)10, second.CurrentHealth);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, TargetType.SingleAlly)]
    [DataRow(StatType.Magic, TargetType.SingleAlly)]
    [DataRow(StatType.Defense, TargetType.SingleAlly)]
    [DataRow(StatType.Resistance, TargetType.SingleAlly)]
    [DataRow(StatType.Speed, TargetType.SingleAlly)]
    [DataRow(StatType.Attack, TargetType.AllAllies)]
    [DataRow(StatType.Magic, TargetType.AllAllies)]
    [DataRow(StatType.Defense, TargetType.AllAllies)]
    [DataRow(StatType.Resistance, TargetType.AllAllies)]
    [DataRow(StatType.Speed, TargetType.AllAllies)]
    public void ExecuteAttack_AllyBuffAvailable_DoesNotActivateBuff(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);

        var first = new DummyMonster { DamageType = DamageType.Hybrid };
        var second = new DummyMonster { DamageType = DamageType.Hybrid };

        SupportSkillSelection selection = targetType == TargetType.SingleAlly
            ? new SupportSkillSelection(buffSkill, [first], 75)
            : new SupportSkillSelection(buffSkill, [first, second], 150);

        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_CriticalHealthAndInjuredAllies_DoesNotRequestBuffsOrHealing()
    {
        var monster = new DummyMonster { CurrentHealth = 1 };
        var ally = new DummyMonster { CurrentHealth = 1 };

        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        selector.Verify(s => s.GetBuffSkill(It.IsAny<IMonster>(), It.IsAny<StatType?>()), Times.Never);

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);

        selector.Verify(s => s.GetAllyHealingSkill(It.IsAny<MonsterCombatContext>(), It.IsAny<decimal>()), Times.Never);

        selector.Verify(s => s.GetAllyBuffSkill(
            It.IsAny<MonsterCombatContext>(),
            It.IsAny<StatType?>(),
            It.IsAny<TargetType?>(),
            It.IsAny<int>()), Times.Never);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoDebuffsAvailable_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new DisruptorStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(140, 70)]
    [DataRow(160, 80)]
    [DataRow(200, 100)]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyDisruptorMultiplier(int power, int expectedDamage)
    {
        var damageSkill = new DummyAttackSkill { Power = power };

        var strategy = new DisruptorStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual((decimal)expectedDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new DisruptorStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster(ElementType.Fire, 10);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(damageSkill.CalculateDamagePower(monster), recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesDisruptorBasicAttackMultiplier()
    {
        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();
        var strategy = new DisruptorStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier), Times.Once);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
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
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var offensiveDebuff = CreateDebuffSkill(StatType.Attack);
        var speedDebuff = CreateDebuffSkill(StatType.Speed);
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var generalDebuff = CreateDebuffSkill(StatType.Resistance);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        var selector = new Mock<IMonsterSkillSelector>();

        if (expectedPriority <= 1)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack))
                .Returns(offensiveDebuff);
        }

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed))
                .Returns(speedDebuff);
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
                .Returns(mitigationDebuff);
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, null))
                .Returns(generalDebuff);
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        var strategy = new DisruptorStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority == 1, offensiveDebuff.Activated);
        Assert.AreEqual(expectedPriority == 2, speedDebuff.Activated);
        Assert.AreEqual(expectedPriority == 3, mitigationDebuff.Activated);
        Assert.AreEqual(expectedPriority == 4, generalDebuff.Activated);
        Assert.AreEqual(expectedPriority == 5, damageSkill.Activated);

        var totalActivations = offensiveDebuff.ActivationCount
                               + speedDebuff.ActivationCount
                               + mitigationDebuff.ActivationCount
                               + generalDebuff.ActivationCount
                               + damageSkill.ActivationCount;

        Assert.AreEqual(expectedPriority == 6 ? 0 : 1, totalActivations);
        Assert.AreEqual(expectedPriority == 5 ? damageSkill.CalculateDamagePower(monster) : ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Skill? expectedSkill = expectedPriority switch
        {
            1 => offensiveDebuff,
            2 => speedDebuff,
            3 => mitigationDebuff,
            4 => generalDebuff,
            5 => damageSkill,
            _ => null
        };

        if (expectedSkill == null)
        {
            Assert.IsNull(result.SkillResult);
        }
        else
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(expectedSkill, result.SkillResult.Skill);
        }
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsReducedBasicAttack()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10, 9)]
    [DataRow(20, 18)]
    [DataRow(33, 30)]
    [DataRow(50, 45)]
    [DataRow(75, 68)]
    [DataRow(100, 90)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, recorder.DamageTaken);
        Assert.AreEqual((long)expectedDamage, recorder.FinalStandardDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual((long)health, monster.CurrentHealth);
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

        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 20);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.IsFalse(bossSkill.Activated);
        Assert.IsFalse(finishingSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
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
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 10);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(10M, recorder.ElementalDamageTaken);
        Assert.AreEqual(element, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.IsNull(recorder.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void ExecuteAttack_ElementalPower_DoesNotReceiveDisruptorMultiplier(int elementalPower)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)elementalPower, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_DebuffSelected_FollowUpAttackIncludesElementalDamage(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new DisruptorStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster(ElementType.Lightning, 10);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(10M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterDisruptorMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(35M, recorder.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(recorder.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, recorder.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 63)]
    [DataRow(SupportEffectType.Boost, 100, 90)]
    [DataRow(SupportEffectType.Reduce, 20, 27)]
    [DataRow(SupportEffectType.Reduce, 100, 18)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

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

        Assert.AreEqual((decimal)expectedDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveMagicBoost_MagicalAttackUsesEffectiveMagic()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = DamageType.Magical };
        var (player, recorder) = CreatePlayer();

        var buffSkill = CreateBuffSkill(StatType.Magic);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(buffSkill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: buffSkill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(63M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(55, recorder.CurrentHealth);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 45);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new DisruptorStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 50);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_LethalDebuffFollowUp_PreservesTargetDiedAndSkillResult(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new DisruptorStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 45);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and adaptive behavior
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_PlayerEffectiveOffensiveStatsChange_AdaptsDebuffSelection()
    {
        var attackDebuff = CreateDebuffSkill(StatType.Attack);
        var magicDebuff = CreateDebuffSkill(StatType.Magic);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var playerMock = Mock.Get(player);

        var attack = 100;
        var magic = 50;

        playerMock.Setup(p => p.GetStat(StatType.Attack)).Returns(() => (decimal)attack);
        playerMock.Setup(p => p.GetStat(StatType.Magic)).Returns(() => (decimal)magic);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Attack)).Returns(attackDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Magic)).Returns(magicDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(attackDebuff.Activated);
        Assert.IsFalse(magicDebuff.Activated);

        // Simulate a change to the player's effective offensive stats.
        attack = 40;
        magic = 80;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, attackDebuff.ActivationCount);
        Assert.AreEqual(1, magicDebuff.ActivationCount);

        Assert.AreEqual(90M, recorder.DamageTaken);
        Assert.AreEqual(2, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_PlayerEffectiveMitigationStatsChange_AdaptsDebuffSelection()
    {
        var defenseDebuff = CreateDebuffSkill(StatType.Defense);
        var resistanceDebuff = CreateDebuffSkill(StatType.Resistance);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var playerMock = Mock.Get(player);

        var defense = 100;
        var resistance = 50;

        playerMock.Setup(p => p.GetStat(StatType.Defense)).Returns(() => (decimal)defense);
        playerMock.Setup(p => p.GetStat(StatType.Resistance)).Returns(() => (decimal)resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense)).Returns(defenseDebuff);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Resistance)).Returns(resistanceDebuff);

        var strategy = new DisruptorStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        Assert.IsTrue(defenseDebuff.Activated);
        Assert.IsFalse(resistanceDebuff.Activated);

        defense = 40;
        resistance = 80;

        strategy.ExecuteAttack(context);

        Assert.AreEqual(1, defenseDebuff.ActivationCount);
        Assert.AreEqual(1, resistanceDebuff.ActivationCount);

        Assert.AreEqual(90M, recorder.DamageTaken);
        Assert.AreEqual(2, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var offensiveDebuff = CreateDebuffSkill(StatType.Attack);
        var speedDebuff = CreateDebuffSkill(StatType.Speed);
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(
            debuffSkill: offensiveDebuff,
            damageSkill: damageSkill);

        var strategy = new DisruptorStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.DebuffSkill = speedDebuff;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = mitigationDebuff;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, offensiveDebuff.ActivationCount);
        Assert.AreEqual(1, speedDebuff.ActivationCount);
        Assert.AreEqual(1, mitigationDebuff.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Offensive debuff follow-up: 45
        // Speed debuff follow-up: 45
        // Mitigation debuff follow-up: 45
        // Damage skill: 70
        // Basic attack: 45
        Assert.AreEqual(250M, recorder.DamageTaken);
        Assert.AreEqual(5, recorder.AttackCount);
        Assert.AreEqual(250, recorder.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_RepeatedBasicAttacks_PerformsOneAttackPerExecution()
    {
        var strategy = new DisruptorStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);
        strategy.ExecuteAttack(context);

        Assert.AreEqual(135M, recorder.DamageTaken);
        Assert.AreEqual(3, recorder.AttackCount);
        Assert.AreEqual(365, recorder.CurrentHealth);
    }
}