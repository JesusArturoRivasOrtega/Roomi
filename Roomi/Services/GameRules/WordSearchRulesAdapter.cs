using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class WordSearchRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.WordSearch;
    public override bool IsRealTimeGame => false;
    public override bool IsOneVsOne => false;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 600,
        MinTimeSeconds = 10,
        MaxAttempts = 2,
        MaxPlayers = 64,
        ScoreMode = "words_found",
        TieBreaker = "words_then_time_then_errors",
        AllowHumans = true,
        MaxScore = 5000,
        CustomRules = { ["totalWords"] = "20", ["pointsPerWord"] = "100", ["errorPenalty"] = "10" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var rules = GetDefaultRules();
        var wordsFound = GetInt(result.Metadata, "wordsFound");
        var totalWords = GetInt(rules.CustomRules, "totalWords", 20);
        if (wordsFound < 0 || wordsFound > totalWords) return Task.FromResult(false);

        var expectedScore = CalculateWordSearchScore(wordsFound, result.Errors);
        if (result.Score != expectedScore) return Task.FromResult(false);

        return base.ValidateResultAsync(match, result);
    }

    private static int CalculateWordSearchScore(int wordsFound, int errors)
    {
        return Math.Max(0, wordsFound * 100 - errors * 10);
    }
}
