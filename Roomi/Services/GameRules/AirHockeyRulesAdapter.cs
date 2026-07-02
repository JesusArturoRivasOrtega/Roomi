using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class AirHockeyRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.AirHockey;
    public override bool IsRealTimeGame => true;
    public override bool IsOneVsOne => true;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 180,
        MaxAttempts = 1,
        MaxPlayers = 2,
        ScoreMode = "goals",
        TieBreaker = "sudden_death",
        AllowHumans = true,
        MaxScore = 20,
        CustomRules = { ["targetGoals"] = "7" }
    };

    public override Task<string?> GetWinnerIdAsync(TournamentMatch match)
    {
        var targetGoals = GetInt(GetDefaultRules().CustomRules, "targetGoals", 7);
        if (match.Player1Score >= targetGoals && match.Player1Score > match.Player2Score)
        {
            return Task.FromResult<string?>(match.Player1Id);
        }

        if (match.Player2Score >= targetGoals && match.Player2Score > match.Player1Score)
        {
            return Task.FromResult(match.Player2Id);
        }

        if (match.Player1Score != match.Player2Score)
        {
            return Task.FromResult<string?>(
                match.Player1Score > match.Player2Score ? match.Player1Id : match.Player2Id);
        }

        return Task.FromResult<string?>(null);
    }
}
