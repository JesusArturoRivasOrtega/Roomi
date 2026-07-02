using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class GatoRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.Gato;
    public override bool IsRealTimeGame => true;
    public override bool IsOneVsOne => true;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 300,
        TurnTimeLimitSeconds = 20,
        MaxAttempts = 1,
        BestOf = 3,
        MaxPlayers = 2,
        ScoreMode = "win_draw_loss",
        TieBreaker = "best_of_three_then_draw",
        AllowAI = true,
        AllowHumans = true,
        MaxScore = 3
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        if (result.Score is < 0 or > 3) return Task.FromResult(false);

        var board = GetString(result.Metadata, "board");
        if (!string.IsNullOrWhiteSpace(board))
        {
            if (board.Length != 9) return Task.FromResult(false);
            if (board.Any(c => c is not ('X' or 'O' or '-'))) return Task.FromResult(false);
        }

        return base.ValidateResultAsync(match, result);
    }
}
