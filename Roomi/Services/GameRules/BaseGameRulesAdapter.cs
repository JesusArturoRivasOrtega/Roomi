using Roomi.Enums;
using Roomi.Models;

namespace Roomi.Services.GameRules;

public abstract class BaseGameRulesAdapter : IGameRulesAdapter
{
    public abstract GameType GameType { get; }
    public abstract bool IsRealTimeGame { get; }
    public abstract bool IsOneVsOne { get; }

    public virtual GameRuleSet GetDefaultRules() => new();

    public virtual Task<bool> ValidateResultAsync(TournamentMatch match, TournamentResult result)
    {
        var rules = GetDefaultRules();
        var playerBelongsToMatch =
            result.PlayerId == match.Player1Id ||
            (!string.IsNullOrWhiteSpace(match.Player2Id) && result.PlayerId == match.Player2Id);

        if (!playerBelongsToMatch) return Task.FromResult(false);
        if (match.Status is MatchStatus.Finished or MatchStatus.Cancelled) return Task.FromResult(false);
        if (result.Score < 0 || result.Score > rules.MaxScore) return Task.FromResult(false);
        if (rules.MaxAttempts > 0 && result.Attempts > rules.MaxAttempts) return Task.FromResult(false);
        if (rules.MinTimeSeconds > 0 && result.TimeUsed < rules.MinTimeSeconds) return Task.FromResult(false);
        if (rules.TimeLimitSeconds > 0 && result.TimeUsed > rules.TimeLimitSeconds + 10) return Task.FromResult(false);
        if (result.Errors < 0 || result.Moves < 0) return Task.FromResult(false);

        return Task.FromResult(true);
    }

    public virtual async Task<TournamentResult> CalculateResultAsync(TournamentMatch match)
    {
        var winnerId = await GetWinnerIdAsync(match);
        return new TournamentResult
        {
            Id = Guid.NewGuid().ToString("N"),
            TournamentId = match.TournamentId,
            MatchId = match.Id,
            GameType = match.GameType,
            PlayerId = winnerId ?? match.Player1Id,
            OpponentId = winnerId == match.Player1Id ? match.Player2Id : match.Player1Id,
            ResultStatus = winnerId == null ? PlayerResultStatus.Draw : PlayerResultStatus.Win,
            Score = await CalculateScoreAsync(match, winnerId ?? match.Player1Id),
            IsWinner = winnerId != null,
            IsDraw = winnerId == null,
            SubmittedAt = DateTime.UtcNow,
            IsValidated = true,
            ValidationReason = "Calculated by game rules adapter."
        };
    }

    public virtual Task<string?> GetWinnerIdAsync(TournamentMatch match)
    {
        if (!string.IsNullOrWhiteSpace(match.WinnerId)) return Task.FromResult<string?>(match.WinnerId);
        if (!IsOneVsOne) return Task.FromResult<string?>(match.Player1Id);

        if (match.Player1Score > match.Player2Score) return Task.FromResult<string?>(match.Player1Id);
        if (match.Player2Score > match.Player1Score) return Task.FromResult<string?>(match.Player2Id);

        if (match.Player1Time > 0 && match.Player2Time > 0)
        {
            if (match.Player1Time < match.Player2Time) return Task.FromResult<string?>(match.Player1Id);
            if (match.Player2Time < match.Player1Time) return Task.FromResult<string?>(match.Player2Id);
        }

        if (match.Player1Errors < match.Player2Errors) return Task.FromResult<string?>(match.Player1Id);
        if (match.Player2Errors < match.Player1Errors) return Task.FromResult(match.Player2Id);

        return Task.FromResult<string?>(null);
    }

    public virtual Task<int> CalculateScoreAsync(TournamentMatch match, string playerId)
    {
        var score = playerId == match.Player1Id ? match.Player1Score : match.Player2Score;
        return Task.FromResult(Math.Max(0, score));
    }

    public virtual Task<TournamentMatch> HandleDisconnectAsync(TournamentMatch match, string playerId)
    {
        match.Status = MatchStatus.Disconnected;
        match.ResultReason = "disconnect";
        match.Metadata["disconnectedPlayerId"] = playerId;
        match.Metadata["disconnectedAtUtc"] = DateTime.UtcNow.ToString("O");
        return Task.FromResult(match);
    }

    public virtual Task<TournamentMatch> HandleAbandonAsync(TournamentMatch match, string playerId)
    {
        var opponentId = playerId == match.Player1Id ? match.Player2Id : match.Player1Id;
        match.Status = MatchStatus.Finished;
        match.WinnerId = opponentId;
        match.LoserId = playerId;
        match.FinishedAt = DateTime.UtcNow;
        match.ResultReason = "abandon";
        match.Metadata["abandonedPlayerId"] = playerId;
        return Task.FromResult(match);
    }

    protected static int GetInt(IDictionary<string, string> metadata, string key, int fallback = 0)
    {
        return metadata.TryGetValue(key, out var value) && int.TryParse(value, out var parsed)
            ? parsed
            : fallback;
    }

    protected static bool GetBool(IDictionary<string, string> metadata, string key, bool fallback = false)
    {
        return metadata.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed)
            ? parsed
            : fallback;
    }

    protected static string? GetString(IDictionary<string, string> metadata, string key)
    {
        return metadata.TryGetValue(key, out var value) ? value : null;
    }
}
