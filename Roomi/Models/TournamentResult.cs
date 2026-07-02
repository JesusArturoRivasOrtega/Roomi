using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Roomi.Enums;

namespace Roomi.Models;

public class TournamentResult
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("tournamentId")]
    public string TournamentId { get; set; } = string.Empty;

    [JsonProperty("matchId")]
    public string MatchId { get; set; } = string.Empty;

    [JsonProperty("gameType")]
    [JsonConverter(typeof(StringEnumConverter))]
    public GameType GameType { get; set; }

    [JsonProperty("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonProperty("opponentId")]
    public string? OpponentId { get; set; }

    [JsonProperty("resultStatus")]
    [JsonConverter(typeof(StringEnumConverter))]
    public PlayerResultStatus ResultStatus { get; set; } = PlayerResultStatus.Completed;

    [JsonProperty("score")]
    public int Score { get; set; }

    [JsonProperty("timeUsed")]
    public int TimeUsed { get; set; }

    [JsonProperty("moves")]
    public int Moves { get; set; }

    [JsonProperty("errors")]
    public int Errors { get; set; }

    [JsonProperty("attempts")]
    public int Attempts { get; set; } = 1;

    [JsonProperty("isWinner")]
    public bool IsWinner { get; set; }

    [JsonProperty("isDraw")]
    public bool IsDraw { get; set; }

    [JsonProperty("submittedAt")]
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("isValidated")]
    public bool IsValidated { get; set; }

    [JsonProperty("validationReason")]
    public string ValidationReason { get; set; } = string.Empty;

    [JsonProperty("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}
