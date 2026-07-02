using Roomi.Enums;
using Roomi.Models;
using Roomi.Services.Firebase;

namespace Roomi.Services.Tournaments;

public class RankingService : IRankingService
{
    private readonly IFirebaseTournamentRepository _repository;

    public RankingService(IFirebaseTournamentRepository repository)
    {
        _repository = repository;
    }

    public async Task UpdateRankingAsync(string tournamentId, TournamentResult result)
    {
        if (!result.IsValidated) return;

        var tournament = await _repository.GetTournamentAsync(tournamentId);
        if (tournament == null) return;

        var players = await _repository.GetPlayersAsync(tournamentId);
        var player = players.FirstOrDefault(p => p.UserId == result.PlayerId);
        var ranking = await _repository.GetRankingAsync(tournamentId);

        var entry = ranking.FirstOrDefault(r => r.PlayerId == result.PlayerId);
        if (entry == null)
        {
            entry = new RankingEntry
            {
                Id = result.PlayerId,
                TournamentId = tournamentId,
                PlayerId = result.PlayerId,
                DisplayName = player?.DisplayName ?? result.PlayerId,
                Avatar = player?.Avatar ?? string.Empty
            };
        }

        entry.Attempts += Math.Max(1, result.Attempts);
        entry.TotalTime += Math.Max(0, result.TimeUsed);
        entry.Errors += Math.Max(0, result.Errors);

        if (result.ResultStatus == PlayerResultStatus.Win || result.IsWinner) entry.Wins++;
        if (result.ResultStatus == PlayerResultStatus.Lose) entry.Losses++;
        if (result.ResultStatus == PlayerResultStatus.Draw || result.IsDraw) entry.Draws++;

        if (tournament.TournamentType == TournamentType.ScoreRanking || !HasOpponent(result))
        {
            entry.Score = Math.Max(entry.Score, result.Score);
            entry.TieBreakerValue = result.TimeUsed;
        }
        else
        {
            entry.Score += result.Score + GetOutcomePoints(result);
            entry.TieBreakerValue = entry.TotalTime;
        }

        await _repository.SaveRankingEntryAsync(entry);
        await CalculateRankingAsync(tournamentId);
    }

    public Task<List<RankingEntry>> GetRankingAsync(string tournamentId) =>
        _repository.GetRankingAsync(tournamentId);

    public async Task<List<RankingEntry>> CalculateRankingAsync(string tournamentId)
    {
        var ranking = await _repository.GetRankingAsync(tournamentId);
        var ordered = ranking
            .OrderByDescending(entry => entry.Score)
            .ThenByDescending(entry => entry.Wins)
            .ThenByDescending(entry => entry.Draws)
            .ThenBy(entry => entry.TotalTime == 0 ? int.MaxValue : entry.TotalTime)
            .ThenBy(entry => entry.Errors)
            .ThenBy(entry => entry.Attempts)
            .ThenBy(entry => entry.DisplayName)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Position = i + 1;
            await _repository.SaveRankingEntryAsync(ordered[i]);
        }

        return ordered;
    }

    public Task<RankingEntry?> ResolveTieBreakerAsync(
        string tournamentId,
        RankingEntry first,
        RankingEntry second)
    {
        RankingEntry? winner;

        if (first.Score != second.Score)
        {
            winner = first.Score > second.Score ? first : second;
        }
        else if (first.Wins != second.Wins)
        {
            winner = first.Wins > second.Wins ? first : second;
        }
        else if (first.TotalTime != second.TotalTime)
        {
            winner = first.TotalTime < second.TotalTime ? first : second;
        }
        else if (first.Errors != second.Errors)
        {
            winner = first.Errors < second.Errors ? first : second;
        }
        else
        {
            winner = null;
        }

        return Task.FromResult(winner);
    }

    private static bool HasOpponent(TournamentResult result) =>
        !string.IsNullOrWhiteSpace(result.OpponentId);

    private static int GetOutcomePoints(TournamentResult result)
    {
        if (result.ResultStatus == PlayerResultStatus.Win || result.IsWinner) return 3;
        if (result.ResultStatus == PlayerResultStatus.Draw || result.IsDraw) return 1;
        return 0;
    }
}
