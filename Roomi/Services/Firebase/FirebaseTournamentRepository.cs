using Roomi.Data.Firebase;
using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.Firebase;

public class FirebaseTournamentRepository : IFirebaseTournamentRepository
{
    private const string TournamentsCollection = "tournaments";
    private const string TournamentPlayersRoot = "tournamentPlayers";
    private const string TournamentMatchesRoot = "tournamentMatches";
    private const string TournamentResultsRoot = "tournamentResults";
    private const string TournamentRankingsRoot = "tournamentRankings";
    private const string GameSessionsRoot = "gameSessions";

    private readonly FirestoreService _firestore;
    private readonly FirebaseRealtimeService _realtime;

    public FirebaseTournamentRepository(
        FirestoreService firestore,
        FirebaseRealtimeService realtime)
    {
        _firestore = firestore;
        _realtime = realtime;
    }

    public async Task<Tournament?> GetTournamentAsync(string tournamentId)
    {
        var tournament = await _firestore.GetDocumentAsync<Tournament>(TournamentsCollection, tournamentId);
        if (tournament == null) return null;

        var players = await GetPlayersAsync(tournamentId);
        var matches = await GetMatchesAsync(tournamentId);
        var ranking = await GetRankingAsync(tournamentId);

        if (players.Count > 0)
        {
            tournament.Players = players;
            tournament.CurrentPlayers = players.Count(p => !p.IsAI && p.Status != TournamentPlayerStatus.Left);
        }

        if (matches.Count > 0)
        {
            tournament.Matches = matches;
        }

        if (ranking.Count > 0)
        {
            tournament.Ranking = ranking;
        }

        return tournament;
    }

    public async Task<List<Tournament>> GetAvailableTournamentsAsync()
    {
        var tournaments = await _firestore.GetCollectionAsync<Tournament>(TournamentsCollection);
        return tournaments
            .Where(t => t.Status is TournamentStatus.Draft or TournamentStatus.Waiting)
            .Where(t => t.CurrentPlayers < t.MaxPlayers || t.CurrentPlayers == 0)
            .OrderByDescending(t => t.CreatedAt)
            .ToList();
    }

    public async Task<List<Tournament>> GetUserTournamentsAsync(string userId)
    {
        var tournaments = await _firestore.GetCollectionAsync<Tournament>(TournamentsCollection);
        var result = new List<Tournament>();

        foreach (var tournament in tournaments)
        {
            if (tournament.CreatorUserId == userId ||
                tournament.Players.Any(player => player.UserId == userId) ||
                await GetPlayerAsync(tournament.Id, userId) != null)
            {
                result.Add(tournament);
            }
        }

        return result.OrderByDescending(t => t.CreatedAt).ToList();
    }

    public async Task<bool> SaveTournamentAsync(Tournament tournament)
    {
        var saved = await _firestore.SetDocumentAsync(TournamentsCollection, tournament.Id, tournament);
        if (!saved) return false;

        foreach (var player in tournament.Players)
        {
            player.TournamentId = tournament.Id;
            await SavePlayerAsync(player);
        }

        foreach (var match in tournament.Matches)
        {
            match.TournamentId = tournament.Id;
            await SaveMatchAsync(match);
        }

        foreach (var rankingEntry in tournament.Ranking)
        {
            rankingEntry.TournamentId = tournament.Id;
            await SaveRankingEntryAsync(rankingEntry);
        }

        return true;
    }

    public Task<bool> UpdateTournamentAsync(Tournament tournament) =>
        _firestore.SetDocumentAsync(TournamentsCollection, tournament.Id, tournament);

    public Task<bool> DeleteTournamentAsync(string tournamentId) =>
        _firestore.DeleteDocumentAsync(TournamentsCollection, tournamentId);

    public Task<bool> SavePlayerAsync(TournamentPlayer player)
    {
        player.Id = string.IsNullOrWhiteSpace(player.Id) ? player.UserId : player.Id;
        return _firestore.SetDocumentAsync(PlayerCollection(player.TournamentId), player.Id, player);
    }

