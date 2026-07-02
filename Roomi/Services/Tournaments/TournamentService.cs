using Roomi.Core.Services;
using Roomi.Enums;
using Roomi.Models;
using Roomi.Services.Firebase;
using Roomi.Services.GameRules;

namespace Roomi.Services.Tournaments;

public class TournamentService : ITournamentService
{
    private readonly IFirebaseTournamentRepository _repository;
    private readonly IGameRulesFactory _rulesFactory;
    private readonly IMatchService _matchService;
    private readonly IAuthService _authService;

    public TournamentService(
        IFirebaseTournamentRepository repository,
        IGameRulesFactory rulesFactory,
        IMatchService matchService,
        IAuthService authService)
    {
        _repository = repository;
        _rulesFactory = rulesFactory;
        _matchService = matchService;
        _authService = authService;
    }

    public async Task<Tournament> CreateTournamentAsync(Tournament tournament)
    {
        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser == null && string.IsNullOrWhiteSpace(tournament.CreatorUserId))
        {
            throw new InvalidOperationException("A tournament requires an authenticated creator.");
        }

        var adapter = _rulesFactory.GetAdapter(tournament.GameType);
        tournament.Id = string.IsNullOrWhiteSpace(tournament.Id)
            ? Guid.NewGuid().ToString("N")
            : tournament.Id;
        tournament.CreatorUserId = string.IsNullOrWhiteSpace(tournament.CreatorUserId)
            ? currentUser!.Uid
            : tournament.CreatorUserId;
        tournament.CreatedAt = DateTime.UtcNow;
        tournament.Status = tournament.Status == default ? TournamentStatus.Draft : tournament.Status;
        tournament.Rules = MergeRules(adapter.GetDefaultRules(), tournament.Rules);
        tournament.MaxPlayers = tournament.MaxPlayers <= 0 ? tournament.Rules.MaxPlayers : tournament.MaxPlayers;

        if (currentUser != null && tournament.Players.All(player => player.UserId != currentUser.Uid))
        {
            tournament.Players.Add(new TournamentPlayer
            {
                Id = currentUser.Uid,
                TournamentId = tournament.Id,
                UserId = currentUser.Uid,
                DisplayName = currentUser.Username,
                Avatar = currentUser.Avatar,
                Seed = 1,
                Status = TournamentPlayerStatus.Joined,
                JoinedAt = DateTime.UtcNow
            });
        }

        tournament.CurrentPlayers = tournament.Players.Count(player => !player.IsAI);

        var saved = await _repository.SaveTournamentAsync(tournament);
        if (!saved)
        {
            throw new InvalidOperationException("Firebase rejected the tournament write.");
        }

