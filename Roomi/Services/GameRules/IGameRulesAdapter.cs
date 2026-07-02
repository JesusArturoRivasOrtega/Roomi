using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public interface IGameRulesAdapter
{
    GameType GameType { get; }

    bool IsRealTimeGame { get; }

    bool IsOneVsOne { get; }

    GameRuleSet GetDefaultRules();

    Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result);

    Task<TournamentResult> CalculateResultAsync(TournamentMatch match);

    Task<string?> GetWinnerIdAsync(TournamentMatch match);

    Task<int> CalculateScoreAsync(TournamentMatch match, string playerId);

    Task<TournamentMatch> HandleDisconnectAsync(TournamentMatch match, string playerId);

    Task<TournamentMatch> HandleAbandonAsync(TournamentMatch match, string playerId);
}
