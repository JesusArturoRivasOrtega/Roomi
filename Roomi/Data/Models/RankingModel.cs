using Newtonsoft.Json;
using Roomi.Core.Constants;

namespace Roomi.Data.Models;

public class RankingModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = "global";

    [JsonProperty("gameId")]
    public string? GameId { get; set; }

    [JsonProperty("tournamentId")]
    public string? TournamentId { get; set; }

    [JsonProperty("users")]
    public List<RankingUserModel> Users { get; set; } = new();

    [JsonProperty("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class RankingUserModel
{
    [JsonProperty("uid")]
    public string Uid { get; set; } = string.Empty;

    [JsonProperty("username")]
    public string Username { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = GameConstants.DefaultAvatarId;

    [JsonProperty("wins")]
    public int Wins { get; set; } = 0;

    [JsonProperty("losses")]
    public int Losses { get; set; } = 0;

    [JsonProperty("draws")]
    public int Draws { get; set; } = 0;

    [JsonProperty("points")]
    public int Points { get; set; } = 0;

    [JsonProperty("position")]
    public int Position { get; set; } = 0;

    [JsonIgnore]
    public string? AvatarImage => GameConstants.GetAvatarImage(Avatar);

    [JsonIgnore]
    public bool HasImageAvatar => AvatarImage != null;

    [JsonIgnore]
    public string AvatarText => HasImageAvatar ? string.Empty : Avatar;

    public double WinRate => (Wins + Losses + Draws) > 0
        ? Math.Round((double)Wins / (Wins + Losses + Draws) * 100, 1)
        : 0;
}