    public Task<bool> DeletePlayerAsync(string tournamentId, string playerId) =>
        _firestore.DeleteDocumentAsync(PlayerCollection(tournamentId), playerId);

    public Task<List<TournamentPlayer>> GetPlayersAsync(string tournamentId) =>
        _firestore.GetCollectionAsync<TournamentPlayer>(PlayerCollection(tournamentId));

    public Task<TournamentPlayer?> GetPlayerAsync(string tournamentId, string playerId) =>
        _firestore.GetDocumentAsync<TournamentPlayer>(PlayerCollection(tournamentId), playerId);

    public Task<bool> SaveMatchAsync(TournamentMatch match)
    {
        match.Id = string.IsNullOrWhiteSpace(match.Id) ? Guid.NewGuid().ToString("N") : match.Id;
        return _firestore.SetDocumentAsync(MatchCollection(match.TournamentId), match.Id, match);
    }

    public Task<TournamentMatch?> GetMatchAsync(string tournamentId, string matchId) =>
        _firestore.GetDocumentAsync<TournamentMatch>(MatchCollection(tournamentId), matchId);

    public Task<List<TournamentMatch>> GetMatchesAsync(string tournamentId) =>
        _firestore.GetCollectionAsync<TournamentMatch>(MatchCollection(tournamentId));

    public Task<bool> SaveResultAsync(TournamentResult result)
    {
        result.Id = string.IsNullOrWhiteSpace(result.Id)
            ? $"{result.MatchId}_{result.PlayerId}_{result.Attempts}"
            : result.Id;

        return _firestore.SetDocumentAsync(ResultCollection(result.TournamentId), result.Id, result);
    }

    public Task<TournamentResult?> GetResultAsync(string tournamentId, string resultId) =>
        _firestore.GetDocumentAsync<TournamentResult>(ResultCollection(tournamentId), resultId);

    public Task<List<TournamentResult>> GetResultsAsync(string tournamentId) =>
        _firestore.GetCollectionAsync<TournamentResult>(ResultCollection(tournamentId));

    public async Task<List<TournamentResult>> GetMatchResultsAsync(string tournamentId, string matchId)
    {
        var results = await GetResultsAsync(tournamentId);
        return results
            .Where(result => result.MatchId == matchId)
            .OrderBy(result => result.SubmittedAt)
            .ToList();
    }

    public Task<bool> SaveRankingEntryAsync(RankingEntry entry)
    {
        entry.Id = string.IsNullOrWhiteSpace(entry.Id) ? entry.PlayerId : entry.Id;
        entry.LastUpdatedAt = DateTime.UtcNow;
        return _firestore.SetDocumentAsync(RankingCollection(entry.TournamentId), entry.Id, entry);
    }

    public async Task<List<RankingEntry>> GetRankingAsync(string tournamentId)
    {
        var ranking = await _firestore.GetCollectionAsync<RankingEntry>(RankingCollection(tournamentId));
        return ranking
            .OrderBy(entry => entry.Position == 0 ? int.MaxValue : entry.Position)
            .ThenByDescending(entry => entry.Score)
            .ToList();
    }

    public Task<bool> SaveGameSessionAsync(GameType gameType, string matchId, Dictionary<string, string> state) =>
        _realtime.SetAsync($"{GameSessionsRoot}/{gameType}/{matchId}", state);

    public Task<Dictionary<string, string>?> GetGameSessionAsync(GameType gameType, string matchId) =>
        _realtime.GetAsync<Dictionary<string, string>>($"{GameSessionsRoot}/{gameType}/{matchId}");

    private static string PlayerCollection(string tournamentId) =>
        $"{TournamentPlayersRoot}/{tournamentId}/players";

    private static string MatchCollection(string tournamentId) =>
        $"{TournamentMatchesRoot}/{tournamentId}/matches";

    private static string ResultCollection(string tournamentId) =>
        $"{TournamentResultsRoot}/{tournamentId}/results";

    private static string RankingCollection(string tournamentId) =>
        $"{TournamentRankingsRoot}/{tournamentId}/players";
}
