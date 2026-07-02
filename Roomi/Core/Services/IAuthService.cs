using Roomi.Data.Models;

namespace Roomi.Core.Services;

public interface IAuthService
{
    Task<(bool Success, string? Error, UserModel? User)> LoginAsync(string email, string password);
    Task<(bool Success, string? Error, UserModel? User)> RegisterAsync(string email, string password, string username, string avatar);
    Task<(bool Success, string? Error)> ForgotPasswordAsync(string email);
    Task LogoutAsync();
    Task<UserModel?> GetCurrentUserAsync();
    UserModel? CurrentUser { get; }
    bool IsAuthenticated { get; }
    string? CurrentUid { get; }
    string? CurrentToken { get; }
    Task<bool> RefreshTokenAsync();
    Task<(bool Success, string? Error)> UpdatePasswordAsync(string newPassword);
    Task<(bool Success, string? Error)> UpdateEmailAsync(string newEmail);
    Task<bool> DeleteAccountAsync();
    void InvalidateCachedUser();
}
