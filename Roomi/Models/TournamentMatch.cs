using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Roomi.Enums;

namespace Roomi.Models;

public class TournamentMatch
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("tournamentId")]
    public string TournamentId { get; set; } = string.Empty;

    [JsonProperty("roundNumber")]
    public int RoundNumber { get; set; } = 1;

    [JsonProperty("matchNumber")]
    public int MatchNumber { get; set; } = 1;

    [JsonProperty("gameType")]
    [JsonConverter(typeof(StringEnumConverter))]
    public GameType GameType { get; set; }

    [JsonProperty("player1Id")]
    public string Player1Id { get; set; } = string.Empty;

    [JsonProperty("player2Id")]
    public string? Player2Id { get; set; }

    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("loserId")]
    public string? LoserId { get; set; }

    [JsonProperty("status")]
    [JsonConverter(typeof(StringEnumConverter))]
    public MatchStatus Status { get; set; } = MatchStatus.Waiting;

    [JsonProperty("startedAt")]
    public DateTime? StartedAt { get; set; }

    [JsonProperty("finishedAt")]
    public DateTime? FinishedAt { get; set; }

    [JsonProperty("player1Score")]
    public int Player1Score { get; set; }

    [JsonProperty("player2Score")]
    public int Player2Score { get; set; }

    [JsonProperty("player1Time")]
    public int Player1Time { get; set; }

    [JsonProperty("player2Time")]
    public int Player2Time { get; set; }

    [JsonProperty("player1Errors")]
    public int Player1Errors { get; set; }

    [JsonProperty("player2Errors")]
    public int Player2Errors { get; set; }

    [JsonProperty("resultReason")]
    public string ResultReason { get; set; } = string.Empty;

    [JsonProperty("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();

    [JsonIgnore]
    public bool IsDraw => Status == MatchStatus.Finished && string.IsNullOrWhiteSpace(WinnerId);
}
