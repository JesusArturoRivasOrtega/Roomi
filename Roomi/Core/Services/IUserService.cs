using Roomi.Data.Models;

namespace Roomi.Core.Services;

public interface IUserService
{
    Task<UserModel?> GetUserAsync(string uid);
    Task<bool> CreateUserAsync(UserModel user);
    Task<bool> UpdateUserAsync(UserModel user);
    Task<bool> UpdateUserStatsAsync(string uid, int wins, int losses, int draws);
    Task<List<UserModel>> GetAllUsersAsync();
    Task<List<UserModel>> SearchUsersAsync(string query);
    Task<bool> SetUserStatusAsync(string uid, string status);
    Task<bool> SetUserRoleAsync(string uid, string role);
    Task<bool> DeleteUserAsync(string uid);
    Task<bool> IncrementUserXpAsync(string uid, int xp);
    Task UpdateFavoriteGamesAsync(string uid, List<string> games);
}
