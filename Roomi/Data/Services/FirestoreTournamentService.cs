using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreTournamentService
{
    private readonly FirestoreService _db;

    public FirestoreTournamentService(FirestoreService db) => _db = db;

    public async Task<List<TournamentModel>> GetAllTournamentsAsync() =>
        await _db.GetCollectionAsync<TournamentModel>(FirebaseConstants.ColTournaments);

    public async Task<List<TournamentModel>> GetActiveTournamentsAsync()
    {
        var all = await GetAllTournamentsAsync();
        return all.Where(t => t.IsVisible && t.Status == GameConstants.TournamentActive).ToList();
    }

    public async Task<TournamentModel?> GetTournamentAsync(string id) =>
        await _db.GetDocumentAsync<TournamentModel>(FirebaseConstants.ColTournaments, id);

    public async Task<TournamentModel?> CreateTournamentAsync(TournamentModel tournament)
    {
        if (string.IsNullOrEmpty(tournament.Id))
            tournament.Id = CodeGeneratorHelper.GenerateTournamentId();
        NormalizeTournament(tournament);
        tournament.CreatedAt = DateTime.UtcNow;
        tournament.UpdatedAt = DateTime.UtcNow;
        var ok = await _db.SetDocumentAsync(FirebaseConstants.ColTournaments, tournament.Id, tournament);
        return ok ? tournament : null;
    }

    public async Task<bool> UpdateTournamentAsync(TournamentModel tournament)
    {
        NormalizeTournament(tournament);
        tournament.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColTournaments, tournament.Id, tournament);
    }

    public async Task<bool> JoinTournamentAsync(string tournamentId, TournamentParticipantModel participant)
    {
        var t = await GetTournamentAsync(tournamentId);
        if (t == null || t.Status == GameConstants.TournamentFinished || t.Status == GameConstants.TournamentCancelled) return false;
        if (t.Status == GameConstants.TournamentActive) return false;
        if (t.Participants.Any(p => p.Uid == participant.Uid)) return false;
        if (t.Participants.Count(p => p.Status != "left") >= t.MaxParticipants) return false;
        if (participant.IsAI && !t.AllowAI) return false;
        if (!participant.IsAI && !t.AllowHumans) return false;

        participant.JoinedAt = DateTime.UtcNow;
        participant.Status = "joined";
        participant.Seed = participant.Seed <= 0 ? t.Participants.Count + 1 : participant.Seed;
        t.Participants.Add(participant);
        return await UpdateTournamentAsync(t);
    }

    public async Task<bool> SetStatusAsync(string tournamentId, string status) =>
        await _db.UpdateFieldsAsync(FirebaseConstants.ColTournaments, tournamentId,
            new() { ["status"] = status, ["updatedAt"] = DateTime.UtcNow });

    public async Task<bool> StartTournamentAsync(string tournamentId)
    {
        var tournament = await GetTournamentAsync(tournamentId);
        if (tournament == null) return false;
        if (tournament.Status is GameConstants.TournamentActive or GameConstants.TournamentFinished or GameConstants.TournamentCancelled)
            return false;

        NormalizeTournament(tournament);

        var joined = tournament.Participants
            .Where(p => p.Status != "left")
            .OrderBy(p => p.Seed == 0 ? int.MaxValue : p.Seed)
            .ThenBy(p => p.JoinedAt)
            .ToList();

        if (IsOneVsOneTournament(tournament) &&
            joined.Count == 1 &&
            tournament.AllowAI &&
            (tournament.GameMode == GameConstants.ModeAI || tournament.GameMode == "mixed"))
        {
            var ai = CreateAiParticipant(joined.Count + 1);
            tournament.Participants.Add(ai);
            joined.Add(ai);
        }

        var minimumPlayers = IsOneVsOneTournament(tournament) ? 2 : 1;
        if (joined.Count < minimumPlayers) return false;

        tournament.Status = GameConstants.TournamentActive;
        tournament.StartDate = tournament.StartDate == default ? DateTime.UtcNow : tournament.StartDate;
        tournament.CurrentRound = tournament.CurrentRound <= 0 ? 1 : tournament.CurrentRound;

        if (!tournament.Rounds.Any())
        {
            tournament.Rounds.Add(CreateRound(tournament, joined, tournament.CurrentRound));
        }

        return await UpdateTournamentAsync(tournament);
    }

    public async Task<bool> DeleteTournamentAsync(string id) =>
        await _db.DeleteDocumentAsync(FirebaseConstants.ColTournaments, id);

    public async Task<bool> SetVisibilityAsync(string tournamentId, bool isVisible) =>
        await _db.UpdateFieldsAsync(FirebaseConstants.ColTournaments, tournamentId,
            new() { ["isVisible"] = isVisible, ["updatedAt"] = DateTime.UtcNow });

    private static void NormalizeTournament(TournamentModel tournament)
    {
        tournament.GamesIncluded = tournament.GamesIncluded
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        if (string.IsNullOrWhiteSpace(tournament.PrimaryGameId) && tournament.GamesIncluded.Count > 0)
            tournament.PrimaryGameId = tournament.GamesIncluded[0];

        if (!string.IsNullOrWhiteSpace(tournament.PrimaryGameId) && !tournament.GamesIncluded.Contains(tournament.PrimaryGameId))
            tournament.GamesIncluded.Insert(0, tournament.PrimaryGameId);

        if (tournament.GamesIncluded.Count == 0 && !string.IsNullOrWhiteSpace(tournament.PrimaryGameId))
            tournament.GamesIncluded.Add(tournament.PrimaryGameId);

        tournament.GameNames ??= new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(tournament.PrimaryGameId) &&
            !string.IsNullOrWhiteSpace(tournament.PrimaryGameName) &&
            !tournament.GameNames.ContainsKey(tournament.PrimaryGameId))
        {
            tournament.GameNames[tournament.PrimaryGameId] = tournament.PrimaryGameName;
        }

        if (tournament.EndDate == null)
            tournament.EndDate = (tournament.StartDate == default ? DateTime.UtcNow : tournament.StartDate).AddDays(7);

        if (tournament.MaxParticipants <= 0)
            tournament.MaxParticipants = IsOneVsOneTournament(tournament) ? 16 : 64;

        if (tournament.MaxAttempts <= 0)
            tournament.MaxAttempts = IsOneVsOneTournament(tournament) ? 1 : 3;

        if (string.IsNullOrWhiteSpace(tournament.Type))
            tournament.Type = IsOneVsOneTournament(tournament) ? "single_elimination" : "score_ranking";

        if (string.IsNullOrWhiteSpace(tournament.GameMode))
            tournament.GameMode = IsOneVsOneTournament(tournament) ? GameConstants.ModeLocalMultiplayer : "solo_score";

        if (!IsOneVsOneTournament(tournament))
        {
            var hasSoloScoreGames = GetTournamentGameIds(tournament).Any(IsSoloScoreGame);
            var hasOneVsOneGames = GetTournamentGameIds(tournament).Any(id => !IsSoloScoreGame(id));
            tournament.Type = "score_ranking";
            tournament.GameMode = hasSoloScoreGames && hasOneVsOneGames ? "mixed" : "solo_score";
            tournament.AllowAI = tournament.AllowAI && hasOneVsOneGames;
        }
    }

    private static TournamentRoundModel CreateRound(
        TournamentModel tournament,
        List<TournamentParticipantModel> participants,
        int roundNumber)
    {
        var round = new TournamentRoundModel { RoundNumber = roundNumber };

        if (!IsOneVsOneTournament(tournament))
        {
            var gameIds = GetTournamentGameIds(tournament);
            foreach (var player in participants)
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

        var versusGameIds = GetTournamentGameIds(tournament);
        var matchIndex = 0;
        for (var i = 0; i < participants.Count; i += 2)
        {
            var player1 = participants[i];
            var player2 = i + 1 < participants.Count ? participants[i + 1] : null;
            var gameId = versusGameIds[matchIndex % versusGameIds.Count];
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

        round.IsCompleted = round.Matches.All(m => m.IsCompleted);
        return round;
    }

    private static TournamentParticipantModel CreateAiParticipant(int seed)
    {
        var id = $"AI_{Guid.NewGuid():N}";
        return new TournamentParticipantModel
        {
            Uid = id,
            Username = "Roomi AI",
            Avatar = "avatar_robot",
            IsAI = true,
            Seed = seed,
            Status = "joined",
            JoinedAt = DateTime.UtcNow
        };
    }

    private static bool IsOneVsOneTournament(TournamentModel tournament)
    {
        if (tournament.GameMode is "solo_score" or "mixed" || tournament.Type == "score_ranking")
            return false;

        var gameIds = GetTournamentGameIds(tournament);
        return gameIds.Count > 0 && gameIds.All(id => !IsSoloScoreGame(id));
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

    private static bool IsSoloScoreGame(string gameId)
    {
        var key = (gameId ?? string.Empty).Replace("-", "_").ToLowerInvariant();
        return key is GameConstants.SlugFlappyBird or
            GameConstants.SlugMemorama or
            GameConstants.SlugWordSearch or
            GameConstants.SlugSudoku;
    }
}
