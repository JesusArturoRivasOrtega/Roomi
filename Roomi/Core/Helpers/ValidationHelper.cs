using System.Text.RegularExpressions;

namespace Roomi.Core.Helpers;

public static class ValidationHelper
{
    public static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var pattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";
        return Regex.IsMatch(email, pattern, RegexOptions.IgnoreCase);
    }

    public static bool IsValidPassword(string password) =>
        !string.IsNullOrWhiteSpace(password) && password.Length >= 6;

    public static bool IsValidUsername(string username) =>
        !string.IsNullOrWhiteSpace(username) && username.Length >= 3 && username.Length <= 20;

    public static bool IsValidRoomCode(string code) =>
        !string.IsNullOrWhiteSpace(code) && code.Length == 6;

    public static bool PasswordsMatch(string password, string confirm) =>
        password == confirm;

    public static string? GetEmailError(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "El correo es requerido";
        if (!IsValidEmail(email)) return "Ingresa un correo válido";
        return null;
    }

    public static string? GetPasswordError(string password)
    {
        if (string.IsNullOrWhiteSpace(password)) return "La contraseña es requerida";
        if (password.Length < 6) return "Mínimo 6 caracteres";
        return null;
    }

    public static string? GetUsernameError(string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return "El nombre es requerido";
        if (username.Length < 3) return "Mínimo 3 caracteres";
        if (username.Length > 20) return "Máximo 20 caracteres";
        return null;
    }
}
