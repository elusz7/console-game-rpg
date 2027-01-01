using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class TargetableActiveEffectManagerTests
{
    private static ITargetable CreateCombatant(string type)
    {
        if (type == nameof(Player))
        {
            return new Player
            {
                Name = "Test player",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = 40,
                Archetype = new Archetype(10)
                {
                    Name = "Test archetype",
                    Description = "Test combatant archetype",
                    ResourceName = "Energy",
                    HealthBase = 10,
                    ArchetypeType = ArchetypeType.Martial,
                    AttackBonus = 15M,
                    DefenseBonus = 10M,
                    ResistanceBonus = 5M,
                    Speed = 5M,
                    AttackMultiplier = 1M,
                    DefenseMultiplier = 1M,
                    ResistanceMultiplier = 1M,
                    SpeedMultiplier = 1M
                },
                Inventory = new Inventory { Gold = 100M, Capacity = 20M }
            };
        }

        var monster = type switch
        {
            nameof(Monster) => new Monster(),
            nameof(EliteMonster) => new EliteMonster(),
            nameof(BossMonster) => new BossMonster(),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        monster.Name = type;
        monster.Description = "Test monster";
        monster.MonsterType = type;
        monster.Level = 1;
        monster.MaxHealth = 100;
        monster.CurrentHealth = 40;
        monster.AttackPower = 15M;
        monster.DefensePower = 10M;
        monster.Resistance = 5M;
        monster.AggressionLevel = 5M;
        monster.DamageType = DamageType.Martial;
        monster.ThreatLevel = type switch
        {
            nameof(EliteMonster) => ThreatLevel.Elite,
            nameof(BossMonster) => ThreatLevel.Boss,
            _ => ThreatLevel.Low
        };

        return monster;
    }

    private static ActiveEffect CreateStatus(ElementalStatusEffectType status, decimal power, int duration, ITargetable? caster = null)
        => new(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, duration, sourceCaster: caster);

    private static ActiveEffect CreateDoT(ElementType element, decimal power, int duration, ITargetable? caster = null)
        => new(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(element), power, duration, sourceCaster: caster);

    private static SupportSkill CreateDefenseBoostSkill()
        => new()
        {
            Name = "Defense boost",
            Power = 10,
            SkillCategory = SkillCategory.Support,
            StatAffected = StatType.Defense,
            SupportEffect = SupportEffectType.Boost
        };

    private static ActiveEffect CreateSupportEffect(SupportSkill skill, decimal power, int duration, ITargetable? caster = null)
        => new(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, duration, sourceCaster: caster, sourceSkill: skill);

    [TestMethod]
    public void NewCombatants_InitializeActiveEffectManager()
    {
        ITargetable[] combatants = [new Player(), new Monster(), new BossMonster(), new EliteMonster()];

        foreach (var combatant in combatants)
        {
            Assert.IsNotNull(combatant.ActiveEffectManager);
            Assert.AreEqual(0, combatant.ActiveEffectManager.ActiveEffects.Count);
        }
    }

    [TestMethod]
    public void DifferentCombatants_DoNotShareActiveEffectManager()
    {
        ITargetable[] combatants = [new Player(), new Player(), new Monster(), new Monster(), new BossMonster(), new BossMonster(), new EliteMonster(), new EliteMonster()];

        for (var i = 0; i < combatants.Length; i++)
        {
            for (var j = i + 1; j < combatants.Length; j++)
                Assert.AreNotSame(combatants[i].ActiveEffectManager, combatants[j].ActiveEffectManager);
        }
    }

    [TestMethod]
    public void ActiveEffectManager_IsNotMappedByEntityFramework()
    {
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        using var context = new GameContext(options);

        foreach (var type in new[] { typeof(Player), typeof(Monster), typeof(EliteMonster), typeof(BossMonster) })
        {
            var entityType = context.Model.FindEntityType(type);
            Assert.IsNotNull(entityType);
            Assert.IsNull(entityType.FindProperty(nameof(ITargetable.ActiveEffectManager)));
            Assert.IsNull(entityType.FindNavigation(nameof(ITargetable.ActiveEffectManager)));
            Assert.IsNull(entityType.FindSkipNavigation(nameof(ITargetable.ActiveEffectManager)));
        }

        Assert.IsNull(context.Model.FindEntityType(typeof(ActiveEffectManager)));
        Assert.IsNull(context.Model.FindEntityType(typeof(ActiveEffect)));
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void ActiveEffectManager_RepeatedAccessReturnsSameInstance(string type)
    {
        var target = CreateCombatant(type);
        var manager = target.ActiveEffectManager;
        var frozen = CreateStatus(ElementalStatusEffectType.Frozen, 3.75M, 2);
        manager.Register(frozen);

        Assert.AreSame(manager, target.ActiveEffectManager);
        Assert.AreSame(frozen, target.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreEqual(3.75M, target.ActiveEffectManager.GetHealingReduction());
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void ActiveEffects_SameIdentityOnDifferentCombatants_RemainIndependent(string type)
    {
        var first = CreateCombatant(type);
        var second = CreateCombatant(type);

        var firstEffect = CreateStatus(ElementalStatusEffectType.Frozen, 2.75M, 2);
        var secondEffect = CreateStatus(ElementalStatusEffectType.Frozen, 4.25M, 3);
        first.ActiveEffectManager.Register(firstEffect);
        second.ActiveEffectManager.Register(secondEffect);

        // Effect IDs are local to each manager, not global combatant IDs.
        Assert.AreEqual(1L, firstEffect.EffectId);
        Assert.AreEqual(1L, secondEffect.EffectId);
        Assert.AreEqual(2.75M, first.ActiveEffectManager.GetHealingReduction());
        Assert.AreEqual(4.25M, second.ActiveEffectManager.GetHealingReduction());

        first.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Frozen, 5.5M, 4));
        first.ActiveEffectManager.TickTurnBased();

        Assert.AreEqual(5.5M, first.ActiveEffectManager.GetHealingReduction());
        Assert.AreEqual(3, firstEffect.RemainingDuration);
        Assert.AreEqual(4.25M, second.ActiveEffectManager.GetHealingReduction());
        Assert.AreEqual(3, secondEffect.RemainingDuration);

        first.ActiveEffectManager.ClearAll();

        Assert.AreEqual(0, first.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreSame(secondEffect, second.ActiveEffectManager.ActiveEffects.Single());
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void GetStat_StatusAndSupportEffectsApplyOnlyToOwnerAndExpireOnTheirOwnClock(string type)
    {
        var target = CreateCombatant(type);
        var unaffected = CreateCombatant(type);
        var skill = CreateDefenseBoostSkill();
        var charred = CreateStatus(ElementalStatusEffectType.Charred, 2.75M, 1);
        var support = CreateSupportEffect(skill, 1.25M, 1);
        target.ActiveEffectManager.Register(charred);
        target.ActiveEffectManager.Register(support);

        Assert.AreEqual(10M, target.GetBaseStat(StatType.Defense));
        Assert.AreEqual(8.5M, target.GetStat(StatType.Defense));
        Assert.AreEqual(10M, unaffected.GetStat(StatType.Defense));

        target.ActiveEffectManager.TickRoundBased(target.ActiveEffectManager.CaptureRoundBasedEffects());

        Assert.AreEqual(7.25M, target.GetStat(StatType.Defense));
        Assert.AreEqual(1, charred.RemainingDuration);
        Assert.AreEqual(0, support.RemainingDuration);

        target.ActiveEffectManager.TickTurnBased();

        Assert.AreEqual(10M, target.GetStat(StatType.Defense));
        Assert.AreEqual(10M, unaffected.GetStat(StatType.Defense));
        Assert.AreEqual(0, target.ActiveEffectManager.ActiveEffects.Count);
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void Heal_FractionalFrozenReductionOnlyAffectsOwnerAndStopsAfterExpiration(string type)
    {
        var target = CreateCombatant(type);
        var unaffected = CreateCombatant(type);
        target.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Frozen, 3.75M, 1));

        target.Heal(10.25M);
        unaffected.Heal(10.25M);

        // 10.25 - 3.75 = 6.5, rounded away from zero to 7.
        Assert.AreEqual(47M, target.GetStat(StatType.Health));
        Assert.AreEqual(50M, unaffected.GetStat(StatType.Health));
        Assert.AreEqual(3.75M, target.ActiveEffectManager.GetHealingReduction());

        target.ActiveEffectManager.TickTurnBased();
        target.Heal(10.25M);

        Assert.AreEqual(57M, target.GetStat(StatType.Health));
        Assert.AreEqual(50M, unaffected.GetStat(StatType.Health));
        Assert.AreEqual(0M, target.ActiveEffectManager.GetHealingReduction());
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void ProcessDoTTicks_RealCombatantOnlyDamagesOwnerAndPreservesFractionalAccounting(string type)
    {
        var target = CreateCombatant(type);
        var other = CreateCombatant(type);
        var caster = CreateCombatant(nameof(Player));
        var effect = CreateDoT(ElementType.Fire, 4.75M, 2, caster);
        var otherEffect = CreateDoT(ElementType.Fire, 6.25M, 2, caster);
        target.ActiveEffectManager.Register(effect);
        other.ActiveEffectManager.Register(otherEffect);

        var result = target.ActiveEffectManager.ProcessDoTTicks(target);

        Assert.AreEqual(1, result.TickCount);
        Assert.AreEqual(4.75M, result.TotalInitialDamage);
        Assert.AreEqual(4.75M, result.TotalMitigatedDamage);
        Assert.AreEqual(5L, result.TotalFinalDamage);
        Assert.AreEqual(0.25M, result.TotalRoundingAdjustment);
        Assert.AreEqual(5L, result.TotalActualHealthRemoved);
        Assert.IsTrue(result.HasCompleteHealthAccounting);
        Assert.AreSame(caster, result.EffectResults[0].SourceCaster);
        Assert.AreEqual<long?>(effect.EffectId, result.EffectResults[0].EffectId);
        Assert.AreEqual(35M, target.GetStat(StatType.Health));
        Assert.AreEqual(40M, other.GetStat(StatType.Health));
        Assert.AreEqual(1, effect.RemainingDuration);
        Assert.AreEqual(2, otherEffect.RemainingDuration);
        Assert.AreEqual(40M, caster.GetStat(StatType.Health));
    }

    [TestMethod]
    public void ClearSupportSkillEffectsBySourceCaster_IsLocalToTargetManager()
    {
        var caster = CreateCombatant(nameof(Player));
        var monster = CreateCombatant(nameof(Monster));
        var elite = CreateCombatant(nameof(EliteMonster));
        var skill = CreateDefenseBoostSkill();
        var monsterSupport = CreateSupportEffect(skill, 2.75M, 3, caster);
        var eliteSupport = CreateSupportEffect(skill, 4.25M, 3, caster);
        var status = CreateStatus(ElementalStatusEffectType.Frozen, 1.5M, 2, caster);

        monster.ActiveEffectManager.Register(monsterSupport);
        monster.ActiveEffectManager.Register(status);
        elite.ActiveEffectManager.Register(eliteSupport);

        var removed = monster.ActiveEffectManager.ClearSupportSkillEffectsBySourceCaster(caster);

        Assert.AreEqual(1, removed.Count);
        Assert.AreSame(monsterSupport, removed.RemovedEffect);
        Assert.AreSame(status, monster.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreSame(eliteSupport, elite.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreEqual(14.25M, elite.GetStat(StatType.Defense));
        Assert.AreEqual(10M, monster.GetStat(StatType.Defense));
    }

    [TestMethod]
    public void PlayerLevelUp_ClearsOnlyPlayersEffectsWithoutReplacingManager()
    {
        var player = (Player)CreateCombatant(nameof(Player));
        var monster = CreateCombatant(nameof(Monster));
        var manager = player.ActiveEffectManager;
        var skill = CreateDefenseBoostSkill();
        manager.Register(CreateStatus(ElementalStatusEffectType.Frozen, 3.75M, 2));
        manager.Register(CreateDoT(ElementType.Fire, 2.25M, 2));
        manager.Register(CreateSupportEffect(skill, 4.5M, 2));
        var monsterEffect = CreateStatus(ElementalStatusEffectType.Frozen, 5.25M, 3, player);
        monster.ActiveEffectManager.Register(monsterEffect);

        player.LevelUp();

        Assert.AreEqual(2, player.Level);
        Assert.AreSame(manager, player.ActiveEffectManager);
        Assert.AreEqual(0, manager.ActiveEffects.Count);
        Assert.AreEqual(0M, manager.GetHealingReduction());
        Assert.AreSame(monsterEffect, monster.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreEqual(3, monsterEffect.RemainingDuration);
    }

    [TestMethod]
    public void BossPhaseTransition_PreservesManagerAndProcessesRemainingDoTs()
    {
        var boss = (BossMonster)CreateCombatant(nameof(BossMonster));
        boss.CurrentHealth = 3;
        var manager = boss.ActiveEffectManager;
        var fire = CreateDoT(ElementType.Fire, 5.25M, 2);
        var ice = CreateDoT(ElementType.Ice, 2.75M, 2);
        var status = CreateStatus(ElementalStatusEffectType.Frozen, 4.5M, 3);
        manager.Register(fire);
        manager.Register(ice);
        manager.Register(status);

        var result = manager.ProcessDoTTicks(boss);

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreSame(manager, boss.ActiveEffectManager);
        Assert.AreEqual(2, result.TickCount);
        Assert.IsTrue(result.EffectResults[0].BossPhaseTransitioned);
        Assert.IsFalse(result.TargetDied);
        Assert.IsNull(result.LethalTick);
        Assert.AreEqual(1, fire.RemainingDuration);
        Assert.AreEqual(1, ice.RemainingDuration);
        Assert.AreEqual(3, status.RemainingDuration);
        Assert.AreEqual(3, manager.ActiveEffects.Count);
        Assert.AreEqual(4.5M, manager.GetHealingReduction());
        Assert.IsTrue(boss.CurrentHealth > 0);
    }

    [DataTestMethod]
    [DataRow(nameof(Player))]
    [DataRow(nameof(Monster))]
    [DataRow(nameof(EliteMonster))]
    [DataRow(nameof(BossMonster))]
    public void ActiveEffectManager_AfterDatabaseReload_StartsEmptyAndIndependent(string type)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<GameContext>().UseSqlite(connection).Options;
        var original = CreateCombatant(type);
        var effect = CreateStatus(ElementalStatusEffectType.Frozen, 4.75M, 3);
        original.ActiveEffectManager.Register(effect);

        int id;
        using (var context = new GameContext(options))
        {
            context.Database.EnsureCreated();
            context.Add((object)original);
            context.SaveChanges();
            id = original is Player player ? player.Id : ((Monster)original).Id;
        }

        using var reloadContext = new GameContext(options);
        ITargetable reloaded = original is Player
            ? reloadContext.Players.Single(p => p.Id == id)
            : reloadContext.Monsters.Single(m => m.Id == id);

        Assert.AreEqual(original.GetType(), reloaded.GetType());
        Assert.AreNotSame(original, reloaded);
        Assert.AreNotSame(original.ActiveEffectManager, reloaded.ActiveEffectManager);
        Assert.AreEqual(0, reloaded.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0M, reloaded.ActiveEffectManager.GetHealingReduction());
        Assert.AreSame(effect, original.ActiveEffectManager.ActiveEffects.Single());

        var newEffect = CreateStatus(ElementalStatusEffectType.Frozen, 2.75M, 2);
        reloaded.ActiveEffectManager.Register(newEffect);

        Assert.AreEqual(1L, newEffect.EffectId);
        Assert.AreEqual(2.75M, reloaded.ActiveEffectManager.GetHealingReduction());
        Assert.AreEqual(4.75M, original.ActiveEffectManager.GetHealingReduction());
    }
}