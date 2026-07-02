using Roomi.Models;

namespace Roomi.Services.Tournaments;

public interface ITournamentService
{
    Task<Tournament> CreateTournamentAsync(Tournament tournament);
    Task<bool> JoinTournamentAsync(string tournamentId, TournamentPlayer player);
    Task<bool> LeaveTournamentAsync(string tournamentId, string playerId);
    Task<bool> StartTournamentAsync(string tournamentId);
    Task<Tournament?> GetTournamentByIdAsync(string tournamentId);
    Task<List<Tournament>> GetAvailableTournamentsAsync();
    Task<List<Tournament>> GetUserTournamentsAsync(string userId);
    Task<bool> CancelTournamentAsync(string tournamentId);
}
