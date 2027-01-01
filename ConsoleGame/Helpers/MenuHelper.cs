using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
namespace ConsoleGame.Helpers;

public static class MenuHelper
{
    public static List<(string Label, MenuOptions Action)> GetMenuOptions(DungeonSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        
        var options = new List<(string Label, MenuOptions Action)>();

        var currentRoom = session.Player.CurrentRoom ?? throw new InvalidOperationException("Current room is null.");

        var monsters = currentRoom.Monsters;

        var hasLivingMonsters = monsters.Any(monster => monster.CurrentHealth > 0);

        if (hasLivingMonsters)
        {
            options.Add(("Fight Monsters", MenuOptions.Attack));

            return options;
        }

        if (monsters.Any(monster => monster.CurrentHealth <= 0))
        {
            options.Add(("Examine Monsters", MenuOptions.Examine));
        }

        var isEntrance = ReferenceEquals(
            currentRoom, session.Dungeon.GetEntrance());

        if (isEntrance)
        {
            if (session.CanRest())
                options.Add(("Rest", MenuOptions.Rest));

            var merchant = session.Dungeon.Merchant;
            var merchantLabel = $"Speak to {merchant.GetMerchantName()}";

            if (merchant.HasMetMerchant)
                merchantLabel += " [Merchant]";

            options.Add((merchantLabel, MenuOptions.Merchant));
            options.Add(("Manage Equipment", MenuOptions.Equipment));
            options.Add(("Craft Runes", MenuOptions.Craft));
        }

        options.Add(("View Map", MenuOptions.ViewMap));

        if (currentRoom.GetConnections().Count > 0)
        {
            options.Add(("Move to Another Room", MenuOptions.Move));
        }

        if (isEntrance && session.IsDungeonCleared)
        {
            options.Add(("Exit Dungeon", MenuOptions.CompleteDungeon));
        }

        return options;
    }
}