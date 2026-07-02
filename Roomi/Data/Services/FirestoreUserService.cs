using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreUserService : IUserService
{
    private readonly FirestoreService _db;

    public FirestoreUserService(FirestoreService db) => _db = db;

    public async Task<UserModel?> GetUserAsync(string uid) =>
        await _db.GetDocumentAsync<UserModel>(FirebaseConstants.ColUsers, uid);

    public async Task<bool> CreateUserAsync(UserModel user)
    {
        user.CreatedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColUsers, user.Uid, user);
    }

    public async Task<bool> UpdateUserAsync(UserModel user)
    {
        user.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColUsers, user.Uid, user);
    }

    public async Task<bool> UpdateUserStatsAsync(string uid, int wins, int losses, int draws)
    {
        var user = await GetUserAsync(uid);
        if (user == null) return false;

        return await _db.UpdateFieldsAsync(FirebaseConstants.ColUsers, uid, new()
        {
            ["wins"] = user.Wins + wins,
            ["losses"] = user.Losses + losses,
            ["draws"] = user.Draws + draws,
            ["totalMatches"] = user.TotalMatches + wins + losses + draws,
            ["updatedAt"] = DateTime.UtcNow
        });
    }

    public async Task<List<UserModel>> GetAllUsersAsync() =>
        await _db.GetCollectionAsync<UserModel>(FirebaseConstants.ColUsers);

    public async Task<List<UserModel>> SearchUsersAsync(string query)
    {
        var all = await GetAllUsersAsync();
        return all.Where(u =>
            u.Username.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            u.Email.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task<bool> SetUserStatusAsync(string uid, string status) =>
        await _db.UpdateFieldsAsync(FirebaseConstants.ColUsers, uid,
            new() { ["status"] = status, ["updatedAt"] = DateTime.UtcNow });

    public async Task<bool> SetUserRoleAsync(string uid, string role)
    {
        var normalizedRole = string.IsNullOrWhiteSpace(role)
            ? FirebaseConstants.RolePlayer
            : role.Trim().ToLowerInvariant();
        var isAdmin = normalizedRole is "admin" or "administrator" or "administrador" or "superadmin" or "owner";

        return await _db.UpdateFieldsAsync(FirebaseConstants.ColUsers, uid,
            new()
            {
                ["role"] = normalizedRole,
                ["isAdmin"] = isAdmin,
                ["updatedAt"] = DateTime.UtcNow
            });
    }

    public async Task<bool> DeleteUserAsync(string uid) =>
        // Hard delete: borra el documento del usuario en Firestore para que
        // realmente desaparezca de la lista de admin. (La cuenta de Firebase
        // Auth no se borra; eso requiere permisos privilegiados.)
        await _db.DeleteDocumentAsync(FirebaseConstants.ColUsers, uid);

    public async Task<bool> IncrementUserXpAsync(string uid, int xp)
    {
        var user = await GetUserAsync(uid);
        if (user == null) return false;
        int newXp = user.Xp + xp;
        int newLevel = Core.Helpers.ScoreHelper.CalculateLevel(newXp);
        return await _db.UpdateFieldsAsync(FirebaseConstants.ColUsers, uid,
            new() { ["xp"] = newXp, ["level"] = newLevel, ["updatedAt"] = DateTime.UtcNow });
    }

    public async Task UpdateFavoriteGamesAsync(string uid, List<string> games) =>
        await _db.UpdateFieldsAsync(FirebaseConstants.ColUsers, uid,
            new() { ["favoriteGames"] = games, ["updatedAt"] = DateTime.UtcNow });

    public async Task<List<UserAchievementModel>> GetUserAchievementsAsync(string uid) =>
        await _db.GetCollectionAsync<UserAchievementModel>(
            $"{FirebaseConstants.ColUsers}/{uid}/achievements");

    public async Task<List<NotificationModel>> GetUserNotificationsAsync(string uid)
    {
        var all = await _db.GetCollectionAsync<NotificationModel>(FirebaseConstants.ColNotifications);
        return all.Where(n => n.UserId == uid)
                  .OrderByDescending(n => n.CreatedAt)
                  .ToList();
    }

    public async Task MarkAllNotificationsReadAsync(string uid)
    {
        var notifs = await GetUserNotificationsAsync(uid);
        foreach (var n in notifs.Where(n => !n.IsRead))
        {
            await _db.UpdateFieldsAsync(FirebaseConstants.ColNotifications, n.Id,
                new() { ["isRead"] = true });
        }
    }
}
