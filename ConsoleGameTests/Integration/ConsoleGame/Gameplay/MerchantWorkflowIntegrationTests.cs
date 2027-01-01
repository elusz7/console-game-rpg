using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

[TestClass]
public class MerchantWorkflowIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _setupContext = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _setupContext = NewContext();
        _setupContext.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _setupContext.Dispose();
        _connection.Dispose();
    }

    private GameContext NewContext() => new(
        new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options);

    private int SeedPlayer()
    {
        var player = new Player
        {
            Name = "Merchant Integration Player",
            Archetype = CreateArchetype("Merchant Warrior", ArchetypeType.Martial)
        };
        player.Initialize();
        player.Inventory.Gold = 200;
        player.Inventory.Capacity = 100m;
        new PlayerDao(_setupContext).SavePlayerState(player);
        _setupContext.ChangeTracker.Clear();
        return player.Id;
    }

    private static CampaignService Campaign(PlayerDao dao) => new(
        new PlayerHelper(
            Mock.Of<IInputManager>(),
            Mock.Of<IOutputManager>(),
            dao,
            Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);

    private static GameSession Session(Player player, Floor floor) =>
        new(player, floor, true);

    private static Weapon NewWeapon(string name, decimal value) => new()
    {
        Name = name,
        Description = "Merchant workflow integration test item",
        RequiredLevel = 1,
        AttackPower = 7,
        DamageType = DamageType.Martial,
        Durability = 10,
        Weight = 1m,
        Value = value
    };

    // Uses the real MerchantHelper and real Player/Inventory methods.
    // Only the terminal UI, random provider, and stock-generating factory are controlled.
    private static (MerchantHelper Merchant, Floor Floor, Mock<IInputManager> Input)
        CreateMerchant(List<Item> stock)
    {
        var input = new Mock<IInputManager>();
        var output = new Mock<IOutputManager>();
        var random = new Mock<IRandomProvider>();
        var itemFactory = new Mock<IItemFactory>();
        itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(stock.ToList);

        var floor = new Floor(random.Object, new Merchant(itemFactory.Object))
        {
            Level = 1,
            Merchant =
            {
                HasMetMerchant = true
            }
        };
        floor.Merchant.UpdateMerchantItems(1);

        var merchant = new MerchantHelper(
            input.Object,
            output.Object,
            random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);

        return (merchant, floor, input);
    }

    // When the player has no eligible special merchant services, Buy = 1,
    // Sell = 2, and Exit is the final option. Exit is resolved dynamically.
    private static void ChooseOnceThenExit(Mock<IInputManager> input, int option)
    {
        var calls = 0;

        input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                return ++calls switch
                {
                    1 when option >= 1 && option <= maximum => option,
                    2 => 0,
                    _ => throw new AssertFailedException(
                        "Unexpected merchant menu selection.")
                };
            });
    }

    private static void SelectItem(Mock<IInputManager> input, Item item, string purpose) =>
        input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), purpose))
            .Returns(item);

    [TestMethod]
    public void Merchant_BuyCheckpointReloadSellCheckpointReload_PreservesGoldAndOwnership()
    {
        var playerId = SeedPlayer();
        int purchasedItemId;
        var item = NewWeapon("Merchant Iron Sword", 40m);

        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var (merchant, floor, input) = CreateMerchant([item]);

            ChooseOnceThenExit(input, 1);
            SelectItem(input, item, "buy");

            var purchasePrompt = $"purchasing {item.Name} for {item.GetBuyPrice():F2} gold";

            input.Setup(i => i.ConfirmAction(purchasePrompt)).Returns(true);

            merchant.Meeting(floor, player);

            input.Verify(i => i.ConfirmAction(purchasePrompt), Times.Once());

            Assert.AreEqual(160, player.AvailableGold());
            Assert.AreSame(item, player.Inventory.Items.Single());
            Assert.IsFalse(floor.Merchant.GetMerchantItems().Contains(item));
            Assert.AreSame(player.Inventory, item.Inventory);

            // Changes are in memory only until the checkpoint.
            using (var beforeSave = NewContext())
            {
                var databasePlayer = new PlayerDao(beforeSave)
                    .GetPlayerByIdNoTracking(playerId)!;
                Assert.AreEqual(200, databasePlayer.AvailableGold());
                Assert.IsFalse(databasePlayer.Inventory.Items.Any(
                    i => i.Name == item.Name));
            }

            Campaign(dao).Checkpoint(Session(player, floor));
            purchasedItemId = item.Id;
        }

        using (var resumed = NewContext())
        {
            var dao = new PlayerDao(resumed);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var ownedWeapon = player.Inventory.Items.OfType<Weapon>()
                .Single(i => i.Name == "Merchant Iron Sword");
            Assert.AreEqual(160, player.AvailableGold());
            Assert.AreEqual(purchasedItemId, ownedWeapon.Id);
            Assert.AreEqual(player.Inventory.Id, ownedWeapon.InventoryId);

            var (merchant, floor, input) = CreateMerchant([]);

            ChooseOnceThenExit(input, 2);
            SelectItem(input, ownedWeapon, "sell");

            var salePrompt = $"selling {ownedWeapon.Name} for {ownedWeapon.GetSellPrice():F2} gold";

            input.Setup(i => i.ConfirmAction(salePrompt)).Returns(true);

            merchant.Meeting(floor, player);

            input.Verify(i => i.ConfirmAction(salePrompt), Times.Once());

            Assert.AreEqual(177.20m, player.AvailableGold()); // 160 + (40 × 0.43)
            Assert.IsFalse(player.Inventory.Items.Contains(ownedWeapon));
            Assert.IsNull(ownedWeapon.Inventory);

            // The database still has the purchased item until the next checkpoint.
            using (var beforeSecondSave = NewContext())
            {
                var databasePlayer = new PlayerDao(beforeSecondSave)
                    .GetPlayerByIdNoTracking(playerId)!;
                Assert.AreEqual(160, databasePlayer.AvailableGold());
                Assert.IsTrue(databasePlayer.Inventory.Items.Any(
                    i => i.Id == purchasedItemId));
            }

            Campaign(dao).Checkpoint(Session(player, floor));
        }

        using var verified = NewContext();
        var finalPlayer = new PlayerDao(verified).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(177.2M, finalPlayer.AvailableGold());
        Assert.IsFalse(finalPlayer.Inventory.Items.Any(i => i.Id == purchasedItemId));
        Assert.IsFalse(verified.Items.AsNoTracking().Any(i =>
            i.Id == purchasedItemId && i.InventoryId == finalPlayer.Inventory.Id));
    }

    [TestMethod]
    public void Merchant_InsufficientGold_PreservesStockGoldAndPersistedInventory()
    {
        var playerId = SeedPlayer();
        using var gameplay = NewContext();
        var dao = new PlayerDao(gameplay);
        var player = dao.GetPlayerByIdNoTracking(playerId)!;
        player.Inventory.Gold = 5;
        var item = NewWeapon("Unaffordable Sword", 90m);
        var (merchant, floor, input) = CreateMerchant([item]);
        ChooseOnceThenExit(input, 1);
        SelectItem(input, item, "buy");

        merchant.Meeting(floor, player);

        Assert.AreEqual(5, player.AvailableGold());
        Assert.IsFalse(player.Inventory.Items.Contains(item));
        Assert.IsTrue(floor.Merchant.GetMerchantItems().Contains(item));
        Assert.IsNull(item.Inventory);

        Campaign(dao).Checkpoint(Session(player, floor));
        using var verified = NewContext();
        var saved = new PlayerDao(verified).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(5, saved.Inventory.Gold);
        Assert.IsFalse(saved.Inventory.Items.Any(i => i.Name == item.Name));
    }

    [TestMethod]
    public void Merchant_InventoryCapacityFailure_PreservesStockGoldAndOwnership()
    {
        var playerId = SeedPlayer();
        using var gameplay = NewContext();
        var dao = new PlayerDao(gameplay);
        var player = dao.GetPlayerByIdNoTracking(playerId)!;
        player.Inventory.Capacity = 0m;
        var item = NewWeapon("Too Heavy Sword", 25m);
        var (merchant, floor, input) = CreateMerchant([item]);
        ChooseOnceThenExit(input, 1);
        SelectItem(input, item, "buy");

        merchant.Meeting(floor, player);

        Assert.AreEqual(200, player.AvailableGold());
        Assert.IsFalse(player.Inventory.Items.Contains(item));
        Assert.IsTrue(floor.Merchant.GetMerchantItems().Contains(item));
        Assert.IsNull(item.Inventory);

        Campaign(dao).Checkpoint(Session(player, floor));
        using var verified = NewContext();
        var saved = new PlayerDao(verified).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(200, saved.Inventory.Gold);
        Assert.IsFalse(saved.Inventory.Items.Any(i => i.Name == item.Name));
    }

    [TestMethod]
    public void Merchant_SellEquippedWeapon_DoesNotChangeGoldOrOwnershipAfterCheckpoint()
    {
        var playerId = SeedPlayer();
        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var weapon = NewWeapon("Equipped Merchant Sword", 20m);
            player.Inventory.AddItem(weapon);
            weapon.Equip();
            player.RebuildEquipment();
            Campaign(dao).Checkpoint(Session(player, CreateMerchant([]).Floor));
        }

        using (var resumed = NewContext())
        {
            var dao = new PlayerDao(resumed);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var weapon = player.Inventory.Items.OfType<Weapon>()
                .Single(w => w.Name == "Equipped Merchant Sword");
            Assert.IsTrue(weapon.IsEquipped());
            var startingGold = player.Inventory.Gold;
            var (merchant, floor, input) = CreateMerchant([]);
            ChooseOnceThenExit(input, 2); // Sell
            SelectItem(input, weapon, "sell");

            merchant.Meeting(floor, player);

            Assert.AreEqual(startingGold, player.AvailableGold());
            Assert.IsTrue(player.Inventory.Items.Contains(weapon));
            Assert.IsTrue(weapon.IsEquipped());
            Assert.AreSame(player.Inventory, weapon.Inventory);
            Campaign(dao).Checkpoint(Session(player, floor));
        }

        using var verified = NewContext();
        var saved = new PlayerDao(verified).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(200, saved.Inventory.Gold);
        var persistedWeapon = saved.Inventory.Items.OfType<Weapon>()
            .Single(w => w.Name == "Equipped Merchant Sword");
        Assert.IsTrue(persistedWeapon.IsEquipped());
        Assert.AreEqual(saved.Inventory.Id, persistedWeapon.InventoryId);
    }
}
