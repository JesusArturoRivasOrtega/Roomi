using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public class TanksRulesAdapter : BaseGameRulesAdapter
{
    public override GameType GameType => GameType.Tanks;
    public override bool IsRealTimeGame => true;
    public override bool IsOneVsOne => true;

    public override GameRuleSet GetDefaultRules() => new()
    {
        TimeLimitSeconds = 300,
        TurnTimeLimitSeconds = 0,
        MaxAttempts = 1,
        MaxPlayers = 2,
        ScoreMode = "kill_or_damage",
        TieBreaker = "kills_then_health_then_damage",
        AllowHumans = true,
        MaxScore = 100000,
        ReconnectTimeoutSeconds = 30
    };

    public override Task<string?> GetWinnerIdAsync(TournamentMatch match)
    {
        if (!string.IsNullOrWhiteSpace(match.WinnerId)) return Task.FromResult<string?>(match.WinnerId);

        var p1Health = GetInt(match.Metadata, "player1Health");
        var p2Health = GetInt(match.Metadata, "player2Health");
        if (p1Health <= 0 && p2Health > 0) return Task.FromResult<string?>(match.Player2Id);
        if (p2Health <= 0 && p1Health > 0) return Task.FromResult<string?>(match.Player1Id);

        if (p1Health != p2Health)
        {
            return Task.FromResult<string?>(p1Health > p2Health ? match.Player1Id : match.Player2Id);
        }

        var p1Damage = GetInt(match.Metadata, "player1Damage");
        var p2Damage = GetInt(match.Metadata, "player2Damage");
        if (p1Damage != p2Damage)
        {
            return Task.FromResult<string?>(p1Damage > p2Damage ? match.Player1Id : match.Player2Id);
        }

        return Task.FromResult<string?>(null);
    }
}
