using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.Firebase;

public interface IFirebaseTournamentRepository
{
    Task<Tournament?> GetTournamentAsync(string tournamentId);
    Task<List<Tournament>> GetAvailableTournamentsAsync();
    Task<List<Tournament>> GetUserTournamentsAsync(string userId);
    Task<bool> SaveTournamentAsync(Tournament tournament);
    Task<bool> UpdateTournamentAsync(Tournament tournament);
    Task<bool> DeleteTournamentAsync(string tournamentId);

    Task<bool> SavePlayerAsync(TournamentPlayer player);
    Task<bool> DeletePlayerAsync(string tournamentId, string playerId);
    Task<List<TournamentPlayer>> GetPlayersAsync(string tournamentId);
    Task<TournamentPlayer?> GetPlayerAsync(string tournamentId, string playerId);

    Task<bool> SaveMatchAsync(TournamentMatch match);
    Task<TournamentMatch?> GetMatchAsync(string tournamentId, string matchId);
    Task<List<TournamentMatch>> GetMatchesAsync(string tournamentId);

    Task<bool> SaveResultAsync(TournamentResult result);
    Task<TournamentResult?> GetResultAsync(string tournamentId, string resultId);
    Task<List<TournamentResult>> GetResultsAsync(string tournamentId);
    Task<List<TournamentResult>> GetMatchResultsAsync(string tournamentId, string matchId);

    Task<bool> SaveRankingEntryAsync(RankingEntry entry);
    Task<List<RankingEntry>> GetRankingAsync(string tournamentId);

    Task<bool> SaveGameSessionAsync(GameType gameType, string matchId, Dictionary<string, string> state);
    Task<Dictionary<string, string>?> GetGameSessionAsync(GameType gameType, string matchId);
}
