using Roomi.Models;

namespace Roomi.Services.Tournaments;

public interface IMatchService
{
    Task<List<TournamentMatch>> GenerateMatchesAsync(Tournament tournament);
    Task<TournamentMatch?> StartMatchAsync(string tournamentId, string matchId);
    Task<TournamentMatch?> SubmitResultAsync(TournamentResult result);
    Task<TournamentMatch?> FinishMatchAsync(string tournamentId, string matchId);
    Task<TournamentMatch?> HandlePlayerDisconnectAsync(string tournamentId, string matchId, string playerId);
    Task<TournamentMatch?> HandlePlayerAbandonAsync(string tournamentId, string matchId, string playerId);
    Task<TournamentMatch?> GetMatchByIdAsync(string tournamentId, string matchId);
    Task<List<TournamentMatch>> GetMatchesByTournamentAsync(string tournamentId);
}
