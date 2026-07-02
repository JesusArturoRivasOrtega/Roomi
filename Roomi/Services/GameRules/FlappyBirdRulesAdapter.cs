using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class FlappyBirdRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.FlappyBird;
    public override bool IsRealTimeGame => false;
    public override bool IsOneVsOne => false;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 180,
        MinTimeSeconds = 1,
        MaxAttempts = 3,
        MaxPlayers = 64,
        ScoreMode = "highest_score",
        TieBreaker = "score_then_time_then_attempt",
        AllowHumans = true,
        MaxScore = 20000,
        CustomRules = { ["maxScorePerSecond"] = "250" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var rules = GetDefaultRules();
        var maxScorePerSecond = GetInt(rules.CustomRules, "maxScorePerSecond", 250);
        var allowedByTime = Math.Max(maxScorePerSecond, result.TimeUsed * maxScorePerSecond);
        if (result.Score > allowedByTime) return Task.FromResult(false);
        return base.ValidateResultAsync(match, result);
    }
}
