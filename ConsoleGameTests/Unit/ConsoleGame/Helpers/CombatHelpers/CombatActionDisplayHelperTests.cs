using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatActionDisplayHelperTests
{
    private Mock<IOutputManager> _output = null!;
    private CombatActionDisplayHelper _helper = null!;
    private Player _player = null!;
    private List<Monster> _monsters = null!;
    private List<(string Message, ConsoleColor Color)> _messages = null!;

    private const string Heading = "\n=== Combat Results ===";

    [TestInitialize]
    public void Setup()
    {
        _output = new Mock<IOutputManager>(MockBehavior.Strict);
        _messages = [];
        _monsters = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, color) => _messages.Add((message, color)));

        _helper = new CombatActionDisplayHelper(_output.Object);

        _player = new Player
        {
            Id = 1,
            Name = "Combat Test Hero",
            Level = 5,
            MaxHealth = 100,
            CurrentHealth = 80
        };
    }

    #region Constructor and Argument Validation

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatActionDisplayHelper(null!));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void DisplayActionItems_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.DisplayActionItems(null!, _monsters));

        Assert.AreEqual("player", exception.ParamName);
        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayActionItems_NullMonsters_ThrowsArgumentNullException()
    {
        _player.AddActionItem("Player action.");

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.DisplayActionItems(_player, null!));

        Assert.AreEqual("monsters", exception.ParamName);
        Assert.AreEqual(0, _messages.Count);
        Assert.AreEqual(1, _player.ActionItems.Count);

        _output.VerifyNoOtherCalls();
    }

    #endregion

    #region Empty Action Collections

    [TestMethod]
    public void DisplayActionItems_NoParticipantsHaveActions_ProducesNoOutput()
    {
        AddMonster();
        AddMonster("Second Monster");

        Display();

        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayActionItems_EmptyMonsterCollectionAndNoPlayerActions_ProducesNoOutput()
    {
        Display();

        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayActionItems_EmptyMonsterCollection_DisplaysPlayerActions()
    {
        _player.AddActionItem("You attack with Iron Sword!");
        _player.AddActionItem("You recover 10 health!");

        Display();

        AssertMessages(
            Heading,
            "You attack with Iron Sword!",
            "You recover 10 health!");

        Assert.AreEqual(0, _player.ActionItems.Count);
    }

    [TestMethod]
    public void DisplayActionItems_NoPlayerActions_DisplaysMonsterActions()
    {
        var monster = AddMonster();

        monster.AddActionItem("Test Monster attacks!");

        Display();

        AssertMessages(
            Heading,
            "Test Monster attacks!");

        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    #endregion

    #region Presentation

    [TestMethod]
    public void DisplayActionItems_PendingActions_DisplaysStandardHeading()
    {
        _player.AddActionItem("Player action.");

        Display();

        Assert.AreEqual(Heading, _messages.First().Message);
        Assert.AreEqual(ConsoleColor.Cyan, _messages.First().Color);

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void DisplayActionItems_MultipleActions_DisplaysHeadingOnlyOnce()
    {
        var monster = AddMonster();

        _player.AddActionItem("First player action.");
        monster.AddActionItem("First monster action.");
        _player.AddActionItem("Second player action.");
        monster.AddActionItem("Second monster action.");

        Display();

        Assert.AreEqual(1, _messages.Count(m => m.Message == Heading));
        Assert.AreEqual(5, _messages.Count);

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void DisplayActionItems_UsesCyanForActionMessages()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        Display();

        Assert.IsTrue(_messages.All(m => m.Color == ConsoleColor.Cyan));

        _output.Verify(o => o.WriteLine("Player action.", ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine("Monster action.", ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void DisplayActionItems_PreservesMultilineMessages()
    {
        const string message =
            "Your weapon is charged with primordial energy!\n" +
            "It deals an extra 5 points of Fire damage!";

        _player.AddActionItem(message);

        Display();

        AssertMessages(Heading, message);

        _output.Verify(o => o.WriteLine(message, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void DisplayActionItems_PreservesOriginalMessageText()
    {
        var monster = AddMonster();

        const string playerMessage = "You've taken 8 damage! [72 / 100]";
        const string monsterMessage = "Test Monster is now dead.";

        _player.AddActionItem(playerMessage);
        monster.AddActionItem(monsterMessage);

        Display();

        AssertMessages(
            Heading,
            playerMessage,
            monsterMessage);
    }

    [TestMethod]
    public void DisplayActionItems_IdenticalMessages_DisplaysEveryOccurrence()
    {
        var monster = AddMonster();

        const string message = "An attack was dodged!";

        _player.AddActionItem(message);
        monster.AddActionItem(message);
        _player.AddActionItem(message);

        Display();

        AssertMessages(
            Heading,
            message,
            message,
            message);

        _output.Verify(o => o.WriteLine(message, ConsoleColor.Cyan), Times.Exactly(3));
    }

    #endregion

    #region Chronological Ordering

    [TestMethod]
    public void DisplayActionItems_PlayerActions_DisplaysInOriginalSequence()
    {
        _player.AddActionItem("First action.");
        _player.AddActionItem("Second action.");
        _player.AddActionItem("Third action.");

        Display();

        AssertMessages(
            Heading,
            "First action.",
            "Second action.",
            "Third action.");
    }

    [TestMethod]
    public void DisplayActionItems_MonsterActions_DisplaysInOriginalSequence()
    {
        var monster = AddMonster();

        monster.AddActionItem("First monster action.");
        monster.AddActionItem("Second monster action.");
        monster.AddActionItem("Third monster action.");

        Display();

        AssertMessages(
            Heading,
            "First monster action.",
            "Second monster action.",
            "Third monster action.");
    }

    [TestMethod]
    public void DisplayActionItems_InterleavedPlayerAndMonsterActions_PreservesGlobalSequence()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player attacks.");
        monster.AddActionItem("Monster takes damage.");
        monster.AddActionItem("Monster attacks.");
        _player.AddActionItem("Player takes damage.");
        _player.AddActionItem("Player heals.");

        Display();

        AssertMessages(
            Heading,
            "Player attacks.",
            "Monster takes damage.",
            "Monster attacks.",
            "Player takes damage.",
            "Player heals.");
    }

    [TestMethod]
    public void DisplayActionItems_MonsterActsBeforePlayer_DisplaysMonsterActionFirst()
    {
        var monster = AddMonster();

        monster.AddActionItem("Monster attacks first.");
        _player.AddActionItem("Player takes damage.");
        _player.AddActionItem("Player counterattacks.");

        Display();

        AssertMessages(
            Heading,
            "Monster attacks first.",
            "Player takes damage.",
            "Player counterattacks.");
    }

    [TestMethod]
    public void DisplayActionItems_MultipleMonsters_PreservesGlobalSequence()
    {
        var firstMonster = AddMonster("First Monster");
        var secondMonster = AddMonster("Second Monster");

        secondMonster.AddActionItem("Second Monster attacks.");
        _player.AddActionItem("Player takes damage.");
        firstMonster.AddActionItem("First Monster attacks.");
        _player.AddActionItem("Player dodges.");
        _player.AddActionItem("Player attacks.");
        secondMonster.AddActionItem("Second Monster takes damage.");

        Display();

        AssertMessages(
            Heading,
            "Second Monster attacks.",
            "Player takes damage.",
            "First Monster attacks.",
            "Player dodges.",
            "Player attacks.",
            "Second Monster takes damage.");
    }

    [TestMethod]
    public void DisplayActionItems_MonsterCollectionOrderChanges_DoesNotChangeActionOrder()
    {
        var firstMonster = AddMonster("First Monster");
        var secondMonster = AddMonster("Second Monster");

        firstMonster.AddActionItem("First Monster attacks.");
        secondMonster.AddActionItem("Second Monster attacks.");
        _player.AddActionItem("Player counterattacks.");

        _monsters.Reverse();

        Display();

        AssertMessages(
            Heading,
            "First Monster attacks.",
            "Second Monster attacks.",
            "Player counterattacks.");
    }

    #endregion

    #region Combat Result Feedback

    [TestMethod]
    public void DisplayActionItems_DamageMessages_PreservesDamageAndHealthInformation()
    {
        var monster = AddMonster();

        var attack = CombatActionMessages.PlayerAttack("Iron Sword");
        var monsterDamage = CombatActionMessages.MonsterTakesDamage(monster.Name, 18);
        var playerDamage = CombatActionMessages.PlayerTakesDamage(8, 72, 100);

        _player.AddActionItem(attack);
        monster.AddActionItem(monsterDamage);
        _player.AddActionItem(playerDamage);

        Display();

        AssertMessages(
            Heading,
            attack,
            monsterDamage,
            playerDamage);

        StringAssert.Contains(monsterDamage, monster.Name);
        StringAssert.Contains(monsterDamage, "18");
        StringAssert.Contains(playerDamage, "8");
        StringAssert.Contains(playerDamage, "72 / 100");
    }

    [TestMethod]
    public void DisplayActionItems_HealingMessages_PreservesHealingInformation()
    {
        var monster = AddMonster();

        var playerHealing = CombatActionMessages.PlayerHeals(15, 95, 100);
        var monsterHealing = CombatActionMessages.MonsterHeals(monster.Name, 10);

        _player.AddActionItem(playerHealing);
        monster.AddActionItem(monsterHealing);

        Display();

        AssertMessages(
            Heading,
            playerHealing,
            monsterHealing);

        StringAssert.Contains(playerHealing, "15");
        StringAssert.Contains(playerHealing, "95 / 100");
        StringAssert.Contains(monsterHealing, "10");
        StringAssert.Contains(monsterHealing, monster.Name);
    }

    [TestMethod]
    public void DisplayActionItems_ElementalDamage_PreservesElementAndDamage()
    {
        var monster = AddMonster();

        var elementalAttack = CombatActionMessages.PlayerWeaponElementalAttack(5, ElementType.Fire);

        var elementalDamage = CombatActionMessages.MonsterTakesElementalDamage(
            monster.Name, 5, ElementType.Fire);

        _player.AddActionItem(elementalAttack);
        monster.AddActionItem(elementalDamage);

        Display();

        AssertMessages(
            Heading,
            elementalAttack,
            elementalDamage);

        StringAssert.Contains(elementalAttack, "Fire");
        StringAssert.Contains(elementalDamage, "Fire");
        StringAssert.Contains(elementalDamage, "5");
    }

    [TestMethod]
    public void DisplayActionItems_DamageOverTime_PreservesEffectAndHealthInformation()
    {
        var message = CombatActionMessages.PlayerTakesElementalDoTDamage(
            ElementType.Fire, 10, 70, 100);

        _player.AddActionItem(message);

        Display();

        AssertMessages(Heading, message);

        StringAssert.Contains(message, "10");
        StringAssert.Contains(message, "70 / 100");
    }

    [TestMethod]
    public void DisplayActionItems_StatusEffectMessages_PreservesEffectInformation()
    {
        const string applied = "The monster is afflicted with a status effect!";
        const string strengthened = "The monster's status effect grows stronger!";

        _player.AddActionItem(applied);
        _player.AddActionItem(strengthened);

        Display();

        AssertMessages(
            Heading,
            applied,
            strengthened);
    }

    [TestMethod]
    public void DisplayActionItems_BossPhaseTransition_PreservesPhaseInformation()
    {
        var monster = AddMonster("Test Boss");

        var message = CombatActionMessages.BossPhaseChanged(monster.Name, 2);

        monster.AddActionItem(message);

        Display();

        AssertMessages(Heading, message);

        StringAssert.Contains(message, monster.Name);
        StringAssert.Contains(message, "phase 2");
    }

    [TestMethod]
    public void DisplayActionItems_DefeatedMonster_DisplaysPendingDeathMessage()
    {
        var monster = AddMonster();

        monster.CurrentHealth = 0;

        var deathMessage = CombatActionMessages.MonsterDies(monster.Name);

        monster.AddActionItem(deathMessage);

        Display();

        AssertMessages(Heading, deathMessage);

        Assert.AreEqual(0, monster.ActionItems.Count);
        Assert.AreEqual(0, monster.CurrentHealth);
    }

    [TestMethod]
    public void DisplayActionItems_DefeatedPlayer_DisplaysPendingDamageMessage()
    {
        _player.CurrentHealth = 0;

        var damageMessage = CombatActionMessages.PlayerTakesDamage(80, 0, 100);

        _player.AddActionItem(damageMessage);

        Display();

        AssertMessages(Heading, damageMessage);

        Assert.AreEqual(0, _player.CurrentHealth);
        Assert.AreEqual(0, _player.ActionItems.Count);
    }

    #endregion

    #region Action Collection Cleanup

    [TestMethod]
    public void DisplayActionItems_Success_ClearsPlayerActions()
    {
        _player.AddActionItem("First player action.");
        _player.AddActionItem("Second player action.");

        Display();

        Assert.AreEqual(0, _player.ActionItems.Count);
    }

    [TestMethod]
    public void DisplayActionItems_Success_ClearsMonsterActions()
    {
        var firstMonster = AddMonster("First Monster");
        var secondMonster = AddMonster("Second Monster");

        firstMonster.AddActionItem("First monster action.");
        secondMonster.AddActionItem("Second monster action.");

        Display();

        Assert.AreEqual(0, firstMonster.ActionItems.Count);
        Assert.AreEqual(0, secondMonster.ActionItems.Count);
    }

    [TestMethod]
    public void DisplayActionItems_ActionsRemainAvailableUntilAllMessagesAreWritten()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        var outputCalls = 0;

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, color) =>
            {
                outputCalls++;

                Assert.AreEqual(1, _player.ActionItems.Count);
                Assert.AreEqual(1, monster.ActionItems.Count);

                _messages.Add((message, color));
            });

        Display();

        Assert.AreEqual(3, outputCalls);

        Assert.AreEqual(0, _player.ActionItems.Count);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void DisplayActionItems_RepeatedCallWithoutNewActions_DoesNotRepeatMessages()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        Display();
        Display();

        AssertMessages(
            Heading,
            "Player action.",
            "Monster action.");

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void DisplayActionItems_NewActionsAfterPreviousDisplay_OnlyDisplaysNewActions()
    {
        var monster = AddMonster();

        _player.AddActionItem("Previous player action.");
        monster.AddActionItem("Previous monster action.");

        Display();

        _messages.Clear();

        monster.AddActionItem("New monster action.");
        _player.AddActionItem("New player action.");

        Display();

        AssertMessages(
            Heading,
            "New monster action.",
            "New player action.");

        Assert.AreEqual(0, _player.ActionItems.Count);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    #endregion

    #region Combat State Integrity

    [TestMethod]
    public void DisplayActionItems_DoesNotModifyCombatantHealthOrStats()
    {
        var monster = AddMonster();

        monster.MaxHealth = 75;
        monster.CurrentHealth = 25;
        monster.AttackPower = 20m;
        monster.DefensePower = 10m;
        monster.Resistance = 5m;

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        Display();

        Assert.AreEqual(80, _player.CurrentHealth);
        Assert.AreEqual(100, _player.MaxHealth);
        Assert.AreEqual(5, _player.Level);

        Assert.AreEqual(25, monster.CurrentHealth);
        Assert.AreEqual(75, monster.MaxHealth);
        Assert.AreEqual(20m, monster.AttackPower);
        Assert.AreEqual(10m, monster.DefensePower);
        Assert.AreEqual(5m, monster.Resistance);
    }

    [TestMethod]
    public void DisplayActionItems_DoesNotModifyMonsterCollection()
    {
        var firstMonster = AddMonster("First Monster");
        var secondMonster = AddMonster("Second Monster");

        secondMonster.CurrentHealth = 0;

        firstMonster.AddActionItem("First Monster attacks.");
        secondMonster.AddActionItem("Second Monster is now dead.");

        var originalMonsters = _monsters.ToArray();

        Display();

        CollectionAssert.AreEqual(originalMonsters, _monsters.ToArray());

        Assert.AreSame(firstMonster, _monsters[0]);
        Assert.AreSame(secondMonster, _monsters[1]);
    }

    #endregion

    #region Exception Safety

    [TestMethod]
    public void DisplayActionItems_HeadingOutputThrows_PreservesPendingActions()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        var originalPlayerActions = _player.ActionItems.ToArray();
        var originalMonsterActions = monster.ActionItems.ToArray();

        var error = new InvalidOperationException("Unable to display combat heading.");

        _output.Setup(o => o.WriteLine(Heading, ConsoleColor.Cyan))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Display));

        CollectionAssert.AreEqual(
            originalPlayerActions, _player.ActionItems.ToArray());

        CollectionAssert.AreEqual(
            originalMonsterActions, monster.ActionItems.ToArray());

        Assert.AreEqual(0, _messages.Count);
    }

    [TestMethod]
    public void DisplayActionItems_ActionOutputThrows_PreservesAllPendingActions()
    {
        var firstMonster = AddMonster("First Monster");
        var secondMonster = AddMonster("Second Monster");

        _player.AddActionItem("Player attacks.");
        firstMonster.AddActionItem("First Monster takes damage.");
        secondMonster.AddActionItem("Second Monster attacks.");

        var error = new InvalidOperationException("Unable to display monster action.");

        _output.Setup(o => o.WriteLine("First Monster takes damage.", ConsoleColor.Cyan))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Display));

        Assert.AreEqual(1, _player.ActionItems.Count);
        Assert.AreEqual(1, firstMonster.ActionItems.Count);
        Assert.AreEqual(1, secondMonster.ActionItems.Count);

        AssertMessages(
            Heading,
            "Player attacks.");

        _output.Verify(o => o.WriteLine("Second Monster attacks.", ConsoleColor.Cyan), Times.Never());
    }

    [TestMethod]
    public void DisplayActionItems_OutputFailureThenRetry_DisplaysAllPreservedActions()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player attacks.");
        monster.AddActionItem("Monster takes damage.");

        var error = new InvalidOperationException("Temporary output failure.");

        _output.Setup(o => o.WriteLine("Monster takes damage.", ConsoleColor.Cyan))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Display));

        Assert.AreEqual(1, _player.ActionItems.Count);
        Assert.AreEqual(1, monster.ActionItems.Count);

        _output.Setup(o => o.WriteLine("Monster takes damage.", ConsoleColor.Cyan))
            .Callback<string, ConsoleColor>((message, color) => _messages.Add((message, color)));

        _messages.Clear();

        Display();

        AssertMessages(
            Heading,
            "Player attacks.",
            "Monster takes damage.");

        Assert.AreEqual(0, _player.ActionItems.Count);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    #endregion

    #region Test Helpers

    private Monster AddMonster(string name = "Test Monster")
    {
        var monster = new Monster
        {
            Id = _monsters.Count + 100,
            Name = name,
            Level = 5,
            MaxHealth = 50,
            CurrentHealth = 50,
            AttackPower = 10m,
            DefensePower = 5m,
            Resistance = 3m,
            DamageType = DamageType.Martial
        };

        _monsters.Add(monster);

        return monster;
    }

    private void Display() =>
        _helper.DisplayActionItems(_player, _monsters);

    private void AssertMessages(params string[] expected)
    {
        CollectionAssert.AreEqual(
            expected,
            _messages.Select(m => m.Message).ToArray());
    }

    #endregion

    [TestMethod]
    public void DisplayActionItems_HeadingSuppressed_DisplaysOnlyActionMessages()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player action.");
        monster.AddActionItem("Monster action.");

        var displayed = _helper.DisplayActionItems(_player, _monsters, includeHeading: false);

        Assert.IsTrue(displayed);

        AssertMessages(
            "Player action.",
            "Monster action.");

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Never());

        Assert.AreEqual(0, _player.ActionItems.Count);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void DisplayActionItems_NoPendingActions_ReturnsFalse()
    {
        var displayed = _helper.DisplayActionItems(_player, _monsters);

        Assert.IsFalse(displayed);
        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayActionItems_PendingActions_ReturnsTrue()
    {
        _player.AddActionItem("Player action.");

        var displayed = _helper.DisplayActionItems(_player, _monsters);

        Assert.IsTrue(displayed);
        AssertMessages(Heading, "Player action.");
    }

    [TestMethod]
    public void DisplayActionItems_ConsecutiveBatches_CanShareSingleHeading()
    {
        var monster = AddMonster();

        _player.AddActionItem("Player attacks.");

        Assert.IsTrue(_helper.DisplayActionItems(_player, _monsters));

        monster.AddActionItem("Monster attacks.");

        Assert.IsTrue(_helper.DisplayActionItems(_player, _monsters, includeHeading: false));

        AssertMessages(
            Heading,
            "Player attacks.",
            "Monster attacks.");

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Once());
    }
}