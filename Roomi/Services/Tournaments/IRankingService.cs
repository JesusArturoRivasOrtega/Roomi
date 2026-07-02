using Roomi.Models;

namespace Roomi.Services.Tournaments;

public interface IRankingService
{
    Task UpdateRankingAsync(string tournamentId, TournamentResult result);
    Task<List<RankingEntry>> GetRankingAsync(string tournamentId);
    Task<List<RankingEntry>> CalculateRankingAsync(string tournamentId);
    Task<RankingEntry?> ResolveTieBreakerAsync(string tournamentId, RankingEntry first, RankingEntry second);
}
