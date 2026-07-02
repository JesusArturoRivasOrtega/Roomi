using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Roomi.Enums;

namespace Roomi.Models;

public class Tournament
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("description")]
    public string Description { get; set; } = string.Empty;

    [JsonProperty("creatorUserId")]
    public string CreatorUserId { get; set; } = string.Empty;

    [JsonProperty("gameType")]
    [JsonConverter(typeof(StringEnumConverter))]
    public GameType GameType { get; set; }

    [JsonProperty("tournamentType")]
    [JsonConverter(typeof(StringEnumConverter))]
    public TournamentType TournamentType { get; set; } = TournamentType.SingleElimination;

    [JsonProperty("gameMode")]
    [JsonConverter(typeof(StringEnumConverter))]
    public GameMode GameMode { get; set; } = GameMode.HumanVsHuman;

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 16;

    [JsonProperty("currentPlayers")]
    public int CurrentPlayers { get; set; }

    [JsonProperty("status")]
    [JsonConverter(typeof(StringEnumConverter))]
    public TournamentStatus Status { get; set; } = TournamentStatus.Draft;

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("startAt")]
    public DateTime? StartAt { get; set; }

    [JsonProperty("endAt")]
    public DateTime? EndAt { get; set; }

    [JsonProperty("rules")]
    [JsonConverter(typeof(GameRuleSetJsonConverter))]
    public GameRuleSet Rules { get; set; } = new();

    [JsonProperty("players")]
    public List<TournamentPlayer> Players { get; set; } = new();

    [JsonProperty("rounds")]
    public List<TournamentRound> Rounds { get; set; } = new();

    [JsonProperty("matches")]
    public List<TournamentMatch> Matches { get; set; } = new();

    [JsonProperty("ranking")]
    public List<RankingEntry> Ranking { get; set; } = new();

    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}
