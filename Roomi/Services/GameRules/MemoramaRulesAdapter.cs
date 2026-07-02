using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class MemoramaRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.Memorama;
    public override bool IsRealTimeGame => false;
    public override bool IsOneVsOne => false;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 600,
        MinTimeSeconds = 5,
        MaxAttempts = 2,
        MaxPlayers = 64,
        ScoreMode = "formula",
        TieBreaker = "score_then_time",
        AllowHumans = true,
        MaxScore = 1000,
        CustomRules = { ["formula"] = "1000-time-errors*10" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var expectedScore = Math.Max(0, 1000 - result.TimeUsed - result.Errors * 10);
        if (result.Score != expectedScore) return Task.FromResult(false);
        return base.ValidateResultAsync(match, result);
    }

    public override Task<int> CalculateScoreAsync(TournamentMatch match, string playerId)
    {
        var time = playerId == match.Player1Id ? match.Player1Time : match.Player2Time;
        var errors = playerId == match.Player1Id ? match.Player1Errors : match.Player2Errors;
        return Task.FromResult(Math.Max(0, 1000 - time - errors * 10));
    }
}
