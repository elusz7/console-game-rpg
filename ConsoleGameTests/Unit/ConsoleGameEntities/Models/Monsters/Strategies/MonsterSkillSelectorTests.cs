using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class MonsterSkillSelectorTests
{
    private MonsterSkillSelector _selector = null!;

    [TestInitialize]
    public void Setup()
    {
        _selector = new MonsterSkillSelector();
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static Monster CreateMonster(DamageType damageType = DamageType.Martial, int level = 10,
        params Skill[] skills)
    {
        return new Monster
        {
            Level = level,
            ThreatLevel = ThreatLevel.High,
            DamageType = damageType,
            AttackPower = 100,
            DefensePower = 100,
            Resistance = 100,
            AggressionLevel = 100,
            MaxHealth = 100,
            CurrentHealth = 50,
            Skills = [.. skills]
        };
    }

    private BossMonster CreateBoss(params Skill[] skills)
    {
        return new BossMonster(_selector)
        {
            Level = 10,
            ThreatLevel = ThreatLevel.Boss,
            DamageType = DamageType.Martial,
            AttackPower = 100,
            DefensePower = 100,
            Resistance = 100,
            AggressionLevel = 100,
            MaxHealth = 100,
            CurrentHealth = 50,
            Skills = [.. skills]
        };
    }

    private static EliteMonster CreateElite(params Skill[] skills)
    {
        return new EliteMonster
        {
            Level = 10,
            ThreatLevel = ThreatLevel.Elite,
            DamageType = DamageType.Martial,
            AttackPower = 100,
            DefensePower = 100,
            Resistance = 100,
            AggressionLevel = 100,
            MaxHealth = 100,
            CurrentHealth = 50,
            Skills = [.. skills]
        };
    }

    private static IPlayer CreatePlayer(int health = 100, int attack = 100, int magic = 100, int defense = 0,
        int resistance = 0, int speed = 100, int armorResilience = 0, ElementType? resilienceElement = null)
    {
        var player = new Mock<IPlayer>();
        var manager = new ActiveEffectManager();

        var stats = new Dictionary<StatType, decimal>
        {
            [StatType.Attack] = attack,
            [StatType.Magic] = magic,
            [StatType.Defense] = defense,
            [StatType.Resistance] = resistance,
            [StatType.Speed] = speed,
            [StatType.Health] = health
        };

        player.SetupProperty(p => p.CurrentHealth, health);
        player.SetupGet(p => p.ActiveEffectManager).Returns(manager);

        player.Setup(p => p.GetBaseStat(It.IsAny<StatType>()))
            .Returns((StatType stat) => stats.GetValueOrDefault(stat));

        player.Setup(p => p.GetStat(It.IsAny<StatType>()))
            .Returns((StatType stat) =>
            {
                if (stat == StatType.Health)
                    return player.Object.CurrentHealth;

                var baseStat = stats.GetValueOrDefault(stat);
                var modifier = manager.GetStatModifier(stat, baseStat);

                return Math.Max(0M, baseStat + modifier);
            });

        player.Setup(p => p.GetDamageModifiers(It.IsAny<ElementType?>()))
            .Returns((ElementType? element) => new PlayerDamageModifiers(
                player.Object.GetStat(StatType.Defense),
                player.Object.GetStat(StatType.Resistance),
                element.HasValue && element == resilienceElement ? armorResilience : 0));

        return player.Object;
    }

    private static MartialSkill Martial(int power, int requiredLevel = 1, TargetType target = TargetType.SingleEnemy,
        int cooldown = 3)
    {
        return new MartialSkill
        {
            Name = "Martial Skill",
            Power = power,
            RequiredLevel = requiredLevel,
            TargetType = target,
            DamageType = DamageType.Martial,
            SkillCategory = SkillCategory.Basic,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static MagicSkill Magic(int power, int requiredLevel = 1, TargetType target = TargetType.SingleEnemy,
        int cooldown = 3)
    {
        return new MagicSkill
        {
            Name = "Magic Skill",
            Power = power,
            RequiredLevel = requiredLevel,
            TargetType = target,
            DamageType = DamageType.Magical,
            SkillCategory = SkillCategory.Basic,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static SupportSkill Support(int power, StatType stat, TargetType target = TargetType.Self, int duration = 2,
        int cooldown = 5, int requiredLevel = 1, SupportEffectType? effectType = null)
    {
        return new SupportSkill
        {
            Name = "Support Skill",
            Power = power,
            RequiredLevel = requiredLevel,
            StatAffected = stat,
            TargetType = target,
            SkillCategory = SkillCategory.Support,
            SupportEffect = effectType ?? (target == TargetType.SingleEnemy
                ? SupportEffectType.Reduce
                : SupportEffectType.Boost),
            Duration = stat == StatType.Health ? 0 : duration,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static UltimateSkill Ultimate(int power, int requiredLevel = 1, int cooldown = 5)
    {
        return new UltimateSkill
        {
            Name = "Ultimate Skill",
            Power = power,
            RequiredLevel = requiredLevel,
            TargetType = TargetType.SingleEnemy,
            DamageType = DamageType.Martial,
            SkillCategory = SkillCategory.Ultimate,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static BossSkill Boss(int power, int requiredLevel = 1, int cooldown = 5)
    {
        return new BossSkill
        {
            Name = "Boss Skill",
            Power = power,
            RequiredLevel = requiredLevel,
            TargetType = TargetType.SingleEnemy,
            DamageType = DamageType.Martial,
            SkillCategory = SkillCategory.Ultimate,
            Phase = 1,
            Cooldown = cooldown,
            ElapsedTime = cooldown
        };
    }

    private static MonsterCombatContext CreateContext(IMonster caster, params IMonster[] allies)
    {
        return new MonsterCombatContext(caster, CreatePlayer(), allies);
    }

    private static void RegisterSupportModifier(ITargetable target, StatType stat, SupportEffectType effectType,
        int power, int duration = 3)
    {
        var skill = Support(power, stat, duration: duration, cooldown: duration + 2, effectType: effectType);

        RegisterSupportEffect(target, skill, power, duration);
    }

    private static void RegisterSupportEffect(ITargetable target, SupportSkill skill, int power,
        int duration = 3)
    {
        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            duration,
            sourceCaster: target,
            sourceSkill: skill);

        target.ActiveEffectManager.Register(effect);
    }

    private static void RegisterElementalStatus(ITargetable target, ElementalStatusEffectType status, int power,
        int duration = 3)
    {
        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(status),
            power,
            duration,
            sourceCaster: target);

        target.ActiveEffectManager.Register(effect);
    }

    // -------------------------------------------------------
    // GetHighestDamageSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetHighestDamageSkill_MultipleEligibleSkills_SelectsHighestDamage()
    {
        var weak = Martial(120);
        var strong = Martial(180);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(strong, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_MartialMonster_CanSelectMagicalSkill()
    {
        var martial = Martial(120);
        var magic = Magic(200);
        var monster = CreateMonster(DamageType.Martial, 10, martial, magic);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(magic, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_MagicalMonster_CanSelectMartialSkill()
    {
        var magic = Magic(120);
        var martial = Martial(200);
        var monster = CreateMonster(DamageType.Magical, 10, magic, martial);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(martial, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_HybridMonster_EvaluatesBothDamageTypes()
    {
        var martial = Martial(130);
        var magic = Magic(180);
        var monster = CreateMonster(DamageType.Hybrid, 10, martial, magic);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(magic, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_TargetHasHighDefense_PrefersMagicalDamage()
    {
        var martial = Martial(150);
        var magic = Magic(150);
        var monster = CreateMonster(DamageType.Martial, 10, martial, magic);
        var player = CreatePlayer(defense: 100, resistance: 0);

        var result = _selector.GetHighestDamageSkill(monster, player);

        Assert.AreSame(magic, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_TargetHasHighResistance_PrefersMartialDamage()
    {
        var martial = Martial(150);
        var magic = Magic(150);
        var monster = CreateMonster(DamageType.Magical, 10, martial, magic);
        var player = CreatePlayer(defense: 0, resistance: 100);

        var result = _selector.GetHighestDamageSkill(monster, player);

        Assert.AreSame(martial, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_SkillAboveMonsterLevel_IsExcluded()
    {
        var available = Martial(130);
        var tooHigh = Martial(300, requiredLevel: 11);
        var monster = CreateMonster(DamageType.Martial, 10, available, tooHigh);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(available, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_RequiredLevelEqualsMonsterLevel_IsEligible()
    {
        var skill = Martial(150, requiredLevel: 10);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(skill, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_MinimumThreatNotMet_IsExcluded()
    {
        var available = Martial(130);
        var restricted = Martial(300);
        restricted.MinimumThreatLevel = ThreatLevel.Elite;

        var monster = CreateMonster(DamageType.Martial, 10, available, restricted);
        monster.ThreatLevel = ThreatLevel.High;

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(available, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_MinimumThreatEqualsMonsterThreat_IsEligible()
    {
        var skill = Martial(150);
        skill.MinimumThreatLevel = ThreatLevel.High;

        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(skill, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_SkillOnCooldown_IsExcluded()
    {
        var available = Martial(130);
        var onCooldown = Martial(300);
        onCooldown.ElapsedTime = 1;

        var monster = CreateMonster(DamageType.Martial, 10, available, onCooldown);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(available, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_AllEnemiesSkill_IsExcluded()
    {
        var available = Martial(130);
        var allEnemies = Martial(300, target: TargetType.AllEnemies);
        var monster = CreateMonster(DamageType.Martial, 10, available, allEnemies);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(available, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_InvalidSkillCategory_IsExcluded()
    {
        var available = Martial(130);
        var invalid = Martial(300);
        invalid.SkillCategory = SkillCategory.Support;

        var monster = CreateMonster(DamageType.Martial, 10, available, invalid);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(available, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_OnlySupportUltimateAndBossSkills_ReturnsNull()
    {
        var monster = CreateMonster(
            DamageType.Martial,
            10,
            Support(30, StatType.Attack),
            Ultimate(300),
            Boss(300));

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_NoSkills_ReturnsNull()
    {
        var result = _selector.GetHighestDamageSkill(CreateMonster(), CreatePlayer());

        Assert.IsNull(result);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(50)]
    [DataRow(99)]
    [DataRow(100)]
    public void GetHighestDamageSkill_DamageDoesNotExceedBasicAttack_ReturnsNull(int power)
    {
        var monster = CreateMonster(DamageType.Martial, 10, Martial(power));

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_DamageExceedsBasicAttack_ReturnsSkill()
    {
        var skill = Martial(101);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(skill, result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_EqualDamage_PrefersShorterCooldown()
    {
        var slow = Martial(150, cooldown: 6);
        var fast = Martial(150, cooldown: 3);
        var monster = CreateMonster(DamageType.Martial, 10, slow, fast);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(fast, result);
    }

    [DataTestMethod]
    [DataRow(0.80, true)]
    [DataRow(1.00, true)]
    [DataRow(1.20, true)]
    [DataRow(1.35, false)]
    [DataRow(1.50, false)]
    public void GetHighestDamageSkill_BasicAttackMultiplier_ChangesSelection(double multiplierValue, bool expectedSkill)
    {
        var multiplier = (decimal)multiplierValue;
        var skill = Martial(130);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer(), multiplier);

        if (expectedSkill)
            Assert.AreSame(skill, result);
        else
            Assert.IsNull(result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_ElementalBasicAttackOutperformsSkill_ReturnsNull()
    {
        var skill = Martial(120);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 30;

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetHighestDamageSkill_MagicBuff_ChangesPreferredDamageSkill()
    {
        var martial = Martial(150);
        var magic = Magic(120);
        var monster = CreateMonster(DamageType.Martial, 10, martial, magic);
        var player = CreatePlayer();

        Assert.AreSame(martial, _selector.GetHighestDamageSkill(monster, player));

        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Boost, 50);

        Assert.AreSame(magic, _selector.GetHighestDamageSkill(monster, player));
    }

    [TestMethod]
    public void GetHighestDamageSkill_SelectionDoesNotConsumeCooldown()
    {
        var skill = Martial(150);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var elapsedTime = skill.ElapsedTime;

        var result = _selector.GetHighestDamageSkill(monster, CreatePlayer());

        Assert.AreSame(skill, result);
        Assert.AreEqual(elapsedTime, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [DataTestMethod]
    [DataRow(-1.0)]
    public void GetHighestDamageSkill_InvalidMultiplier_ThrowsArgumentOutOfRangeException(double multiplierValue)
    {
        var multiplier = (decimal)multiplierValue;
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _selector.GetHighestDamageSkill(CreateMonster(), CreatePlayer(), multiplier));
    }
    
        // -------------------------------------------------------
    // CanBasicAttackDefeatTarget
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(50, true)]
    [DataRow(99, true)]
    [DataRow(100, true)]
    [DataRow(101, false)]
    [DataRow(150, false)]
    public void CanBasicAttackDefeatTarget_VaryingTargetHealth_ReturnsExpectedResult(int health, bool expected)
    {
        var result = _selector.CanBasicAttackDefeatTarget(CreateMonster(), CreatePlayer(health: health));

        Assert.AreEqual(expected, result);
    }

    [TestMethod]
    public void CanBasicAttackDefeatTarget_TargetAlreadyDead_ReturnsFalse()
    {
        var result = _selector.CanBasicAttackDefeatTarget(CreateMonster(), CreatePlayer(health: 0));

        Assert.IsFalse(result);
    }

    [TestMethod]
    public void CanBasicAttackDefeatTarget_ElementalDamage_CanMakeAttackLethal()
    {
        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 30;

        var result = _selector.CanBasicAttackDefeatTarget(monster, CreatePlayer(health: 120));

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void CanBasicAttackDefeatTarget_TargetMitigation_PreventsLethalPrediction()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(health: 100, defense: 100);

        var result = _selector.CanBasicAttackDefeatTarget(monster, player);

        Assert.IsFalse(result);
    }

    [TestMethod]
    public void CanBasicAttackDefeatTarget_Corrupted_ReducesEstimatedDamage()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(health: 90);

        Assert.IsTrue(_selector.CanBasicAttackDefeatTarget(monster, player));

        RegisterElementalStatus(monster, ElementalStatusEffectType.Corrupted, 20);

        Assert.IsFalse(_selector.CanBasicAttackDefeatTarget(monster, player));
    }

    [DataTestMethod]
    [DataRow(0.8, false)]
    [DataRow(1.0, false)]
    [DataRow(1.2, true)]
    [DataRow(1.5, true)]
    public void CanBasicAttackDefeatTarget_MultiplierAffectsPrediction(double multiplierValue, bool expected)
    {
        var multiplier = (decimal)multiplierValue;
        var result = _selector.CanBasicAttackDefeatTarget(CreateMonster(), CreatePlayer(health: 120), multiplier);

        Assert.AreEqual(expected, result);
    }

    [TestMethod]
    public void CanBasicAttackDefeatTarget_DoesNotDamageTarget()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(health: 50);

        Assert.IsTrue(_selector.CanBasicAttackDefeatTarget(monster, player));

        Assert.AreEqual(50, player.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(-1.0)]
    public void CanBasicAttackDefeatTarget_InvalidMultiplier_ThrowsArgumentOutOfRangeException(double multiplierValue)
    {
        var multiplier = (decimal)multiplierValue;
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _selector.CanBasicAttackDefeatTarget(CreateMonster(), CreatePlayer(), multiplier));
    }
    
        // -------------------------------------------------------
    // GetFinishingDamageSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetFinishingDamageSkill_MultipleLethalSkills_SelectsHighestDamage()
    {
        var weak = Martial(120);
        var strong = Martial(200);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 110));

        Assert.AreSame(strong, result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_DamageEqualsTargetHealth_ReturnsSkill()
    {
        var skill = Martial(150);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.AreSame(skill, result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_NoLethalSkill_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Martial(120), Martial(130));

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_BelowBasicAttackDamageButLethal_ReturnsSkill()
    {
        var skill = Martial(80);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 50));

        Assert.AreSame(skill, result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_TargetAlreadyDead_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Martial(200));

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 0));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_LethalSkillOnCooldown_IsExcluded()
    {
        var skill = Martial(200);
        skill.ElapsedTime = 0;

        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_LevelRequirementNotMet_IsExcluded()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Martial(300, requiredLevel: 11));

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_ThreatRequirementNotMet_IsExcluded()
    {
        var skill = Martial(300);
        skill.MinimumThreatLevel = ThreatLevel.Elite;

        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_AllEnemiesSkill_IsExcluded()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Martial(300, target: TargetType.AllEnemies));

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_UltimateAndBossSkills_AreExcluded()
    {
        var monster = CreateBoss(Ultimate(300), Boss(300));

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_EqualDamage_PrefersShorterCooldown()
    {
        var slow = Martial(200, cooldown: 8);
        var fast = Martial(200, cooldown: 3);

        var monster = CreateMonster(DamageType.Martial, 10, slow, fast);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer(health: 150));

        Assert.AreSame(fast, result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_TargetMitigation_InfluencesSelection()
    {
        var martial = Martial(150);
        var magic = Magic(150);
        var monster = CreateMonster(DamageType.Martial, 10, martial, magic);
        var player = CreatePlayer(health: 150, defense: 100);

        var result = _selector.GetFinishingDamageSkill(monster, player);

        Assert.AreSame(magic, result);
    }

    [TestMethod]
    public void GetFinishingDamageSkill_SelectionDoesNotConsumeCooldown()
    {
        var skill = Martial(200);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetFinishingDamageSkill(monster, CreatePlayer());

        Assert.AreSame(skill, result);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }
    
        // -------------------------------------------------------
    // GetStrongestBossSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetStrongestBossSkill_RegularMonster_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Boss(300));
        var player = CreatePlayer();

        Assert.IsNull(_selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_EliteMonster_ReturnsNull()
    {
        var monster = CreateElite(Boss(300));
        var player = CreatePlayer();

        Assert.IsNull(_selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_MultipleReadySkills_SelectsHighestDamage()
    {
        var weak = Boss(200);
        var strong = Boss(300);
        var monster = CreateBoss(weak, strong);
        var player = CreatePlayer();

        Assert.AreSame(strong, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_StrongerSkillNotReady_SelectsReadySkill()
    {
        var ready = Boss(200);
        var notReady = Boss(300);
        notReady.ElapsedTime = 0;

        var monster = CreateBoss(ready, notReady);
        var player = CreatePlayer();

        Assert.AreSame(ready, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_LevelRequirementNotMet_IsExcluded()
    {
        var available = Boss(200);
        var restricted = Boss(300, requiredLevel: 11);
        var monster = CreateBoss(available, restricted);
        var player = CreatePlayer();

        Assert.AreSame(available, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_AllEnemiesSkill_IsExcluded()
    {
        var available = Boss(200);
        var invalid = Boss(300);
        invalid.TargetType = TargetType.AllEnemies;

        var monster = CreateBoss(available, invalid);
        var player = CreatePlayer();

        Assert.AreSame(available, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_ZeroDamageSkill_IsExcluded()
    {
        var monster = CreateBoss(Boss(0));
        var player = CreatePlayer();

        Assert.IsNull(_selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_EqualDamage_PrefersShorterCooldown()
    {
        var slow = Boss(300, cooldown: 10);
        var fast = Boss(300, cooldown: 5);
        var monster = CreateBoss(slow, fast);
        var player = CreatePlayer();

        Assert.AreSame(fast, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_EffectiveOffensiveStats_InfluenceSelection()
    {
        var martial = Boss(200);
        var magic = Boss(150);
        magic.DamageType = DamageType.Magical;

        var monster = CreateBoss(martial, magic);
        var player = CreatePlayer();

        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Boost, 50);

        Assert.AreSame(magic, _selector.GetStrongestBossSkill(monster, player));
    }

    [TestMethod]
    public void GetStrongestBossSkill_NoBossSkills_ReturnsNull()
    {
        var monster = CreateBoss(Martial(150), Ultimate(300));
        var player = CreatePlayer();

        Assert.IsNull(_selector.GetStrongestBossSkill(monster, player));
    }
    
        // -------------------------------------------------------
    // GetUltimateSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetUltimateSkill_RegularMonster_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Ultimate(300));
        var player = CreatePlayer();

        Assert.IsNull(_selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_EliteMonster_ReturnsEligibleUltimate()
    {
        var skill = Ultimate(250);
        var monster = CreateElite(skill);
        var player = CreatePlayer();

        Assert.AreSame(skill, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_BossMonster_ReturnsEligibleUltimate()
    {
        var skill = Ultimate(250);
        var monster = CreateBoss(skill);
        var player = CreatePlayer();

        Assert.AreSame(skill, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_MultipleReadySkills_ReturnsHighestDamage()
    {
        var weak = Ultimate(200);
        var strong = Ultimate(300);
        var monster = CreateElite(weak, strong);
        var player = CreatePlayer();

        Assert.AreSame(strong, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_StrongerSkillNotReady_SelectsReadySkill()
    {
        var ready = Ultimate(200);
        var notReady = Ultimate(300);
        notReady.ElapsedTime = 0;

        var monster = CreateElite(notReady, ready);
        var player = CreatePlayer();

        Assert.AreSame(ready, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_LevelRequirementNotMet_IsExcluded()
    {
        var available = Ultimate(200);
        var restricted = Ultimate(300, requiredLevel: 11);
        var monster = CreateElite(restricted, available);
        var player = CreatePlayer();

        Assert.AreSame(available, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_ThreatRequirementNotMet_IsExcluded()
    {
        var available = Ultimate(200);
        var restricted = Ultimate(300);
        restricted.MinimumThreatLevel = ThreatLevel.Boss;

        var monster = CreateElite(available, restricted);
        var player = CreatePlayer();

        Assert.AreSame(available, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_AllEnemiesSkill_IsExcluded()
    {
        var skill = Ultimate(300);
        skill.TargetType = TargetType.AllEnemies;

        Assert.IsNull(_selector.GetUltimateSkill(CreateElite(skill), CreatePlayer()));
    }

    [TestMethod]
    public void GetUltimateSkill_ZeroDamageSkill_IsExcluded()
    {
        var elite = CreateElite(Ultimate(0));
        var player = CreatePlayer();
        Assert.IsNull(_selector.GetUltimateSkill(elite, player));
    }

    [TestMethod]
    public void GetUltimateSkill_EqualDamage_PrefersShorterCooldown()
    {
        var slow = Ultimate(300, cooldown: 10);
        var fast = Ultimate(300, cooldown: 5);
        var monster = CreateElite(slow, fast);
        var player = CreatePlayer();

        Assert.AreSame(fast, _selector.GetUltimateSkill(monster, player));
    }

    [TestMethod]
    public void GetUltimateSkill_NoUltimateSkills_ReturnsNull()
    {
        Assert.IsNull(_selector.GetUltimateSkill(CreateElite(Martial(200)), CreatePlayer()));
    }
    
        // -------------------------------------------------------
    // GetSupportSkills
    // -------------------------------------------------------

    [TestMethod]
    public void GetSupportSkills_MixedSkillTypes_ReturnsOnlySupportSkills()
    {
        var support = Support(20, StatType.Health);
        var monster = CreateMonster(
            DamageType.Martial,
            10,
            Martial(150),
            Magic(150),
            support,
            Ultimate(250),
            Boss(300));

        var result = _selector.GetSupportSkills(monster);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(support, result[0]);
    }

    [TestMethod]
    public void GetSupportSkills_AllSupportTargetTypes_AreIncluded()
    {
        var self = Support(20, StatType.Attack);
        var enemy = Support(20, StatType.Defense, TargetType.SingleEnemy);
        var ally = Support(20, StatType.Defense, TargetType.SingleAlly);
        var group = Support(20, StatType.Defense, TargetType.AllAllies);

        var monster = CreateMonster(DamageType.Martial, 10, self, enemy, ally, group);

        var result = _selector.GetSupportSkills(monster);

        CollectionAssert.AreEquivalent(new[] { self, enemy, ally, group }, result);
    }

    [TestMethod]
    public void GetSupportSkills_LevelRequirementNotMet_IsExcluded()
    {
        var available = Support(20, StatType.Health);
        var restricted = Support(50, StatType.Health, requiredLevel: 11);
        var monster = CreateMonster(DamageType.Martial, 10, available, restricted);

        var result = _selector.GetSupportSkills(monster);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(available, result[0]);
    }

    [TestMethod]
    public void GetSupportSkills_ThreatRequirementNotMet_IsExcluded()
    {
        var available = Support(20, StatType.Attack);
        var restricted = Support(50, StatType.Attack);
        restricted.MinimumThreatLevel = ThreatLevel.Elite;

        var monster = CreateMonster(DamageType.Martial, 10, available, restricted);

        var result = _selector.GetSupportSkills(monster);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(available, result[0]);
    }

    [TestMethod]
    public void GetSupportSkills_SkillOnCooldown_IsExcluded()
    {
        var available = Support(20, StatType.Attack);
        var onCooldown = Support(50, StatType.Attack);
        onCooldown.ElapsedTime = 0;

        var monster = CreateMonster(DamageType.Martial, 10, available, onCooldown);

        var result = _selector.GetSupportSkills(monster);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(available, result[0]);
    }

    [TestMethod]
    public void GetSupportSkills_InvalidCategory_IsExcluded()
    {
        var invalid = Support(30, StatType.Attack);
        invalid.SkillCategory = SkillCategory.Basic;

        var monster = CreateMonster(DamageType.Martial, 10, invalid);

        Assert.AreEqual(0, _selector.GetSupportSkills(monster).Count);
    }

    [TestMethod]
    public void GetSupportSkills_NoEligibleSkills_ReturnsEmptyList()
    {
        var result = _selector.GetSupportSkills(CreateMonster());

        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    // -------------------------------------------------------
    // GetBuffSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetBuffSkill_MultipleBuffs_SelectsHighestBenefit()
    {
        var weak = Support(10, StatType.Attack);
        var strong = Support(30, StatType.Defense);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        Assert.AreSame(strong, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_AffectedStatSpecified_SelectsMatchingStat()
    {
        var attack = Support(20, StatType.Attack);
        var defense = Support(50, StatType.Defense);
        var monster = CreateMonster(DamageType.Martial, 10, attack, defense);

        Assert.AreSame(attack, _selector.GetBuffSkill(monster, StatType.Attack));
    }

    [TestMethod]
    public void GetBuffSkill_LowerPowerLongerDuration_CanProvideGreaterBenefit()
    {
        var shortBuff = Support(40, StatType.Attack, duration: 1);
        var longBuff = Support(25, StatType.Attack, duration: 3);
        var monster = CreateMonster(DamageType.Martial, 10, shortBuff, longBuff);

        Assert.AreSame(longBuff, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_EqualBenefit_PrefersShorterCooldown()
    {
        var slow = Support(25, StatType.Attack, cooldown: 8);
        var fast = Support(25, StatType.Attack, cooldown: 5);
        var monster = CreateMonster(DamageType.Martial, 10, slow, fast);

        Assert.AreSame(fast, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_HealingSkill_IsExcluded()
    {
        var buff = Support(20, StatType.Attack);
        var healing = Support(100, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, buff, healing);

        Assert.AreSame(buff, _selector.GetBuffSkill(monster));
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void GetBuffSkill_NonSelfTargetingSkill_IsExcluded(TargetType targetType)
    {
        var skill = Support(50, StatType.Defense, targetType);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_ReductionSkill_IsExcluded()
    {
        var skill = Support(30, StatType.Attack, effectType: SupportEffectType.Reduce);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_DuplicateActiveEffect_IsExcluded()
    {
        var skill = Support(30, StatType.Attack);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        RegisterSupportEffect(monster, skill, 30);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [DataTestMethod]
    [DataRow(0, 5)]
    [DataRow(-1, 5)]
    [DataRow(5, 5)]
    [DataRow(6, 5)]
    public void GetBuffSkill_InvalidDuration_IsExcluded(int duration, int cooldown)
    {
        var skill = Support(30, StatType.Attack, duration: duration, cooldown: cooldown);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_ZeroPower_IsExcluded()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(0, StatType.Attack));

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_ZeroBaseline_IsExcluded()
    {
        var skill = Support(50, StatType.Defense);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        monster.DefensePower = 0;

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_IncompatibleOffensiveStat_IsExcluded()
    {
        var skill = Support(50, StatType.Magic);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_CompatibleDamageSkill_AllowsOffTypeOffensiveBuff()
    {
        var buff = Support(30, StatType.Magic);
        var monster = CreateMonster(DamageType.Martial, 10, buff, Magic(150));

        Assert.AreSame(buff, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_CompatibleDamageSkillOnCooldown_StillAllowsBuff()
    {
        var buff = Support(30, StatType.Magic);
        var damage = Magic(150);
        damage.ElapsedTime = 0;

        var monster = CreateMonster(DamageType.Martial, 10, buff, damage);

        Assert.AreSame(buff, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_CompatibleDamageSkillAboveLevel_DoesNotAllowBuff()
    {
        var buff = Support(30, StatType.Magic);
        var monster = CreateMonster(DamageType.Martial, 10, buff, Magic(150, requiredLevel: 11));

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_StatAtBoostCap_ReturnsNull()
    {
        var skill = Support(30, StatType.Attack);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 100);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_PartialCapacity_RemainsEligible()
    {
        var skill = Support(30, StatType.Attack);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 90);

        Assert.AreSame(skill, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_PartialCapacity_ScoresApplicablePower()
    {
        var attack = Support(50, StatType.Attack);
        var defense = Support(20, StatType.Defense);
        var monster = CreateMonster(DamageType.Martial, 10, attack, defense);

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 90);

        Assert.AreSame(defense, _selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_OpposingReduction_DoesNotRestoreBoostCapacity()
    {
        var skill = Support(30, StatType.Attack);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 100);
        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Reduce, 50);

        Assert.IsNull(_selector.GetBuffSkill(monster));
    }

    [TestMethod]
    public void GetBuffSkill_NoMatchingStat_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(30, StatType.Attack));

        Assert.IsNull(_selector.GetBuffSkill(monster, StatType.Resistance));
    }

    [TestMethod]
    public void GetBuffSkill_SelectionDoesNotRegisterEffectOrConsumeCooldown()
    {
        var skill = Support(30, StatType.Attack);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.AreSame(skill, _selector.GetBuffSkill(monster));

        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }
    
        // -------------------------------------------------------
    // GetDebuffSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetDebuffSkill_MultipleDebuffs_SelectsHighestBenefit()
    {
        var weak = Support(10, StatType.Attack, TargetType.SingleEnemy);
        var strong = Support(30, StatType.Defense, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);
        var player = CreatePlayer(defense: 100);

        Assert.AreSame(strong, _selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_AffectedStatSpecified_SelectsMatchingStat()
    {
        var attack = Support(20, StatType.Attack, TargetType.SingleEnemy);
        var defense = Support(50, StatType.Defense, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, attack, defense);
        var player = CreatePlayer(defense: 100);

        Assert.AreSame(attack, _selector.GetDebuffSkill(monster, player, StatType.Attack));
    }

    [TestMethod]
    public void GetDebuffSkill_TargetBaselineInfluencesBenefit()
    {
        var attack = Support(40, StatType.Attack, TargetType.SingleEnemy);
        var magic = Support(20, StatType.Magic, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, attack, magic);
        var player = CreatePlayer(attack: 20, magic: 100);

        Assert.AreSame(magic, _selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_LowerPowerLongerDuration_CanProvideGreaterBenefit()
    {
        var shortDebuff = Support(40, StatType.Attack, TargetType.SingleEnemy, duration: 1);
        var longDebuff = Support(25, StatType.Attack, TargetType.SingleEnemy, duration: 3);
        var monster = CreateMonster(DamageType.Martial, 10, shortDebuff, longDebuff);

        Assert.AreSame(longDebuff, _selector.GetDebuffSkill(monster, CreatePlayer()));
    }

    [TestMethod]
    public void GetDebuffSkill_EqualBenefit_PrefersShorterCooldown()
    {
        var slow = Support(25, StatType.Attack, TargetType.SingleEnemy, cooldown: 8);
        var fast = Support(25, StatType.Attack, TargetType.SingleEnemy, cooldown: 5);
        var monster = CreateMonster(DamageType.Martial, 10, slow, fast);

        Assert.AreSame(fast, _selector.GetDebuffSkill(monster, CreatePlayer()));
    }

    [TestMethod]
    public void GetDebuffSkill_HealthReduction_IsExcluded()
    {
        var skill = Support(30, StatType.Health, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetDebuffSkill(monster, CreatePlayer()));
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    [DataRow(TargetType.AllEnemies)]
    public void GetDebuffSkill_UnsupportedTargetType_IsExcluded(TargetType targetType)
    {
        var skill = Support(30, StatType.Attack, targetType, effectType: SupportEffectType.Reduce);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetDebuffSkill(monster, CreatePlayer()));
    }

    [TestMethod]
    public void GetDebuffSkill_BoostEffect_IsExcluded()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy, effectType: SupportEffectType.Boost);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetDebuffSkill(monster, CreatePlayer()));
    }

    [TestMethod]
    public void GetDebuffSkill_DuplicateActiveEffect_IsExcluded()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer();

        RegisterSupportEffect(player, skill, 30);

        Assert.IsNull(_selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_TargetStatIsZero_ReturnsNull()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer(defense: 0);

        Assert.IsNull(_selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_ElementalStatusReducesEffectiveStatToZero_ReturnsNull()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer(defense: 10);

        RegisterElementalStatus(player, ElementalStatusEffectType.Charred, 10);

        Assert.IsNull(_selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_TargetStatAtReductionCap_ReturnsNull()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer();

        RegisterSupportModifier(player, StatType.Attack, SupportEffectType.Reduce, 60);

        Assert.IsNull(_selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_PartialCapacity_RemainsEligible()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer();

        RegisterSupportModifier(player, StatType.Attack, SupportEffectType.Reduce, 50);

        Assert.AreSame(skill, _selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_PartialCapacity_ScoresApplicablePower()
    {
        var attack = Support(50, StatType.Attack, TargetType.SingleEnemy);
        var magic = Support(20, StatType.Magic, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, attack, magic);
        var player = CreatePlayer();

        RegisterSupportModifier(player, StatType.Attack, SupportEffectType.Reduce, 55);

        Assert.AreSame(magic, _selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_OpposingBoost_DoesNotRestoreReductionCapacity()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer();

        RegisterSupportModifier(player, StatType.Attack, SupportEffectType.Reduce, 60);
        RegisterSupportModifier(player, StatType.Attack, SupportEffectType.Boost, 100);

        Assert.IsNull(_selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_FractionalReduction_RemainsEligible()
    {
        var skill = Support(50, StatType.Speed, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer(speed: 1);

        Assert.AreEqual(0.5M, skill.CalculateApplicableSupportPower(monster, player));
        Assert.AreSame(skill, _selector.GetDebuffSkill(monster, player));
    }

    [TestMethod]
    public void GetDebuffSkill_SelectionDoesNotModifyTarget()
    {
        var skill = Support(30, StatType.Attack, TargetType.SingleEnemy);
        var monster = CreateMonster(DamageType.Martial, 10, skill);
        var player = CreatePlayer();

        Assert.AreSame(skill, _selector.GetDebuffSkill(monster, player));

        Assert.AreEqual(100M, player.GetStat(StatType.Attack));
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }
    
        // -------------------------------------------------------
    // GetHealingSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetHealingSkill_ExactPowerMatch_SelectsMatchingSkill()
    {
        var weak = Support(10, StatType.Health);
        var exact = Support(30, StatType.Health);
        var strong = Support(50, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weak, exact, strong);

        Assert.AreSame(exact, _selector.GetHealingSkill(monster, 30));
    }

    [TestMethod]
    public void GetHealingSkill_NoExactMatch_SelectsClosestHealingAmount()
    {
        var weak = Support(10, StatType.Health);
        var closest = Support(28, StatType.Health);
        var strong = Support(50, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weak, closest, strong);

        Assert.AreSame(closest, _selector.GetHealingSkill(monster, 30));
    }

    [TestMethod]
    public void GetHealingSkill_ClosestHealingBelowDesired_SelectsWeakerHeal()
    {
        var weaker = Support(25, StatType.Health);
        var stronger = Support(40, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weaker, stronger);

        Assert.AreSame(weaker, _selector.GetHealingSkill(monster, 30));
    }

    [TestMethod]
    public void GetHealingSkill_UsesPercentageOfMaximumHealth()
    {
        var weak = Support(10, StatType.Health);
        var strong = Support(20, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        monster.MaxHealth = 200;
        monster.CurrentHealth = 100;

        Assert.AreSame(strong, _selector.GetHealingSkill(monster, 40));
    }

    [TestMethod]
    public void GetHealingSkill_HealingExceedsMissingHealth_CapsEffectiveHealing()
    {
        var weak = Support(10, StatType.Health);
        var strong = Support(80, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        monster.CurrentHealth = 80;

        Assert.AreSame(strong, _selector.GetHealingSkill(monster, 20));
    }

    [TestMethod]
    public void GetHealingSkill_DesiredHealingExceedsMissingHealth_UsesMissingHealth()
    {
        var exact = Support(20, StatType.Health, cooldown: 3);
        var excessive = Support(80, StatType.Health, cooldown: 6);
        var monster = CreateMonster(DamageType.Martial, 10, excessive, exact);

        monster.CurrentHealth = 80;

        Assert.AreSame(exact, _selector.GetHealingSkill(monster, 100));
    }

    [TestMethod]
    public void GetHealingSkill_Frozen_InfluencesSelection()
    {
        var weak = Support(20, StatType.Health);
        var strong = Support(40, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, weak, strong);

        RegisterElementalStatus(monster, ElementalStatusEffectType.Frozen, 20);

        Assert.AreSame(strong, _selector.GetHealingSkill(monster, 20));
    }

    [TestMethod]
    public void GetHealingSkill_FrozenCompletelyNegatesHealing_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(20, StatType.Health));

        RegisterElementalStatus(monster, ElementalStatusEffectType.Frozen, 30);

        Assert.IsNull(_selector.GetHealingSkill(monster, 20));
    }

    [TestMethod]
    public void GetHealingSkill_FullHealth_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Health));
        monster.CurrentHealth = monster.MaxHealth;

        Assert.IsNull(_selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_DeadMonster_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Health));
        monster.CurrentHealth = 0;

        Assert.IsNull(_selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_ZeroDesiredHealing_ReturnsNull()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Health));

        Assert.IsNull(_selector.GetHealingSkill(monster, 0));
    }

    [TestMethod]
    public void GetHealingSkill_NegativeDesiredHealing_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _selector.GetHealingSkill(CreateMonster(), -1));
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void GetHealingSkill_NonSelfTargetingSkill_IsExcluded(TargetType target)
    {
        var skill = Support(50, StatType.Health, target);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_NonHealthSupportSkill_IsExcluded()
    {
        var monster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Defense));

        Assert.IsNull(_selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_HealthReduction_IsExcluded()
    {
        var skill = Support(50, StatType.Health, effectType: SupportEffectType.Reduce);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_EqualHealingDifference_PrefersShorterCooldown()
    {
        var slow = Support(20, StatType.Health, cooldown: 8);
        var fast = Support(40, StatType.Health, cooldown: 3);
        var monster = CreateMonster(DamageType.Martial, 10, slow, fast);

        Assert.AreSame(fast, _selector.GetHealingSkill(monster, 30));
    }

    [TestMethod]
    public void GetHealingSkill_StatModifiersAtCap_DoesNotRestrictHealing()
    {
        var skill = Support(50, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 100);
        RegisterSupportModifier(monster, StatType.Defense, SupportEffectType.Boost, 100);
        RegisterSupportModifier(monster, StatType.Resistance, SupportEffectType.Reduce, 60);

        Assert.AreSame(skill, _selector.GetHealingSkill(monster, 50));
    }

    [TestMethod]
    public void GetHealingSkill_SelectionDoesNotHealMonsterOrConsumeCooldown()
    {
        var skill = Support(50, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.AreSame(skill, _selector.GetHealingSkill(monster, 50));

        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }
    
        // -------------------------------------------------------
    // GetAllyBuffSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetAllyBuffSkill_NoAllies_ReturnsNull()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Support(30, StatType.Defense, TargetType.SingleAlly));

        Assert.IsNull(_selector.GetAllyBuffSkill(CreateContext(caster)));
    }

    [TestMethod]
    public void GetAllyBuffSkill_SingleAlly_SelectsEligibleRecipient()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(skill, result.Skill);
        Assert.AreEqual(1, result.Targets.Count);
        Assert.AreSame(ally, result.Targets[0]);
        Assert.AreEqual(90M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MultipleAllies_SelectsHighestBenefitRecipient()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var weaker = CreateMonster();
        var stronger = CreateMonster();

        weaker.DefensePower = 50;
        stronger.DefensePower = 100;

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, weaker, stronger));

        Assert.IsNotNull(result);
        Assert.AreSame(stronger, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_GroupBuff_IncludesAllEligibleAllies()
    {
        var skill = Support(20, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, first, second));

        Assert.IsNotNull(result);
        Assert.AreSame(skill, result.Skill);
        Assert.AreEqual(2, result.Targets.Count);
        Assert.AreEqual(120M, result.EstimatedBenefit);

        CollectionAssert.AreEquivalent(
            new ITargetable[] { first, second },
            result.Targets.ToList());
    }

    [TestMethod]
    public void GetAllyBuffSkill_GroupBuff_CanOutperformSingleTargetBuff()
    {
        var single = Support(30, StatType.Defense, TargetType.SingleAlly);
        var group = Support(20, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster(), CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(group, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_OneAlly_StrongerSingleTargetBuffWins()
    {
        var single = Support(30, StatType.Defense, TargetType.SingleAlly);
        var group = Support(20, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(single, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_CasterInAllyCollection_IsExcluded()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(ally, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_DeadAlly_IsExcluded()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var dead = CreateMonster();
        var living = CreateMonster();

        dead.CurrentHealth = 0;

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, dead, living));

        Assert.IsNotNull(result);
        Assert.AreSame(living, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_DuplicateAllyReference_IsCountedOnce()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, ally, ally, ally));

        Assert.IsNotNull(result);
        Assert.AreEqual(1, result.Targets.Count);
        Assert.AreEqual(90M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyBuffSkill_DistinctAlliesWithIdenticalStats_AreBothIncluded()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, first, second));

        Assert.IsNotNull(result);
        Assert.AreEqual(2, result.Targets.Count);
    }

    [TestMethod]
    public void GetAllyBuffSkill_AffectedStatSpecified_SelectsMatchingSkill()
    {
        var attack = Support(20, StatType.Attack, TargetType.SingleAlly);
        var defense = Support(50, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, attack, defense);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()), StatType.Attack);

        Assert.IsNotNull(result);
        Assert.AreSame(attack, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_SingleAllyFilter_ExcludesGroupBuff()
    {
        var single = Support(20, StatType.Defense, TargetType.SingleAlly);
        var group = Support(50, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()), targetType: TargetType.SingleAlly);

        Assert.IsNotNull(result);
        Assert.AreSame(single, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_AllAlliesFilter_ExcludesSingleTargetBuff()
    {
        var single = Support(50, StatType.Defense, TargetType.SingleAlly);
        var group = Support(20, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()), targetType: TargetType.AllAllies);

        Assert.IsNotNull(result);
        Assert.AreSame(group, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargetsNotMet_ReturnsNull()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()), targetType: TargetType.AllAllies, minimumTargets: 2);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargetsMet_ReturnsGroupBuff()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var context = CreateContext(caster, CreateMonster(), CreateMonster());

        var result = _selector.GetAllyBuffSkill(context, targetType: TargetType.AllAllies, minimumTargets: 2);

        Assert.IsNotNull(result);
        Assert.AreSame(skill, result.Skill);
        Assert.AreEqual(2, result.Targets.Count);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargetsGreaterThanOne_ExcludesSingleTargetSkills()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var context = CreateContext(caster, CreateMonster(), CreateMonster());

        Assert.IsNull(_selector.GetAllyBuffSkill(context, minimumTargets: 2));
    }

    [TestMethod]
    public void GetAllyBuffSkill_DuplicateEffectOnAlly_ExcludesRecipient()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var affected = CreateMonster();
        var unaffected = CreateMonster();

        RegisterSupportEffect(affected, skill, 30);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, affected, unaffected));

        Assert.IsNotNull(result);
        Assert.AreSame(unaffected, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_IncompatibleOffensiveStat_ExcludesAlly()
    {
        var skill = Support(30, StatType.Attack, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var martial = CreateMonster();
        var magical = CreateMonster(DamageType.Magical);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, martial, magical));

        Assert.IsNotNull(result);
        Assert.AreSame(martial, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_CompatibleDamageSkill_AllowsOffTypeBuff()
    {
        var skill = Support(30, StatType.Magic, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster(DamageType.Martial, 10, Magic(150));

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(ally, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyBuffSkill_HybridAlly_CanReceiveBothOffensiveBuffTypes()
    {
        var attack = Support(30, StatType.Attack, TargetType.SingleAlly);
        var magic = Support(30, StatType.Magic, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, attack, magic);
        var ally = CreateMonster(DamageType.Hybrid);
        var context = CreateContext(caster, ally);

        Assert.AreSame(attack, _selector.GetAllyBuffSkill(context, StatType.Attack)?.Skill);
        Assert.AreSame(magic, _selector.GetAllyBuffSkill(context, StatType.Magic)?.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_AllyAtBoostCap_IsExcluded()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        RegisterSupportModifier(ally, StatType.Defense, SupportEffectType.Boost, 100);

        Assert.IsNull(_selector.GetAllyBuffSkill(CreateContext(caster, ally)));
    }

    [TestMethod]
    public void GetAllyBuffSkill_GroupBuff_UsesCombinedApplicablePower()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);

        var capped = CreateMonster();
        var partial = CreateMonster();
        var unrestricted = CreateMonster();

        RegisterSupportModifier(capped, StatType.Defense, SupportEffectType.Boost, 100);
        RegisterSupportModifier(partial, StatType.Defense, SupportEffectType.Boost, 90);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, capped, partial, unrestricted));

        Assert.IsNotNull(result);
        Assert.AreEqual(2, result.Targets.Count);
        Assert.AreEqual(120M, result.EstimatedBenefit);

        CollectionAssert.AreEquivalent(
            new ITargetable[] { partial, unrestricted },
            result.Targets.ToList());
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargets_ExcludesCappedAllies()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var capped = CreateMonster();
        var eligible = CreateMonster();

        RegisterSupportModifier(capped, StatType.Defense, SupportEffectType.Boost, 100);

        var result = _selector.GetAllyBuffSkill(
            CreateContext(caster, capped, eligible),
            targetType: TargetType.AllAllies,
            minimumTargets: 2);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargets_ExcludesIncompatibleAllies()
    {
        var skill = Support(30, StatType.Attack, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var martial = CreateMonster();
        var magical = CreateMonster(DamageType.Magical);

        var result = _selector.GetAllyBuffSkill(
            CreateContext(caster, martial, magical),
            targetType: TargetType.AllAllies,
            minimumTargets: 2);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetAllyBuffSkill_MinimumTargets_FiltersCandidatesBeforeRanking()
    {
        var attack = Support(100, StatType.Attack, TargetType.AllAllies);
        var defense = Support(20, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, attack, defense);

        var martial = CreateMonster();
        var magical = CreateMonster(DamageType.Magical);

        var result = _selector.GetAllyBuffSkill(
            CreateContext(caster, martial, magical),
            targetType: TargetType.AllAllies,
            minimumTargets: 2);

        Assert.IsNotNull(result);
        Assert.AreSame(defense, result.Skill);
        Assert.AreEqual(2, result.Targets.Count);
    }

    [TestMethod]
    public void GetAllyBuffSkill_HealthSkill_IsExcluded()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Support(30, StatType.Health, TargetType.SingleAlly));

        Assert.IsNull(_selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster())));
    }

    [TestMethod]
    public void GetAllyBuffSkill_ReductionSkill_IsExcluded()
    {
        var skill = Support(30, StatType.Defense, TargetType.SingleAlly, effectType: SupportEffectType.Reduce);
        var caster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster())));
    }

    [TestMethod]
    public void GetAllyBuffSkill_EqualBenefit_PrefersShorterCooldown()
    {
        var slow = Support(30, StatType.Defense, TargetType.SingleAlly, cooldown: 8);
        var fast = Support(30, StatType.Defense, TargetType.SingleAlly, cooldown: 5);
        var caster = CreateMonster(DamageType.Martial, 10, slow, fast);

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(fast, result.Skill);
    }

    [TestMethod]
    public void GetAllyBuffSkill_SelectionDoesNotModifyRecipients()
    {
        var skill = Support(30, StatType.Defense, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        var result = _selector.GetAllyBuffSkill(CreateContext(caster, first, second));

        Assert.IsNotNull(result);
        Assert.AreEqual(0, first.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, second.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetAllyBuffSkill_InvalidMinimumTargets_ThrowsArgumentOutOfRangeException(int minimumTargets)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _selector.GetAllyBuffSkill(CreateContext(CreateMonster()), minimumTargets: minimumTargets));
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.AllEnemies)]
    public void GetAllyBuffSkill_InvalidTargetType_ThrowsArgumentOutOfRangeException(TargetType targetType)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _selector.GetAllyBuffSkill(CreateContext(CreateMonster()), targetType: targetType));
    }
    
        // -------------------------------------------------------
    // GetAllyHealingSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetAllyHealingSkill_NoAllies_ReturnsNull()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Support(30, StatType.Health, TargetType.SingleAlly));

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster)));
    }

    [TestMethod]
    public void GetAllyHealingSkill_InjuredAlly_SelectsHealingSkill()
    {
        var skill = Support(30, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(skill, result.Skill);
        Assert.AreSame(ally, result.Targets.Single());
        Assert.AreEqual(30M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_MultipleInjuredAllies_SelectsHighestEffectiveHealing()
    {
        var skill = Support(50, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var lightlyInjured = CreateMonster();
        var heavilyInjured = CreateMonster();

        lightlyInjured.CurrentHealth = 80;
        heavilyInjured.CurrentHealth = 20;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, lightlyInjured, heavilyInjured));

        Assert.IsNotNull(result);
        Assert.AreSame(heavilyInjured, result.Targets.Single());
        Assert.AreEqual(50M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_UsesRecipientMaximumHealth()
    {
        var skill = Support(25, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        ally.MaxHealth = 200;
        ally.CurrentHealth = 100;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreEqual(50M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_HealingExceedsMissingHealth_CapsBenefit()
    {
        var skill = Support(50, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        ally.CurrentHealth = 90;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreEqual(10M, result.EstimatedBenefit);
    }

    [DataTestMethod]
    [DataRow(20, 0.25, true)]
    [DataRow(25, 0.25, true)]
    [DataRow(26, 0.25, false)]
    [DataRow(50, 0.50, true)]
    [DataRow(51, 0.50, false)]
    [DataRow(99, 1.00, true)]
    [DataRow(100, 1.00, false)]
    [DataRow(1, 0.00, false)]
    public void GetAllyHealingSkill_HealthThreshold_ControlsEligibility(int health, double thresholdValue, bool expectedEligible)
    {
        var threshold = (decimal)thresholdValue;
        var skill = Support(30, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        ally.CurrentHealth = health;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally), threshold);

        Assert.AreEqual(expectedEligible, result != null);
    }

    [TestMethod]
    public void GetAllyHealingSkill_DeadAlly_IsExcluded()
    {
        var skill = Support(50, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        ally.CurrentHealth = 0;

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, ally)));
    }

    [TestMethod]
    public void GetAllyHealingSkill_CasterInAllyCollection_IsExcluded()
    {
        var skill = Support(50, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, caster)));
    }

    [TestMethod]
    public void GetAllyHealingSkill_Frozen_ReducesEstimatedBenefit()
    {
        var skill = Support(50, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        RegisterElementalStatus(ally, ElementalStatusEffectType.Frozen, 20);

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreEqual(30M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_FrozenCompletelyNegatesHealing_ExcludesAlly()
    {
        var skill = Support(20, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        RegisterElementalStatus(ally, ElementalStatusEffectType.Frozen, 30);

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, ally)));
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_SumsEffectiveHealing()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        first.CurrentHealth = 90;
        second.CurrentHealth = 50;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, first, second));

        Assert.IsNotNull(result);
        Assert.AreEqual(2, result.Targets.Count);
        Assert.AreEqual(40M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_IncludesInjuredAlliesAboveThreshold()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var critical = CreateMonster();
        var injured = CreateMonster();

        critical.CurrentHealth = 20;
        injured.CurrentHealth = 80;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, critical, injured), 0.25M);

        Assert.IsNotNull(result);
        Assert.AreEqual(2, result.Targets.Count);
        Assert.AreEqual(50M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_NoRecipientMeetsThreshold_ReturnsNull()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        first.CurrentHealth = 50;
        second.CurrentHealth = 80;

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, first, second), 0.25M));
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_CriticalRecipientCannotBenefit_ReturnsNull()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var critical = CreateMonster();
        var injured = CreateMonster();

        critical.CurrentHealth = 20;
        injured.CurrentHealth = 80;

        RegisterElementalStatus(critical, ElementalStatusEffectType.Frozen, 30);

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, critical, injured), 0.25M));
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_ExcludesFullHealthAndDeadAllies()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);

        var fullHealth = CreateMonster();
        var dead = CreateMonster();
        var injured = CreateMonster();

        fullHealth.CurrentHealth = fullHealth.MaxHealth;
        dead.CurrentHealth = 0;

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, fullHealth, dead, injured));

        Assert.IsNotNull(result);
        Assert.AreSame(injured, result.Targets.Single());
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_DuplicateReferencesAreCountedOnce()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally, ally));

        Assert.IsNotNull(result);
        Assert.AreEqual(1, result.Targets.Count);
        Assert.AreEqual(30M, result.EstimatedBenefit);
    }

    [TestMethod]
    public void GetAllyHealingSkill_GroupHeal_CanOutperformSingleTargetHeal()
    {
        var single = Support(40, StatType.Health, TargetType.SingleAlly);
        var group = Support(25, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, CreateMonster(), CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(group, result.Skill);
    }

    [TestMethod]
    public void GetAllyHealingSkill_OneInjuredAlly_PrefersStrongerSingleTargetHeal()
    {
        var single = Support(40, StatType.Health, TargetType.SingleAlly);
        var group = Support(25, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, single, group);

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(single, result.Skill);
    }

    [TestMethod]
    public void GetAllyHealingSkill_EqualEffectiveHealing_PrefersShorterCooldown()
    {
        var slow = Support(30, StatType.Health, TargetType.SingleAlly, cooldown: 8);
        var fast = Support(30, StatType.Health, TargetType.SingleAlly, cooldown: 3);
        var caster = CreateMonster(DamageType.Martial, 10, slow, fast);

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(fast, result.Skill);
    }

    [TestMethod]
    public void GetAllyHealingSkill_SelfHealingSkill_IsExcluded()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Health));

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, CreateMonster())));
    }

    [TestMethod]
    public void GetAllyHealingSkill_NonHealthBuff_IsExcluded()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Support(50, StatType.Defense, TargetType.SingleAlly));

        Assert.IsNull(_selector.GetAllyHealingSkill(CreateContext(caster, CreateMonster())));
    }

    [TestMethod]
    public void GetAllyHealingSkill_ModifierCaps_DoNotRestrictHealing()
    {
        var skill = Support(30, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        RegisterSupportModifier(ally, StatType.Defense, SupportEffectType.Boost, 100);

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(skill, result.Skill);
    }

    [TestMethod]
    public void GetAllyHealingSkill_SelectionDoesNotHealRecipientsOrConsumeCooldown()
    {
        var skill = Support(30, StatType.Health, TargetType.AllAllies);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var first = CreateMonster();
        var second = CreateMonster();

        var result = _selector.GetAllyHealingSkill(CreateContext(caster, first, second));

        Assert.IsNotNull(result);
        Assert.AreEqual(50, first.CurrentHealth);
        Assert.AreEqual(50, second.CurrentHealth);
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }

    [DataTestMethod]
    [DataRow(-0.1)]
    [DataRow(1.1)]
    public void GetAllyHealingSkill_InvalidThreshold_ThrowsArgumentOutOfRangeException(double thresholdValue)
    {
        var threshold = (decimal)thresholdValue;
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _selector.GetAllyHealingSkill(CreateContext(CreateMonster()), threshold));
    }
    
        // -------------------------------------------------------
    // GetBestAllySupportSkill
    // -------------------------------------------------------

    [TestMethod]
    public void GetBestAllySupportSkill_HealingAndBuffAvailable_PrioritizesHealing()
    {
        var heal = Support(10, StatType.Health, TargetType.SingleAlly);
        var buff = Support(80, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, buff);

        var result = _selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster()));

        Assert.IsNotNull(result);
        Assert.AreSame(heal, result.Skill);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_HealingThresholdNotMet_FallsBackToBuff()
    {
        var heal = Support(30, StatType.Health, TargetType.SingleAlly);
        var buff = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, buff);

        var result = _selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster()), healingThreshold: 0.25M);

        Assert.IsNotNull(result);
        Assert.AreSame(buff, result.Skill);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_HealthSpecified_SelectsHealingOnly()
    {
        var heal = Support(20, StatType.Health, TargetType.SingleAlly);
        var buff = Support(80, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, buff);

        var result = _selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster()), StatType.Health);

        Assert.IsNotNull(result);
        Assert.AreSame(heal, result.Skill);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_HealthSpecified_NoHealingAvailable_ReturnsNull()
    {
        var buff = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, buff);

        Assert.IsNull(_selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster()), StatType.Health));
    }

    [TestMethod]
    public void GetBestAllySupportSkill_NonHealthStatSpecified_SelectsMatchingBuff()
    {
        var heal = Support(50, StatType.Health, TargetType.SingleAlly);
        var attack = Support(50, StatType.Attack, TargetType.SingleAlly);
        var defense = Support(20, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, attack, defense);

        var result = _selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster()), StatType.Defense);

        Assert.IsNotNull(result);
        Assert.AreSame(defense, result.Skill);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_RequestedBuffAtCap_DoesNotFallBackToHealing()
    {
        var heal = Support(50, StatType.Health, TargetType.SingleAlly);
        var buff = Support(30, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, buff);
        var ally = CreateMonster();

        RegisterSupportModifier(ally, StatType.Defense, SupportEffectType.Boost, 100);

        Assert.IsNull(_selector.GetBestAllySupportSkill(CreateContext(caster, ally), StatType.Defense));
    }

    [TestMethod]
    public void GetBestAllySupportSkill_AllBuffsAtCap_SelectsEligibleHealing()
    {
        var heal = Support(30, StatType.Health, TargetType.SingleAlly);
        var buff = Support(50, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, heal, buff);
        var ally = CreateMonster();

        RegisterSupportModifier(ally, StatType.Defense, SupportEffectType.Boost, 100);

        var result = _selector.GetBestAllySupportSkill(CreateContext(caster, ally));

        Assert.IsNotNull(result);
        Assert.AreSame(heal, result.Skill);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_NoEligibleSupport_ReturnsNull()
    {
        var caster = CreateMonster(DamageType.Martial, 10, Martial(150));

        Assert.IsNull(_selector.GetBestAllySupportSkill(CreateContext(caster, CreateMonster())));
    }
    
        // -------------------------------------------------------
    // Argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void SelectorMethods_NullMonster_ThrowArgumentNullException()
    {
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetHighestDamageSkill(null!, player));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.CanBasicAttackDefeatTarget(null!, player));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetFinishingDamageSkill(null!, player));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetStrongestBossSkill(null!, CreatePlayer()));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetSupportSkills(null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetDebuffSkill(null!, player));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetHealingSkill(null!, 10));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetBuffSkill(null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetUltimateSkill(null!, CreatePlayer()));
    }

    [TestMethod]
    public void SelectorMethods_NullPlayer_ThrowArgumentNullException()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetHighestDamageSkill(monster, null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.CanBasicAttackDefeatTarget(monster, null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetFinishingDamageSkill(monster, null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetDebuffSkill(monster, null!));
    }

    [TestMethod]
    public void AllySelectorMethods_NullContext_ThrowArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyBuffSkill(null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyHealingSkill(null!));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetBestAllySupportSkill(null!));
    }

    [TestMethod]
    public void AllySelectorMethods_NullCaster_ThrowArgumentNullException()
    {
        var context = new MonsterCombatContext(null!, CreatePlayer(), []);

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyBuffSkill(context));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyHealingSkill(context));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetBestAllySupportSkill(context));
    }

    [TestMethod]
    public void AllySelectorMethods_NullAllies_ThrowArgumentNullException()
    {
        var context = new MonsterCombatContext(CreateMonster(), CreatePlayer(), null!);

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyBuffSkill(context));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetAllyHealingSkill(context));

        Assert.ThrowsException<ArgumentNullException>(
            () => _selector.GetBestAllySupportSkill(context));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_MatchingResilienceReducesElementalDamageOnly()
    {
        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 30;
        var player = CreatePlayer(defense: 20, armorResilience: 12, resilienceElement: ElementType.Fire);

        Assert.AreEqual(98M, _selector.EstimateBasicAttackDamage(monster, player));

        monster.AttackElement = ElementType.Ice;
        Assert.AreEqual(110M, _selector.EstimateBasicAttackDamage(monster, player));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_HybridUsesHalfOfDominantMitigation()
    {
        var monster = CreateMonster(DamageType.Hybrid);
        var player = CreatePlayer(defense: 20, resistance: 40);

        Assert.AreEqual(80M, _selector.EstimateBasicAttackDamage(monster, player));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_BlindedSplitsOddBonusBeforeRounding()
    {
        var monster = CreateMonster();
        monster.AttackPower = 10M;
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 8;
        var player = CreatePlayer();
        RegisterElementalStatus(player, ElementalStatusEffectType.Blinded, 5);

        Assert.AreEqual(24M, _selector.EstimateBasicAttackDamage(monster, player));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_ZeroDamageDoesNotGainBlindedBonus()
    {
        var monster = CreateMonster();
        monster.AttackPower = 0M;
        var player = CreatePlayer();
        RegisterElementalStatus(player, ElementalStatusEffectType.Blinded, 5);

        Assert.AreEqual(0M, _selector.EstimateBasicAttackDamage(monster, player));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_CombinedIntegerMaximum_ReturnsDecimalTotal()
    {
        var monster = CreateMonster();
        monster.AttackPower = int.MaxValue;
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = int.MaxValue;

        Assert.AreEqual(2M * int.MaxValue, _selector.EstimateBasicAttackDamage(monster, CreatePlayer()));
    }

    [TestMethod]
    public void EstimateSkillDamage_UsesEffectiveFractionalStatsAndMitigation()
    {
        var monster = CreateMonster();
        monster.AttackPower = 10.5M;
        var skill = Martial(150);
        var player = CreatePlayer(defense: 2);

        // 10.5 * 1.5 - 2 = 13.75, rounded once at the end.
        Assert.AreEqual(14M, _selector.EstimateSkillDamage(skill, monster, player));
        Assert.AreEqual(skill.Cooldown, skill.ElapsedTime);
    }

    [TestMethod]
    public void EstimateSkillDamage_TargetBlindedAndCasterCorrupted_AreBothApplied()
    {
        var monster = CreateMonster();
        var skill = Martial(100);
        var player = CreatePlayer(defense: 20);
        RegisterElementalStatus(monster, ElementalStatusEffectType.Corrupted, 10);
        RegisterElementalStatus(player, ElementalStatusEffectType.Blinded, 5);

        Assert.AreEqual(75M, _selector.EstimateSkillDamage(skill, monster, player));
    }

    [TestMethod]
    public void GetHighestDamageSkill_OnlyRoundedDamageImprovement_ConsumesNoCooldown()
    {
        var monster = CreateMonster();
        monster.AttackPower = 10.4M;
        var skill = Martial(101);
        monster.Skills.Add(skill);
        var player = CreatePlayer();

        Assert.AreEqual(10M, _selector.EstimateBasicAttackDamage(monster, player));
        Assert.AreEqual(11M, _selector.EstimateSkillDamage(skill, monster, player));
        Assert.AreSame(skill, _selector.GetHighestDamageSkill(monster, player));
        Assert.IsNull(_selector.GetHighestDamageSkill(monster, player, 1.01M));
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void GetHealingSkill_FractionalRequestedPower_RanksByActualRoundedHealing()
    {
        var small = Support(10, StatType.Health);
        var large = Support(11, StatType.Health);
        var monster = CreateMonster(DamageType.Martial, 10, small, large);

        Assert.AreSame(small, _selector.GetHealingSkill(monster, 10.4M));
        Assert.AreSame(large, _selector.GetHealingSkill(monster, 10.6M));
    }

    [TestMethod]
    public void GetAllyBuffSkill_FractionalPower_IsIncludedInEstimatedBenefit()
    {
        var skill = Support(25, StatType.Defense, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();
        ally.DefensePower = 3M;

        var selection = _selector.GetAllyBuffSkill(CreateContext(caster, ally));

        Assert.IsNotNull(selection);
        Assert.AreEqual(2.25M, selection.EstimatedBenefit);
        Assert.AreSame(ally, selection.Targets.Single());
    }

    [TestMethod]
    public void GetAllyHealingSkill_NullAllyEntry_IsIgnored()
    {
        var skill = Support(25, StatType.Health, TargetType.SingleAlly);
        var caster = CreateMonster(DamageType.Martial, 10, skill);
        var ally = CreateMonster();

        var selection = _selector.GetAllyHealingSkill(CreateContext(caster, null!, ally));

        Assert.IsNotNull(selection);
        Assert.AreSame(ally, selection.Targets.Single());
        Assert.AreEqual(25M, selection.EstimatedBenefit);
    }

    [TestMethod]
    public void GetBestAllySupportSkill_InvalidThreshold_ThrowsEvenForSpecificBuff()
    {
        var context = CreateContext(CreateMonster(), CreateMonster());

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _selector.GetBestAllySupportSkill(context, StatType.Defense, -0.1M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _selector.GetBestAllySupportSkill(context, StatType.Defense, 1.1M));
    }

    [TestMethod]
    public void DamageEstimation_NullArguments_ThrowsArgumentNullException()
    {
        var monster = CreateMonster();
        var player = CreatePlayer();
        var skill = Martial(100);

        Assert.ThrowsException<ArgumentNullException>(() => _selector.EstimateSkillDamage(null!, monster, player));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.EstimateSkillDamage(skill, null!, player));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.EstimateSkillDamage(skill, monster, null!));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.EstimateBasicAttackDamage(null!, player));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.EstimateBasicAttackDamage(monster, null!));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.GetStrongestBossSkill(monster, null!));
        Assert.ThrowsException<ArgumentNullException>(() => _selector.GetUltimateSkill(monster, null!));
    }

    [TestMethod]
    public void EstimateBasicAttackDamage_NegativeMultiplier_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _selector.EstimateBasicAttackDamage(CreateMonster(), CreatePlayer(), -0.01M));
    }
}