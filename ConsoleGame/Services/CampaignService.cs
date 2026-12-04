using ConsoleGame.Helpers;
using ConsoleGame.Models;

namespace ConsoleGame.Services;

public class CampaignService(PlayerHelper playerHelper)
{
    private readonly PlayerHelper _playerHelper =
        playerHelper ??
        throw new ArgumentNullException(nameof(playerHelper));

    // Saves player progress when a campaign reaches a terminal status.
    public void SaveIfCampaign(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Adventure sessions are temporary.
        if (!session.IsCampaign)
            return;

        // Only persist sessions that have ended.
        if (session.Status is not (
            AdventureStatus.Quit or
            AdventureStatus.PlayerDead or
            AdventureStatus.Completed))
        {
            return;
        }

        _playerHelper.SavePlayer(session.Player);
    }

    // Saves player progress during an active campaign.
    public void Checkpoint(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Adventure sessions are temporary.
        if (!session.IsCampaign)
            return;

        // Checkpoints are only available during active campaigns.
        if (session.Status != AdventureStatus.Running)
            return;

        _playerHelper.SavePlayer(session.Player);
    }
}