using Newtonsoft.Json;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;

namespace Roomi.Data.Models;

public class MatchModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("gameId")]
    public string GameId { get; set; } = string.Empty;

    [JsonProperty("gameName")]
    public string GameName { get; set; } = string.Empty;

    [JsonProperty("mode")]
    public string Mode { get; set; } = "offline";

    [JsonProperty("roomId")]
    public string? RoomId { get; set; }

    [JsonProperty("tournamentId")]
    public string? TournamentId { get; set; }

    [JsonProperty("players")]
    public List<MatchPlayerModel> Players { get; set; } = new();

    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("status")]
    public string Status { get; set; } = "finished";

    [JsonProperty("durationSeconds")]
    public int DurationSeconds { get; set; } = 0;

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("finishedAt")]
    public DateTime FinishedAt { get; set; } = DateTime.UtcNow;

    public MatchPlayerModel? Winner =>
        Players.FirstOrDefault(p => p.Uid == WinnerId);

    public bool IsDraw => WinnerId == null && Status == "finished";

    public DateTime PlayedAt => FinishedAt == default ? CreatedAt : FinishedAt;

    public string ModeDisplay => DisplayTextHelper.GameMode(Mode);

    public string StatusDisplay => DisplayTextHelper.MatchStatus(Status);

    public string Result
    {
        get
        {
            if (IsDraw) return "Empate";
            var winner = Winner;
            return winner != null ? $"Ganó {winner.Username}" : StatusDisplay;
        }
    }
}

public class MatchPlayerModel
{
    [JsonProperty("uid")]
    public string Uid { get; set; } = string.Empty;

    [JsonProperty("username")]
    public string Username { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = GameConstants.DefaultAvatarId;

    [JsonProperty("score")]
    public int Score { get; set; } = 0;

    [JsonProperty("result")]
    public string Result { get; set; } = "loss";

    [JsonIgnore]
    public string ResultDisplay => DisplayTextHelper.MatchResult(Result);

    [JsonIgnore]
    public string? AvatarImage => GameConstants.GetAvatarImage(Avatar);

    [JsonIgnore]
    public bool HasImageAvatar => AvatarImage != null;

    [JsonIgnore]
    public string AvatarText => HasImageAvatar ? string.Empty : Avatar;
}
