using Newtonsoft.Json;

namespace Roomi.Data.Models;

public class GameResultModel
{
    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("isDraw")]
    public bool IsDraw { get; set; } = false;

    [JsonProperty("scores")]
    public Dictionary<string, int> Scores { get; set; } = new();

    [JsonProperty("durationSeconds")]
    public int DurationSeconds { get; set; } = 0;

    [JsonProperty("gameId")]
    public string GameId { get; set; } = string.Empty;

    [JsonProperty("mode")]
    public string Mode { get; set; } = "offline";

    [JsonProperty("tournamentId")]
    public string? TournamentId { get; set; }

    [JsonProperty("roomId")]
    public string? RoomId { get; set; }
}
