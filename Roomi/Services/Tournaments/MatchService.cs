using Roomi.Core.Services;
using Roomi.Enums;
using Roomi.Models;
using Roomi.Services.Firebase;
using Roomi.Services.GameRules;

namespace Roomi.Services.Tournaments;

public class MatchService : IMatchService
{
    private readonly IFirebaseTournamentRepository _repository;
    private readonly IGameRulesFactory _rulesFactory;
    private readonly IRankingService _rankingService;
    private readonly IAuthService _authService;

    public MatchService(
        IFirebaseTournamentRepository repository,
        IGameRulesFactory rulesFactory,
        IRankingService rankingService,
        IAuthService authService)
    {
        _repository = repository;
        _rulesFactory = rulesFactory;
        _rankingService = rankingService;
        _authService = authService;
    }

    public async Task<List<TournamentMatch>> GenerateMatchesAsync(Tournament tournament)
    {
        var players = tournament.Players
            .Where(player => player.Status != TournamentPlayerStatus.Left &&
                             player.Status != TournamentPlayerStatus.Eliminated)
            .OrderBy(player => player.Seed == 0 ? int.MaxValue : player.Seed)
            .ThenBy(player => player.JoinedAt)
            .ToList();

        var matches = await GenerateRoundMatchesAsync(tournament, players, 1);
        return matches;
    }

    public async Task<TournamentMatch?> StartMatchAsync(string tournamentId, string matchId)
    {
        var match = await _repository.GetMatchAsync(tournamentId, matchId);
        if (match == null) return null;
        if (match.Status is MatchStatus.Finished or MatchStatus.Cancelled) return null;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser == null || !IsParticipant(match, currentUser.Uid)) return null;

        match.Status = MatchStatus.InProgress;
        match.StartedAt ??= DateTime.UtcNow;
        await _repository.SaveMatchAsync(match);

        var adapter = _rulesFactory.GetAdapter(match.GameType);
        if (adapter.IsRealTimeGame)
        {
            await _repository.SaveGameSessionAsync(match.GameType, match.Id, new Dictionary<string, string>
            {
                ["matchId"] = match.Id,
                ["tournamentId"] = match.TournamentId,
                ["status"] = match.Status.ToString(),
                ["player1Id"] = match.Player1Id,
                ["player2Id"] = match.Player2Id ?? string.Empty,
                ["startedAtUtc"] = match.StartedAt.Value.ToString("O")
            });
        }

