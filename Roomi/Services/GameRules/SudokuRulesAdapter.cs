using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class SudokuRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.Sudoku;
    public override bool IsRealTimeGame => false;
    public override bool IsOneVsOne => false;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 1800,
        MinTimeSeconds = 30,
        MaxAttempts = 1,
        MaxPlayers = 64,
        ScoreMode = "correct_completion",
        TieBreaker = "score_then_time_then_errors",
        AllowHumans = true,
        Difficulty = "medium",
        MaxScore = 10000,
        CustomRules = { ["easyMultiplier"] = "1", ["mediumMultiplier"] = "2", ["hardMultiplier"] = "3" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var isCorrect = GetBool(result.Metadata, "isCorrect");
        if (!isCorrect) return Task.FromResult(false);

        var expectedScore = CalculateSudokuScore(result.TimeUsed, result.Errors, result.Metadata);
        if (result.Score != expectedScore) return Task.FromResult(false);

        return base.ValidateResultAsync(match, result);
    }

    private static int CalculateSudokuScore(int timeUsed, int errors, IDictionary<string, string> metadata)
    {
        var difficulty = GetString(metadata, "difficulty") ?? "medium";
        var multiplier = difficulty switch
        {
            "hard" => 3,
            "easy" => 1,
            _ => 2
        };
        return Math.Max(0, (5000 * multiplier) - timeUsed - errors * 50);
    }
}
