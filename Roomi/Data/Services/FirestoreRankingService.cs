using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreRankingService
{
    private readonly FirestoreService _db;

    public FirestoreRankingService(FirestoreService db) => _db = db;

    public async Task<RankingModel?> GetGlobalRankingAsync()
    {
        var list = await _db.GetCollectionAsync<RankingModel>(FirebaseConstants.ColRankings);
        return list.FirstOrDefault(r => r.Type == GameConstants.RankingGlobal);
    }

    public async Task<RankingModel?> GetWeeklyRankingAsync()
    {
        var list = await _db.GetCollectionAsync<RankingModel>(FirebaseConstants.ColRankings);
        return list.FirstOrDefault(r => r.Type == GameConstants.RankingWeekly);
    }

    public async Task<RankingModel?> GetGameRankingAsync(string gameId)
    {
        var list = await _db.GetCollectionAsync<RankingModel>(FirebaseConstants.ColRankings);
        return list.FirstOrDefault(r => r.Type == GameConstants.RankingByGame && r.GameId == gameId);
    }

    public async Task<RankingModel?> GetTournamentRankingAsync(string tournamentId)
    {
        var list = await _db.GetCollectionAsync<RankingModel>(FirebaseConstants.ColRankings);
        return list.FirstOrDefault(r => r.Type == GameConstants.RankingTournament && r.TournamentId == tournamentId);
    }

    public async Task UpdateRankingForUserAsync(string uid, string username, string avatar, string result, string? gameId = null)
    {
        int points = ScoreHelper.CalculatePoints(result);
        bool isWin = result == GameConstants.ResultWin;
        bool isDraw = result == GameConstants.ResultDraw;

        await UpsertUserInRanking(GameConstants.RankingGlobal, null, uid, username, avatar, points, isWin, isDraw);
        if (DateHelper.IsThisWeek(DateTime.UtcNow))
            await UpsertUserInRanking(GameConstants.RankingWeekly, null, uid, username, avatar, points, isWin, isDraw);
        if (gameId != null)
            await UpsertUserInRanking(GameConstants.RankingByGame, gameId, uid, username, avatar, points, isWin, isDraw);
    }

    public async Task UpdateTournamentRankingForUserAsync(
        string tournamentId,
        string uid,
        string username,
        string avatar,
        string result)
    {
        int points = ScoreHelper.CalculatePoints(result);
        bool isWin = result == GameConstants.ResultWin;
        bool isDraw = result == GameConstants.ResultDraw;
        await UpsertUserInRanking(
            GameConstants.RankingTournament,
            null,
            uid,
            username,
            avatar,
            points,
            isWin,
            isDraw,
            tournamentId);
    }

    private async Task UpsertUserInRanking(string type, string? gameId, string uid,
        string username, string avatar, int points, bool isWin, bool isDraw, string? tournamentId = null)
    {
        var rankings = await _db.GetCollectionAsync<RankingModel>(FirebaseConstants.ColRankings);
        var ranking = rankings.FirstOrDefault(r =>
            r.Type == type &&
            r.GameId == gameId &&
            r.TournamentId == tournamentId);

        if (ranking == null)
        {
            ranking = new RankingModel
            {
                Id = tournamentId != null ? $"{type}_{tournamentId}" : $"{type}_{gameId ?? "global"}",
                Type = type,
                GameId = gameId,
                TournamentId = tournamentId,
                Users = new List<RankingUserModel>()
            };
        }

        var user = ranking.Users.FirstOrDefault(u => u.Uid == uid);
        if (user == null)
        {
            user = new RankingUserModel { Uid = uid, Username = username, Avatar = avatar };
            ranking.Users.Add(user);
        }

        user.Points += points;
        if (isWin) user.Wins++;
        else if (isDraw) user.Draws++;
        else user.Losses++;

        // Recalcular posiciones
        var sorted = ranking.Users.OrderByDescending(u => u.Points).ToList();
        for (int i = 0; i < sorted.Count; i++)
            sorted[i].Position = i + 1;
        ranking.Users = sorted;
        ranking.UpdatedAt = DateTime.UtcNow;

        await _db.SetDocumentAsync(FirebaseConstants.ColRankings, ranking.Id, ranking);
    }
}