        return match;
    }

    public async Task<TournamentMatch?> SubmitResultAsync(TournamentResult result)
    {
        var tournament = await _repository.GetTournamentAsync(result.TournamentId);
        if (tournament == null || tournament.Status != TournamentStatus.Active) return null;

        var match = await _repository.GetMatchAsync(result.TournamentId, result.MatchId);
        if (match == null || match.Status == MatchStatus.Cancelled) return null;

        var adapter = _rulesFactory.GetAdapter(match.GameType);
        if (adapter.IsOneVsOne && match.Status == MatchStatus.Finished) return null;

        var currentUser = await _authService.GetCurrentUserAsync();
        if (currentUser?.Uid != result.PlayerId) return null;

        if (!IsParticipant(match, result.PlayerId)) return null;
        if (result.GameType != match.GameType) result.GameType = match.GameType;

        var tournamentResults = await _repository.GetResultsAsync(result.TournamentId);
        var playerAttempts = tournamentResults.Count(existing =>
            existing.PlayerId == result.PlayerId &&
            existing.GameType == result.GameType &&
            existing.IsValidated);
        if (tournament.Rules.MaxAttempts > 0 && playerAttempts >= tournament.Rules.MaxAttempts) return null;

        var nextAttemptNumber = playerAttempts + 1;
        if (result.Attempts <= playerAttempts)
        {
            result.Attempts = nextAttemptNumber;
        }

        var resultId = string.IsNullOrWhiteSpace(result.Id)
            ? $"{result.MatchId}_{result.PlayerId}_{Math.Max(1, result.Attempts)}"
            : result.Id;
        if (await _repository.GetResultAsync(result.TournamentId, resultId) != null) return null;

        var isValid = await adapter.ValidateResultAsync(match, result);
        if (!isValid) return null;

        result.Id = resultId;
        result.OpponentId ??= result.PlayerId == match.Player1Id ? match.Player2Id : match.Player1Id;
        result.SubmittedAt = DateTime.UtcNow;
        result.IsValidated = true;
        result.ValidationReason = "Validated by client tournament rules adapter.";

        ApplyResultToMatch(match, result);
        await _repository.SaveResultAsync(result);

        if (result.ResultStatus == PlayerResultStatus.Abandoned)
        {
            match = await adapter.HandleAbandonAsync(match, result.PlayerId);
            await _repository.SaveMatchAsync(match);
            await ApplyOneVsOneRankingAsync(match);
            await AdvanceTournamentIfNeededAsync(match);
            return match;
        }

        if (result.ResultStatus == PlayerResultStatus.Disconnected)
        {
            match = await adapter.HandleDisconnectAsync(match, result.PlayerId);
            await _repository.SaveMatchAsync(match);
            return match;
        }

        if (!adapter.IsOneVsOne)
        {
            var maxAttempts = Math.Max(1, tournament.Rules.MaxAttempts);
            var isFinalAttempt = result.Attempts >= maxAttempts || IsFinalAttempt(result);
            match.Status = isFinalAttempt ? MatchStatus.Finished : MatchStatus.InProgress;
            match.WinnerId = result.PlayerId;
            match.FinishedAt = isFinalAttempt ? DateTime.UtcNow : null;
            await _repository.SaveMatchAsync(match);
            await _rankingService.UpdateRankingAsync(result.TournamentId, result);
            if (isFinalAttempt)
            {
                await AdvanceTournamentIfNeededAsync(match);
            }
            return match;
        }

        if (IsFinalOneVsOneResult(result))
        {
            match.Status = MatchStatus.Finished;
            match.FinishedAt = DateTime.UtcNow;

            if (result.IsDraw || result.ResultStatus == PlayerResultStatus.Draw)
            {
                match.WinnerId = null;
                match.LoserId = null;
                match.ResultReason = "draw";
            }
            else if (result.IsWinner || result.ResultStatus == PlayerResultStatus.Win)
            {
                match.WinnerId = result.PlayerId;
                match.LoserId = result.OpponentId;
            }
            else if (result.ResultStatus == PlayerResultStatus.Lose && !string.IsNullOrWhiteSpace(result.OpponentId))
            {
                match.WinnerId = result.OpponentId;
                match.LoserId = result.PlayerId;
            }

            await _repository.SaveMatchAsync(match);
            await ApplyOneVsOneRankingAsync(match);
            await AdvanceTournamentIfNeededAsync(match);
            return match;
        }

        match.Status = match.Status == MatchStatus.Waiting ? MatchStatus.Ready : match.Status;
        await _repository.SaveMatchAsync(match);
        return match;
    }

    public async Task<TournamentMatch?> FinishMatchAsync(string tournamentId, string matchId)
    {
        var match = await _repository.GetMatchAsync(tournamentId, matchId);
        if (match == null) return null;
        if (match.Status == MatchStatus.Finished) return match;

        var adapter = _rulesFactory.GetAdapter(match.GameType);
        match.WinnerId = await adapter.GetWinnerIdAsync(match);
        match.LoserId = GetLoserId(match);
        match.Status = MatchStatus.Finished;
        match.FinishedAt = DateTime.UtcNow;

        await _repository.SaveMatchAsync(match);

        if (adapter.IsOneVsOne)
        {
            await ApplyOneVsOneRankingAsync(match);
        }
        else
        {
            var result = await adapter.CalculateResultAsync(match);
            result.PlayerId = match.Player1Id;
            result.Score = await adapter.CalculateScoreAsync(match, match.Player1Id);
            result.IsWinner = true;
            result.IsValidated = true;
            await _repository.SaveResultAsync(result);
            await _rankingService.UpdateRankingAsync(match.TournamentId, result);
        }

        await AdvanceTournamentIfNeededAsync(match);
        return match;
    }

    public async Task<TournamentMatch?> HandlePlayerDisconnectAsync(
        string tournamentId,
        string matchId,
        string playerId)
    {
        var match = await _repository.GetMatchAsync(tournamentId, matchId);
        if (match == null) return null;
        if (!IsParticipant(match, playerId)) return null;

        var adapter = _rulesFactory.GetAdapter(match.GameType);
        match = await adapter.HandleDisconnectAsync(match, playerId);
        await _repository.SaveMatchAsync(match);
        await _repository.SaveGameSessionAsync(match.GameType, match.Id, new Dictionary<string, string>
        {
            ["status"] = match.Status.ToString(),
            ["disconnectedPlayerId"] = playerId,
            ["disconnectedAtUtc"] = DateTime.UtcNow.ToString("O")
        });
        return match;
    }

    public async Task<TournamentMatch?> HandlePlayerAbandonAsync(
        string tournamentId,
        string matchId,
        string playerId)
    {
        var match = await _repository.GetMatchAsync(tournamentId, matchId);
        if (match == null) return null;
        if (!IsParticipant(match, playerId)) return null;

        var adapter = _rulesFactory.GetAdapter(match.GameType);
        match = await adapter.HandleAbandonAsync(match, playerId);
        await _repository.SaveMatchAsync(match);
        await ApplyOneVsOneRankingAsync(match);
        await AdvanceTournamentIfNeededAsync(match);
        return match;
    }

    public Task<TournamentMatch?> GetMatchByIdAsync(string tournamentId, string matchId) =>
        _repository.GetMatchAsync(tournamentId, matchId);

    public Task<List<TournamentMatch>> GetMatchesByTournamentAsync(string tournamentId) =>
        _repository.GetMatchesAsync(tournamentId);

    private async Task<List<TournamentMatch>> GenerateRoundMatchesAsync(
        Tournament tournament,
        List<TournamentPlayer> players,
        int roundNumber)
    {
        var adapter = _rulesFactory.GetAdapter(tournament.GameType);
        var matches = new List<TournamentMatch>();

        if (!adapter.IsOneVsOne)
        {
            for (var i = 0; i < players.Count; i++)
            {
                var match = new TournamentMatch
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TournamentId = tournament.Id,
                    RoundNumber = roundNumber,
                    MatchNumber = i + 1,
                    GameType = tournament.GameType,
                    Player1Id = players[i].UserId,
                    Status = MatchStatus.Ready
                };
                matches.Add(match);
                await _repository.SaveMatchAsync(match);
            }

            return matches;
        }

        for (var i = 0; i < players.Count; i += 2)
        {
            var player1 = players[i];
            var player2 = i + 1 < players.Count ? players[i + 1] : null;
            var match = new TournamentMatch
            {
                Id = Guid.NewGuid().ToString("N"),
                TournamentId = tournament.Id,
                RoundNumber = roundNumber,
                MatchNumber = matches.Count + 1,
                GameType = tournament.GameType,
                Player1Id = player1.UserId,
                Player2Id = player2?.UserId,
                Status = player2 == null ? MatchStatus.Finished : MatchStatus.Ready,
                WinnerId = player2 == null ? player1.UserId : null,
                FinishedAt = player2 == null ? DateTime.UtcNow : null,
                ResultReason = player2 == null ? "bye" : string.Empty
            };
            matches.Add(match);
            await _repository.SaveMatchAsync(match);
        }

        return matches;
    }

    private async Task ApplyOneVsOneRankingAsync(TournamentMatch match)
    {
        var adapter = _rulesFactory.GetAdapter(match.GameType);
        var participants = new[] { match.Player1Id, match.Player2Id }
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct()
            .ToList();

        foreach (var playerId in participants)
        {
            var isWinner = match.WinnerId == playerId;
            var isDraw = string.IsNullOrWhiteSpace(match.WinnerId);
            var result = new TournamentResult
            {
                Id = $"{match.Id}_{playerId}_final",
                TournamentId = match.TournamentId,
                MatchId = match.Id,
                GameType = match.GameType,
                PlayerId = playerId,
                OpponentId = participants.FirstOrDefault(id => id != playerId),
                ResultStatus = isDraw
                    ? PlayerResultStatus.Draw
                    : isWinner
                        ? PlayerResultStatus.Win
                        : PlayerResultStatus.Lose,
                Score = await adapter.CalculateScoreAsync(match, playerId),
                TimeUsed = playerId == match.Player1Id ? match.Player1Time : match.Player2Time,
                Errors = playerId == match.Player1Id ? match.Player1Errors : match.Player2Errors,
                IsWinner = isWinner,
                IsDraw = isDraw,
                SubmittedAt = DateTime.UtcNow,
                IsValidated = true,
                ValidationReason = "Final match outcome generated by MatchService."
            };

            await _repository.SaveResultAsync(result);
            await _rankingService.UpdateRankingAsync(match.TournamentId, result);
        }
    }

    private async Task AdvanceTournamentIfNeededAsync(TournamentMatch completedMatch)
    {
        var tournament = await _repository.GetTournamentAsync(completedMatch.TournamentId);
        if (tournament == null || tournament.Status != TournamentStatus.Active) return;

        var adapter = _rulesFactory.GetAdapter(tournament.GameType);
        var matches = await _repository.GetMatchesAsync(tournament.Id);
        var roundMatches = matches
            .Where(match => match.RoundNumber == completedMatch.RoundNumber)
            .OrderBy(match => match.MatchNumber)
            .ToList();

        if (roundMatches.Any(match => match.Status != MatchStatus.Finished && match.Status != MatchStatus.Cancelled))
        {
            return;
        }

        if (!adapter.IsOneVsOne || tournament.TournamentType == TournamentType.ScoreRanking)
        {
            var ranking = await _rankingService.CalculateRankingAsync(tournament.Id);
            tournament.Ranking = ranking;
            tournament.WinnerId = ranking.FirstOrDefault()?.PlayerId;
            tournament.Status = TournamentStatus.Finished;
            tournament.EndAt = DateTime.UtcNow;
            await _repository.UpdateTournamentAsync(tournament);
            return;
        }

        var drawMatches = roundMatches
            .Where(match => string.IsNullOrWhiteSpace(match.WinnerId) && match.Player2Id != null)
            .ToList();
        if (drawMatches.Count > 0)
        {
            await CreateTieBreakerMatchesAsync(tournament, drawMatches);
            return;
        }

        var winners = roundMatches
            .Where(match => !string.IsNullOrWhiteSpace(match.WinnerId))
            .Select(match => match.WinnerId!)
            .Distinct()
            .ToList();

        if (winners.Count <= 1)
        {
            tournament.WinnerId = winners.FirstOrDefault();
            tournament.Ranking = await _rankingService.CalculateRankingAsync(tournament.Id);
            tournament.Status = TournamentStatus.Finished;
            tournament.EndAt = DateTime.UtcNow;
            await _repository.UpdateTournamentAsync(tournament);
            return;
        }

        var nextRoundNumber = completedMatch.RoundNumber + 1;
        if (matches.Any(match => match.RoundNumber == nextRoundNumber)) return;

        var players = await _repository.GetPlayersAsync(tournament.Id);
        var nextPlayers = winners
            .Select(winnerId => players.FirstOrDefault(player => player.UserId == winnerId))
            .Where(player => player != null)
            .Select(player => player!)
            .ToList();

        var nextMatches = await GenerateRoundMatchesAsync(tournament, nextPlayers, nextRoundNumber);
        tournament.Matches = matches.Concat(nextMatches).ToList();
        tournament.Rounds.Add(new TournamentRound
        {
            RoundNumber = nextRoundNumber,
            MatchIds = nextMatches.Select(match => match.Id).ToList(),
            CreatedAt = DateTime.UtcNow
        });

        await _repository.UpdateTournamentAsync(tournament);
    }

    private async Task CreateTieBreakerMatchesAsync(Tournament tournament, List<TournamentMatch> drawMatches)
    {
        var existingMatches = await _repository.GetMatchesAsync(tournament.Id);
        var newMatches = new List<TournamentMatch>();

        foreach (var drawMatch in drawMatches)
        {
            if (existingMatches.Any(match =>
                    match.Metadata.TryGetValue("tieBreakerFor", out var parentId) &&
                    parentId == drawMatch.Id))
            {
                continue;
            }

            var tieBreaker = new TournamentMatch
            {
                Id = Guid.NewGuid().ToString("N"),
                TournamentId = tournament.Id,
                RoundNumber = drawMatch.RoundNumber,
                MatchNumber = existingMatches.Count(match => match.RoundNumber == drawMatch.RoundNumber) + newMatches.Count + 1,
                GameType = tournament.GameType,
                Player1Id = drawMatch.Player1Id,
                Player2Id = drawMatch.Player2Id,
                Status = MatchStatus.Ready,
                ResultReason = "tie_breaker",
                Metadata = { ["tieBreakerFor"] = drawMatch.Id }
            };

            newMatches.Add(tieBreaker);
            await _repository.SaveMatchAsync(tieBreaker);
        }

        if (newMatches.Count == 0) return;

        tournament.Matches = existingMatches.Concat(newMatches).ToList();
        var round = tournament.Rounds.FirstOrDefault(r => r.RoundNumber == drawMatches[0].RoundNumber);
        if (round == null)
        {
            tournament.Rounds.Add(new TournamentRound
            {
                RoundNumber = drawMatches[0].RoundNumber,
                MatchIds = newMatches.Select(match => match.Id).ToList(),
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            round.MatchIds.AddRange(newMatches.Select(match => match.Id));
        }

        await _repository.UpdateTournamentAsync(tournament);
    }

    private static void ApplyResultToMatch(TournamentMatch match, TournamentResult result)
    {
        if (result.PlayerId == match.Player1Id)
        {
            match.Player1Score = result.Score;
            match.Player1Time = result.TimeUsed;
            match.Player1Errors = result.Errors;
        }
        else
        {
            match.Player2Score = result.Score;
            match.Player2Time = result.TimeUsed;
            match.Player2Errors = result.Errors;
        }

        foreach (var item in result.Metadata)
        {
            match.Metadata[item.Key] = item.Value;
        }
    }

    private static bool IsParticipant(TournamentMatch match, string playerId) =>
        match.Player1Id == playerId || match.Player2Id == playerId;

    private static bool IsFinalOneVsOneResult(TournamentResult result) =>
        result.IsWinner ||
        result.IsDraw ||
        result.ResultStatus is PlayerResultStatus.Win or PlayerResultStatus.Lose or PlayerResultStatus.Draw ||
        (result.Metadata.TryGetValue("final", out var finalValue) &&
         bool.TryParse(finalValue, out var isFinal) &&
         isFinal);

    private static bool IsFinalAttempt(TournamentResult result) =>
        result.Metadata.TryGetValue("finalAttempt", out var finalAttemptValue) &&
        bool.TryParse(finalAttemptValue, out var isFinalAttempt) &&
        isFinalAttempt;

    private static string? GetLoserId(TournamentMatch match)
    {
        if (string.IsNullOrWhiteSpace(match.WinnerId)) return null;
        if (match.WinnerId == match.Player1Id) return match.Player2Id;
        return match.Player1Id;
    }
}