        return tournament;
    }

    public async Task<bool> JoinTournamentAsync(string tournamentId, TournamentPlayer player)
    {
        var tournament = await _repository.GetTournamentAsync(tournamentId);
        if (tournament == null) return false;
        if (tournament.Status is TournamentStatus.Finished or TournamentStatus.Cancelled or TournamentStatus.Active) return false;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (!player.IsAI && currentUser?.Uid != player.UserId) return false;
        if (player.IsAI && !tournament.Rules.AllowAI) return false;
        if (!player.IsAI && !tournament.Rules.AllowHumans) return false;

        var players = await _repository.GetPlayersAsync(tournamentId);
        if (players.Any(existing => existing.UserId == player.UserId)) return false;
        if (players.Count(existing => !existing.IsAI && existing.Status != TournamentPlayerStatus.Left) >= tournament.MaxPlayers) return false;

        player.Id = string.IsNullOrWhiteSpace(player.Id) ? player.UserId : player.Id;
        player.TournamentId = tournamentId;
        player.JoinedAt = DateTime.UtcNow;
        player.Seed = player.Seed <= 0 ? players.Count + 1 : player.Seed;

        var saved = await _repository.SavePlayerAsync(player);
        if (!saved) return false;

        tournament.Players = players.Append(player).ToList();
        tournament.CurrentPlayers = tournament.Players.Count(p => !p.IsAI && p.Status != TournamentPlayerStatus.Left);
        tournament.Status = TournamentStatus.Waiting;
        return await _repository.UpdateTournamentAsync(tournament);
    }

    public async Task<bool> LeaveTournamentAsync(string tournamentId, string playerId)
    {
        var tournament = await _repository.GetTournamentAsync(tournamentId);
        if (tournament == null) return false;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser?.Uid != playerId) return false;
        if (tournament.Status is TournamentStatus.Finished or TournamentStatus.Cancelled) return false;

        var player = await _repository.GetPlayerAsync(tournamentId, playerId);
        if (player == null) return false;

        if (tournament.Status == TournamentStatus.Active)
        {
            player.Status = TournamentPlayerStatus.Left;
            await _repository.SavePlayerAsync(player);
        }
        else
        {
            await _repository.DeletePlayerAsync(tournamentId, playerId);
        }

        tournament.Players = await _repository.GetPlayersAsync(tournamentId);
        tournament.CurrentPlayers = tournament.Players.Count(p => !p.IsAI && p.Status != TournamentPlayerStatus.Left);
        return await _repository.UpdateTournamentAsync(tournament);
    }

    public async Task<bool> StartTournamentAsync(string tournamentId)
    {
        var tournament = await _repository.GetTournamentAsync(tournamentId);
        if (tournament == null) return false;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser?.Uid != tournament.CreatorUserId) return false;
        if (tournament.Status is TournamentStatus.Active or TournamentStatus.Finished or TournamentStatus.Cancelled) return false;

        tournament.Players = await _repository.GetPlayersAsync(tournamentId);
        if (tournament.Players.Count == 0 && currentUser != null)
        {
            tournament.Players.Add(new TournamentPlayer
            {
                Id = currentUser.Uid,
                TournamentId = tournament.Id,
                UserId = currentUser.Uid,
                DisplayName = currentUser.Username,
                Avatar = currentUser.Avatar,
                Seed = 1
            });
            await _repository.SavePlayerAsync(tournament.Players[0]);
        }

        var adapter = _rulesFactory.GetAdapter(tournament.GameType);
        if (adapter.IsOneVsOne && tournament.GameMode == GameMode.HumanVsAI && tournament.Players.Count == 1)
        {
            var aiPlayer = CreateAiPlayer(tournament);
            tournament.Players.Add(aiPlayer);
            await _repository.SavePlayerAsync(aiPlayer);
        }

        var minimumPlayers = adapter.IsOneVsOne ? 2 : 1;
        if (tournament.Players.Count(player => player.Status != TournamentPlayerStatus.Left) < minimumPlayers)
        {
            return false;
        }

        tournament.Status = TournamentStatus.Active;
        tournament.StartAt = DateTime.UtcNow;
        tournament.CurrentPlayers = tournament.Players.Count(player => !player.IsAI);
        tournament.Matches = await _matchService.GenerateMatchesAsync(tournament);
        tournament.Rounds =
        [
            new TournamentRound
            {
                RoundNumber = 1,
                MatchIds = tournament.Matches.Select(match => match.Id).ToList(),
                CreatedAt = DateTime.UtcNow
            }
        ];

        foreach (var player in tournament.Players)
        {
            await _repository.SaveRankingEntryAsync(new RankingEntry
            {
                Id = player.UserId,
                TournamentId = tournament.Id,
                PlayerId = player.UserId,
                DisplayName = player.DisplayName,
                Avatar = player.Avatar
            });
        }

        return await _repository.UpdateTournamentAsync(tournament);
    }

    public Task<Tournament?> GetTournamentByIdAsync(string tournamentId) =>
        _repository.GetTournamentAsync(tournamentId);

    public Task<List<Tournament>> GetAvailableTournamentsAsync() =>
        _repository.GetAvailableTournamentsAsync();

    public Task<List<Tournament>> GetUserTournamentsAsync(string userId) =>
        _repository.GetUserTournamentsAsync(userId);

    public async Task<bool> CancelTournamentAsync(string tournamentId)
    {
        var tournament = await _repository.GetTournamentAsync(tournamentId);
        if (tournament == null) return false;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser?.Uid != tournament.CreatorUserId) return false;

        tournament.Status = TournamentStatus.Cancelled;
        tournament.EndAt = DateTime.UtcNow;
        return await _repository.UpdateTournamentAsync(tournament);
    }

    private static TournamentPlayer CreateAiPlayer(Tournament tournament)
    {
        var id = $"AI_{Guid.NewGuid():N}";
        return new TournamentPlayer
        {
            Id = id,
            TournamentId = tournament.Id,
            UserId = id,
            DisplayName = "Roomi AI",
            Avatar = "avatar_robot",
            IsAI = true,
            Seed = tournament.Players.Count + 1,
            Status = TournamentPlayerStatus.Joined,
            JoinedAt = DateTime.UtcNow
        };
    }

    private static GameRuleSet MergeRules(GameRuleSet defaults, GameRuleSet incoming)
    {
        return new GameRuleSet
        {
            TimeLimitSeconds = incoming.TimeLimitSeconds > 0 ? incoming.TimeLimitSeconds : defaults.TimeLimitSeconds,
            TurnTimeLimitSeconds = incoming.TurnTimeLimitSeconds > 0 ? incoming.TurnTimeLimitSeconds : defaults.TurnTimeLimitSeconds,
            MaxAttempts = incoming.MaxAttempts > 0 ? incoming.MaxAttempts : defaults.MaxAttempts,
            BestOf = incoming.BestOf > 0 ? incoming.BestOf : defaults.BestOf,
            MaxPlayers = incoming.MaxPlayers > 0 ? incoming.MaxPlayers : defaults.MaxPlayers,
            ScoreMode = string.IsNullOrWhiteSpace(incoming.ScoreMode) ? defaults.ScoreMode : incoming.ScoreMode,
            TieBreaker = string.IsNullOrWhiteSpace(incoming.TieBreaker) ? defaults.TieBreaker : incoming.TieBreaker,
            AllowAI = incoming.AllowAI || defaults.AllowAI,
            AllowHumans = incoming.AllowHumans || defaults.AllowHumans,
            Difficulty = string.IsNullOrWhiteSpace(incoming.Difficulty) ? defaults.Difficulty : incoming.Difficulty,
            MinTimeSeconds = incoming.MinTimeSeconds > 0 ? incoming.MinTimeSeconds : defaults.MinTimeSeconds,
            MaxScore = incoming.MaxScore > 0 ? incoming.MaxScore : defaults.MaxScore,
            ReconnectTimeoutSeconds = incoming.ReconnectTimeoutSeconds > 0
                ? incoming.ReconnectTimeoutSeconds
                : defaults.ReconnectTimeoutSeconds,
            CustomRules = defaults.CustomRules
                .Concat(incoming.CustomRules)
                .GroupBy(rule => rule.Key)
                .ToDictionary(group => group.Key, group => group.Last().Value)
        };
    }
}
