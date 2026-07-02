using Newtonsoft.Json;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;

namespace Roomi.Data.Models;

public class UserModel
{
    [JsonProperty("uid")]
    public string Uid { get; set; } = string.Empty;

    [JsonProperty("username")]
    public string Username { get; set; } = string.Empty;

    [JsonProperty("email")]
    public string Email { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = GameConstants.DefaultAvatarId;

    [JsonProperty("profilePhotoBase64")]
    public string ProfilePhotoBase64 { get; set; } = string.Empty;

    [JsonProperty("role")]
    public string Role { get; set; } = "player";

    // Permite forzar admin con campo booleano explícito en Firestore
    // (isAdmin: true) además del role string. Si está en true, IsAdmin es true
    // sin importar lo que diga role.
    [JsonProperty("isAdmin")]
    public bool IsAdminFlag { get; set; } = false;

    [JsonProperty("status")]
    public string Status { get; set; } = "active";

    [JsonProperty("level")]
    public int Level { get; set; } = 1;

    [JsonProperty("xp")]
    public int Xp { get; set; } = 0;

    [JsonProperty("totalMatches")]
    public int TotalMatches { get; set; } = 0;

    [JsonProperty("wins")]
    public int Wins { get; set; } = 0;

    [JsonProperty("losses")]
    public int Losses { get; set; } = 0;

    [JsonProperty("draws")]
    public int Draws { get; set; } = 0;

    [JsonProperty("tournamentsWon")]
    public int TournamentsWon { get; set; } = 0;

    [JsonProperty("favoriteGames")]
    public List<string> FavoriteGames { get; set; } = new();

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public bool IsAdmin
    {
        get
        {
            if (IsAdminFlag) return true;
            var normalized = (Role ?? string.Empty).Trim().ToLowerInvariant();
            return normalized is "admin" or "administrator" or "administrador" or "superadmin" or "owner";
        }
    }

    public bool IsGuest =>
        string.Equals(Role?.Trim(), "guest", StringComparison.OrdinalIgnoreCase);

    public bool IsActive =>
        string.Equals(Status?.Trim(), "active", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string RoleDisplay => DisplayTextHelper.UserRole(Role);

    [JsonIgnore]
    public string StatusDisplay => DisplayTextHelper.UserStatus(Status);

    [JsonIgnore]
    public bool HasProfilePhoto => !string.IsNullOrWhiteSpace(ProfilePhotoBase64);

    [JsonIgnore]
    public string? AvatarImage => GameConstants.GetAvatarImage(Avatar);

    [JsonIgnore]
    public bool HasImageAvatar => AvatarImage != null;

    [JsonIgnore]
    public bool ShowAvatarImage => !HasProfilePhoto && HasImageAvatar;

    [JsonIgnore]
    public bool ShowAvatarText => !HasProfilePhoto && !HasImageAvatar;

    public double WinRate => TotalMatches > 0
        ? Math.Round((double)Wins / TotalMatches * 100, 1)
        : 0;
}
