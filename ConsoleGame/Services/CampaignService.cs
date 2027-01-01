using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class CampaignService(IPlayerHelper playerHelper, ILogger<CampaignService> logger)
{
    private readonly IPlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));
    private readonly ILogger<CampaignService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    // Saves player progress when a campaign reaches a terminal status.
    public void SaveIfCampaign(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Adventure sessions are temporary.
        if (!session.IsCampaign)
        {
            _logger.LogDebug("Skipping terminal campaign save: Session is not a campaign.");
            return;
        }

        // Only persist sessions that have ended.
        if (session.Status is not (ExplorationStatus.Quit or ExplorationStatus.PlayerDead or ExplorationStatus.Completed))
        {
            _logger.LogDebug("Skipping terminal campaign save: Session status {SessionStatus} is not terminal.", session.Status);
            return;
        }

        _logger.LogDebug("Saving terminal campaign for player {PlayerName}. Session status: {SessionStatus}", session.Player.Name, session.Status);

        _playerHelper.SavePlayer(session.Player);

        _logger.LogInformation("Saved terminal campaign for player {PlayerName}. Session status: {SessionStatus}", session.Player.Name, session.Status);
    }

    // Saves player progress during an active campaign.
    public void Checkpoint(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Adventure sessions are temporary.
        if (!session.IsCampaign)
        {
            _logger.LogDebug("Skipping campaign checkpoint: Session is not a campaign.");
            return;
        }

        // Checkpoints are only available during active campaigns.
        if (session.Status != ExplorationStatus.Running)
        {
            _logger.LogDebug("Skipping campaign checkpoint: Session status {SessionStatus} is not active.", session.Status);
            return;
        }

        _logger.LogDebug("Saving campaign checkpoint for player {PlayerName}.", session.Player.Name);

        _playerHelper.SavePlayer(session.Player);

        _logger.LogInformation("Saved campaign checkpoint for player {PlayerName}.", session.Player.Name);
    }
}