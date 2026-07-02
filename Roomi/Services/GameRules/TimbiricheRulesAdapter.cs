using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class TimbiricheRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.Timbiriche;
    public override bool IsRealTimeGame => true;
    public override bool IsOneVsOne => true;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 600,
        TurnTimeLimitSeconds = 25,
        MaxAttempts = 1,
        BestOf = 1,
        MaxPlayers = 2,
        ScoreMode = "boxes_closed",
        TieBreaker = "boxes_then_time_then_extra_round",
        AllowHumans = true,
        MaxScore = 100,
        CustomRules = { ["boardBoxes"] = "25" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var maxBoxes = GetInt(GetDefaultRules().CustomRules, "boardBoxes", 25);
        if (result.Score < 0 || result.Score > maxBoxes) return Task.FromResult(false);
        return base.ValidateResultAsync(match, result);
    }

    public override Task<string?> GetWinnerIdAsync(TournamentMatch match)
    {
        if (match.Player1Score != match.Player2Score)
        {
            return Task.FromResult<string?>(
                match.Player1Score > match.Player2Score ? match.Player1Id : match.Player2Id);
        }

        if (match.Player1Time > 0 && match.Player2Time > 0 && match.Player1Time != match.Player2Time)
        {
            return Task.FromResult<string?>(
                match.Player1Time < match.Player2Time ? match.Player1Id : match.Player2Id);
        }

        return Task.FromResult<string?>(null);
    }
}
