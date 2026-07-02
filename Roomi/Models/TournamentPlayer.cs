using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Roomi.Enums;

namespace Roomi.Models;

public class TournamentPlayer
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("tournamentId")]
    public string TournamentId { get; set; } = string.Empty;

    [JsonProperty("userId")]
    public string UserId { get; set; } = string.Empty;

    [JsonProperty("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = string.Empty;

    [JsonProperty("isAI")]
    public bool IsAI { get; set; }

    [JsonProperty("seed")]
    public int Seed { get; set; }

    [JsonProperty("status")]
    [JsonConverter(typeof(StringEnumConverter))]
    public TournamentPlayerStatus Status { get; set; } = TournamentPlayerStatus.Joined;

    [JsonProperty("joinedAt")]
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("lastSeenAt")]
    public DateTime? LastSeenAt { get; set; }

    [JsonProperty("currentRound")]
    public int CurrentRound { get; set; } = 1;

    [JsonProperty("score")]
    public int Score { get; set; }

    [JsonProperty("wins")]
    public int Wins { get; set; }

    [JsonProperty("losses")]
    public int Losses { get; set; }

    [JsonProperty("draws")]
    public int Draws { get; set; }

    [JsonProperty("attempts")]
    public int Attempts { get; set; }

    [JsonProperty("totalTime")]
    public int TotalTime { get; set; }

    [JsonProperty("errors")]
    public int Errors { get; set; }

    [JsonProperty("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}
