using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreMatchService
{
    private readonly FirestoreService _db;
    private readonly FirestoreUserService _userService;
    private readonly FirestoreRankingService _rankingService;
    private readonly FirestoreTournamentService _tournamentService;

    public FirestoreMatchService(
        FirestoreService db,
        FirestoreUserService userService,
        FirestoreRankingService rankingService,
        FirestoreTournamentService tournamentService)
    {
        _db = db;
        _userService = userService;
        _rankingService = rankingService;
        _tournamentService = tournamentService;
    }

    public async Task<MatchModel?> GetMatchAsync(string matchId) =>
        await _db.GetDocumentAsync<MatchModel>(FirebaseConstants.ColMatches, matchId);

    public async Task<bool> SaveMatchAsync(MatchModel match)
    {
        var isNewMatch = true;
        if (!string.IsNullOrEmpty(match.Id))
            isNewMatch = await GetMatchAsync(match.Id) == null;
        else
            match.Id = CodeGeneratorHelper.GenerateMatchId();

        match.FinishedAt = DateTime.UtcNow;
        match.WinnerId ??= match.Players.FirstOrDefault(p => p.Result == GameConstants.ResultWin)?.Uid;

        var saved = await _db.SetDocumentAsync(FirebaseConstants.ColMatches, match.Id, match);
        if (saved && isNewMatch)
            await ApplyProgressionAsync(match);

        return saved;
    }

    public async Task<List<MatchModel>> GetUserMatchesAsync(string uid)
    {
        var all = await _db.GetCollectionAsync<MatchModel>(FirebaseConstants.ColMatches);
        return all.Where(m => m.Players.Any(p => p.Uid == uid))
                  .OrderByDescending(m => m.FinishedAt)
                  .ToList();
    }

    public async Task<List<MatchModel>> GetGameMatchesAsync(string gameId)
    {
        var all = await _db.GetCollectionAsync<MatchModel>(FirebaseConstants.ColMatches);
        return all.Where(m => m.GameId == gameId)
                  .OrderByDescending(m => m.FinishedAt)
                  .ToList();
    }

    public async Task<List<MatchModel>> GetAllMatchesAsync() =>
        await _db.GetCollectionAsync<MatchModel>(FirebaseConstants.ColMatches);

    public async Task<bool> UpdateMatchAsync(MatchModel match)
    {
        if (string.IsNullOrWhiteSpace(match.Id))
            return false;

        match.WinnerId = string.IsNullOrWhiteSpace(match.WinnerId) ? null : match.WinnerId;
        if (match.FinishedAt == default)
            match.FinishedAt = DateTime.UtcNow;

        return await _db.SetDocumentAsync(FirebaseConstants.ColMatches, match.Id, match);
    }

    public async Task<bool> DeleteMatchAsync(string matchId) =>
        await _db.DeleteDocumentAsync(FirebaseConstants.ColMatches, matchId);

    private async Task ApplyProgressionAsync(MatchModel match)
    {
        foreach (var player in match.Players.Where(p => !string.IsNullOrWhiteSpace(p.Uid)).DistinctBy(p => p.Uid))
        {
            var result = NormalizeResult(player.Result);
            var wins = result == GameConstants.ResultWin ? 1 : 0;
            var draws = result == GameConstants.ResultDraw ? 1 : 0;
            var losses = result == GameConstants.ResultLoss ? 1 : 0;

            await _userService.UpdateUserStatsAsync(player.Uid, wins, losses, draws);
            await _userService.IncrementUserXpAsync(player.Uid, ScoreHelper.CalculateXp(result));
            await _rankingService.UpdateRankingForUserAsync(
                player.Uid,
                player.Username,
                player.Avatar,
                result,
                match.GameId);

            if (!string.IsNullOrWhiteSpace(match.TournamentId))
            {
                await _rankingService.UpdateTournamentRankingForUserAsync(
                    match.TournamentId,
                    player.Uid,
                    player.Username,
                    player.Avatar,
                    result);
            }
        }

        if (!string.IsNullOrWhiteSpace(match.TournamentId))
            await UpdateTournamentProgressAsync(match);
    }

    private async Task UpdateTournamentProgressAsync(MatchModel match)
    {
        if (string.IsNullOrWhiteSpace(match.TournamentId)) return;

        var tournament = await _tournamentService.GetTournamentAsync(match.TournamentId);
        if (tournament == null) return;

        foreach (var player in match.Players.Where(p => !string.IsNullOrWhiteSpace(p.Uid)))
        {
            var participant = tournament.Participants.FirstOrDefault(p => p.Uid == player.Uid);
            if (participant == null)
            {
                participant = new TournamentParticipantModel
                {
                    Uid = player.Uid,
                    Username = player.Username,
                    Avatar = player.Avatar
                };
                tournament.Participants.Add(participant);
            }

            var result = NormalizeResult(player.Result);
            participant.Username = player.Username;
            participant.Avatar = player.Avatar;
            var tournamentPoints = CalculateTournamentPoints(tournament, match, player, result);
            participant.Points += tournamentPoints;
            participant.Score = Math.Max(participant.Score, CalculateTournamentScore(match, player));

            if (result == GameConstants.ResultWin) participant.Wins++;
            else if (result == GameConstants.ResultDraw) participant.Draws++;
            else if (result == GameConstants.ResultLoss) participant.Losses++;
        }

        if (!tournament.Rounds.Any())
        {
            tournament.Rounds.Add(new TournamentRoundModel { RoundNumber = 1 });
        }

        var round = tournament.Rounds.Last();
        var tournamentMatch = FindTournamentMatch(round, match);
        if (tournamentMatch != null)
        {
            tournamentMatch.MatchId = match.Id;
            tournamentMatch.WinnerId = ResolveWinnerId(match);
            tournamentMatch.IsCompleted = true;
            tournamentMatch.Status = "finished";
        }
        else if (round.Matches.All(m => m.MatchId != match.Id))
        {
            round.Matches.Add(new TournamentMatchModel
            {
                GameId = match.GameId,
                GameName = match.GameName,
                Player1Uid = match.Players.ElementAtOrDefault(0)?.Uid ?? string.Empty,
                Player1Name = match.Players.ElementAtOrDefault(0)?.Username ?? string.Empty,
                Player2Uid = match.Players.ElementAtOrDefault(1)?.Uid ?? string.Empty,
                Player2Name = match.Players.ElementAtOrDefault(1)?.Username ?? string.Empty,
                WinnerId = match.WinnerId,
                MatchId = match.Id,
                IsCompleted = true,
                Status = "finished"
            });
        }

        round.IsCompleted = round.Matches.Count > 0 && round.Matches.All(m => m.IsCompleted);
        AdvanceTournamentIfNeeded(tournament);

        await _tournamentService.UpdateTournamentAsync(tournament);
    }

    private static string NormalizeResult(string? result) => result switch
    {
        GameConstants.ResultWin => GameConstants.ResultWin,
        GameConstants.ResultDraw => GameConstants.ResultDraw,
        _ => GameConstants.ResultLoss
    };

    private static TournamentMatchModel? FindTournamentMatch(TournamentRoundModel round, MatchModel match)
    {
        var playerIds = match.Players.Select(p => p.Uid).Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet();
        var gameId = NormalizeGameId(match.GameId);
        return round.Matches.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.MatchId) &&
            (string.IsNullOrWhiteSpace(m.GameId) || NormalizeGameId(m.GameId) == gameId) &&
            (playerIds.Contains(m.Player1Uid) ||
             playerIds.Contains(m.Player2Uid) ||
             (string.IsNullOrWhiteSpace(m.Player2Uid) && playerIds.Contains(m.Player1Uid)) ||
             (m.Player2Uid.StartsWith("AI_", StringComparison.OrdinalIgnoreCase) && playerIds.Contains(m.Player1Uid))));
    }

    private static string? ResolveWinnerId(MatchModel match)
    {
        if (!string.IsNullOrWhiteSpace(match.WinnerId))
            return match.WinnerId;

        return match.Players.FirstOrDefault(p => NormalizeResult(p.Result) == GameConstants.ResultWin)?.Uid;
    }

    private static int CalculateTournamentPoints(
        TournamentModel tournament,
        MatchModel match,
        MatchPlayerModel player,
        string result)
    {
        if (IsSoloScoreTournament(tournament, match))
            return CalculateTournamentScore(match, player);

        return ScoreHelper.CalculatePoints(result);
    }

    private static int CalculateTournamentScore(MatchModel match, MatchPlayerModel player)
    {
        var gameId = (match.GameId ?? string.Empty).Replace("-", "_").ToLowerInvariant();
        return gameId switch
        {
            GameConstants.SlugMemorama => Math.Max(0, 1000 - match.DurationSeconds - player.Score * 10),
            GameConstants.SlugWordSearch => Math.Max(0, player.Score * 100),
            GameConstants.SlugSudoku => Math.Max(0, player.Score),
            GameConstants.SlugFlappyBird => Math.Max(0, player.Score),
            _ => Math.Max(0, player.Score)
        };
    }

    private static bool IsSoloScoreTournament(TournamentModel tournament, MatchModel match) =>
        tournament.Type == "score_ranking" ||
        tournament.GameMode == "solo_score" ||
        match.Players.Count == 1 && IsSoloScoreGame(match.GameId);

    private static bool IsSoloScoreGame(string? gameId)
    {
        var key = (gameId ?? string.Empty).Replace("-", "_").ToLowerInvariant();
        return key is GameConstants.SlugFlappyBird or
            GameConstants.SlugMemorama or
            GameConstants.SlugWordSearch or
            GameConstants.SlugSudoku;
    }

    private static void AdvanceTournamentIfNeeded(TournamentModel tournament)
    {
        var currentRound = tournament.Rounds.LastOrDefault();
        if (currentRound == null || !currentRound.IsCompleted) return;

        var isScoreRanking = tournament.Type == "score_ranking" || tournament.GameMode == "solo_score";
        if (isScoreRanking)
        {
            tournament.WinnerId = tournament.Participants
                .OrderByDescending(p => p.Points)
                .ThenByDescending(p => p.Score)
                .ThenBy(p => p.Losses)
                .FirstOrDefault()?.Uid;

            var nextAttempt = currentRound.RoundNumber + 1;
            if (nextAttempt <= Math.Max(1, tournament.MaxAttempts))
            {
                tournament.Rounds.Add(CreateScoreRound(
                    tournament,
                    tournament.Participants.Where(p => p.Status != "left").ToList(),
                    nextAttempt));
                tournament.CurrentRound = nextAttempt;
            }
            else
            {
                tournament.Status = GameConstants.TournamentFinished;
                tournament.EndDate = DateTime.UtcNow;
            }

            return;
        }

        var winners = currentRound.Matches
            .Where(m => !string.IsNullOrWhiteSpace(m.WinnerId))
            .Select(m => m.WinnerId!)
            .Distinct()
            .ToList();

        if (winners.Count <= 1)
        {
            tournament.WinnerId = winners.FirstOrDefault();
            tournament.Status = GameConstants.TournamentFinished;
            tournament.EndDate = DateTime.UtcNow;
            return;
        }

        var nextRoundNumber = currentRound.RoundNumber + 1;
        if (tournament.Rounds.Any(r => r.RoundNumber == nextRoundNumber)) return;

        var nextPlayers = winners
            .Select(winnerId => tournament.Participants.FirstOrDefault(p => p.Uid == winnerId))
            .Where(p => p != null)
            .Select(p => p!)
            .ToList();

        tournament.Rounds.Add(CreateNextRound(tournament, nextPlayers, nextRoundNumber));
        tournament.CurrentRound = nextRoundNumber;
    }

    private static TournamentRoundModel CreateNextRound(
        TournamentModel tournament,
        List<TournamentParticipantModel> players,
        int roundNumber)
    {
        var round = new TournamentRoundModel { RoundNumber = roundNumber };
        var gameIds = GetTournamentGameIds(tournament);
        var matchIndex = 0;

        for (var i = 0; i < players.Count; i += 2)
        {
            var player1 = players[i];
            var player2 = i + 1 < players.Count ? players[i + 1] : null;
            var gameId = gameIds[matchIndex % gameIds.Count];
            matchIndex++;
            round.Matches.Add(new TournamentMatchModel
            {
                GameId = gameId,
                GameName = ResolveGameName(tournament, gameId),
                Player1Uid = player1.Uid,
                Player1Name = player1.Username,
                Player2Uid = player2?.Uid ?? string.Empty,
                Player2Name = player2?.Username ?? string.Empty,
                WinnerId = player2 == null ? player1.Uid : null,
                IsCompleted = player2 == null,
                Status = player2 == null ? "finished" : "ready",
                ResultReason = player2 == null ? "bye" : string.Empty
            });
        }

        round.IsCompleted = round.Matches.Count > 0 && round.Matches.All(m => m.IsCompleted);
        return round;
    }

    private static TournamentRoundModel CreateScoreRound(
        TournamentModel tournament,
        List<TournamentParticipantModel> players,
        int roundNumber)
    {
        var round = new TournamentRoundModel { RoundNumber = roundNumber };
        var gameIds = GetTournamentGameIds(tournament);

        foreach (var player in players)
        {
            foreach (var gameId in gameIds)
            {
                round.Matches.Add(new TournamentMatchModel
                {
                    GameId = gameId,
                    GameName = ResolveGameName(tournament, gameId),
                    Player1Uid = player.Uid,
                    Player1Name = player.Username,
                    Status = "ready"
                });
            }
        }

        return round;
    }

    private static List<string> GetTournamentGameIds(TournamentModel tournament)
    {
        var ids = tournament.GamesIncluded
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        if (ids.Count == 0 && !string.IsNullOrWhiteSpace(tournament.PrimaryGameId))
            ids.Add(tournament.PrimaryGameId);

        return ids.Count == 0 ? [string.Empty] : ids;
    }

    private static string ResolveGameName(TournamentModel tournament, string gameId)
    {
        if (tournament.GameNames != null &&
            tournament.GameNames.TryGetValue(gameId, out var gameName) &&
            !string.IsNullOrWhiteSpace(gameName))
        {
            return gameName;
        }

        if (gameId == tournament.PrimaryGameId && !string.IsNullOrWhiteSpace(tournament.PrimaryGameName))
            return tournament.PrimaryGameName;

        return gameId;
    }

    private static string NormalizeGameId(string? gameId) =>
        (gameId ?? string.Empty).Replace("-", "_").ToLowerInvariant();
}
