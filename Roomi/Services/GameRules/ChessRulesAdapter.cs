using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class ChessRulesAdapter : BaseGameRulesAdapter
{
    private static readonly HashSet<string> ValidReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        "checkmate",
        "resignation",
        "timeout",
        "draw",
        "stalemate",
        "threefold_repetition",
        "fifty_move_rule",
        "insufficient_material",
        "abandon"
    };

    public override GameType GameType => GameType.Chess;
    public override bool IsRealTimeGame => true;
    public override bool IsOneVsOne => true;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 900,
        TurnTimeLimitSeconds = 0,
        MaxAttempts = 1,
        MaxPlayers = 2,
        ScoreMode = "chess_result",
        TieBreaker = "chess_rules",
        AllowHumans = true,
        MaxScore = 1,
        ReconnectTimeoutSeconds = 90,
        CustomRules = { ["allowDraw"] = "true" }
    };

    public override Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var reason = result.Metadata.TryGetValue("resultReason", out var value)
            ? value
            : match.ResultReason;

        if (!string.IsNullOrWhiteSpace(reason) && !ValidReasons.Contains(reason))
        {
            return Task.FromResult(false);
        }

        return base.ValidateResultAsync(match, result);
    }

    public override Task<string?> GetWinnerIdAsync(TournamentMatch match)
    {
        if (string.Equals(match.ResultReason, "draw", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(match.ResultReason, "stalemate", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(match.ResultReason, "threefold_repetition", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(match.ResultReason, "fifty_move_rule", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(match.ResultReason, "insufficient_material", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<string?>(null);
        }

        return base.GetWinnerIdAsync(match);
    }

    public override Task<TournamentMatch> HandleDisconnectAsync(TournamentMatch match, string playerId)
    {
        match.Status = MatchStatus.Disconnected;
        match.ResultReason = "disconnect_pending_reconnect";
        match.Metadata["disconnectedPlayerId"] = playerId;
        match.Metadata["reconnectDeadlineUtc"] = DateTime.UtcNow
            .AddSeconds(GetDefaultRules().ReconnectTimeoutSeconds)
            .ToString("O");
        return Task.FromResult(match);
    }
}
