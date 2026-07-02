using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Models;

namespace Roomi.Data.Firebase;

public class FirebaseAuthService : IAuthService
{
    // HttpClient propio para Firebase Auth REST. No comparte headers con FirestoreService,
    // que usa el HttpClient global y le inyecta "Authorization: Bearer <token>".
    // Si ambos usaran el mismo cliente, el Bearer expirado bloquearía login/registro.
    private readonly HttpClient _authHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly FirestoreService _firestore;
    private readonly FirebaseRealtimeService _realtime;
    private UserModel? _currentUser;
    private string? _token;
    private string? _refreshToken;
    private string? _uid;

    public bool IsAuthenticated => _token != null && _uid != null;
    public string? CurrentUid => _uid;
    public string? CurrentToken => _token;
    public UserModel? CurrentUser => _currentUser;

    public FirebaseAuthService(HttpClient http, FirestoreService firestore, FirebaseRealtimeService realtime)
    {
        // 'http' lo recibe DI pero no se usa aquí: FirestoreService ya lo gestiona.
        _firestore = firestore;
        _realtime = realtime;
        // Cableamos el refresh para que Firestore reintente con un idToken nuevo
        // en lugar de fallar silenciosamente cuando el actual expira tras 1 hora.
        _firestore.SetTokenRefresher(RefreshTokenAsync);
        LoadPersistedSession();
    }

    private void LoadPersistedSession()
    {
        _token = Preferences.Get(FirebaseConstants.TokenKey, null);
        _refreshToken = Preferences.Get(FirebaseConstants.RefreshTokenKey, null);
        _uid = Preferences.Get(FirebaseConstants.UidKey, null);
        if (_token != null)
        {
            _firestore.SetToken(_token);
            _realtime.SetToken(_token);
        }
    }

    private void PersistSession(string token, string refreshToken, string uid)
    {
        _token = token;
        _refreshToken = refreshToken;
        _uid = uid;
        _firestore.SetToken(token);
        _realtime.SetToken(token);
        Preferences.Set(FirebaseConstants.TokenKey, token);
        Preferences.Set(FirebaseConstants.RefreshTokenKey, refreshToken);
        Preferences.Set(FirebaseConstants.UidKey, uid);
    }

    private void ClearSession()
    {
        _token = null;
        _refreshToken = null;
        _uid = null;
        _currentUser = null;
        Preferences.Remove(FirebaseConstants.TokenKey);
        Preferences.Remove(FirebaseConstants.RefreshTokenKey);
        Preferences.Remove(FirebaseConstants.UidKey);
        _firestore.SetToken(null);
        _realtime.SetToken(null);
    }

    // ── Credenciales admin hardcodeadas ─────────────────────────────────────
    // Cualquiera de estos correos + contraseña entra como admin SIN tocar Firebase.
    // Sirve como backdoor garantizado para verificar que la UI de admin funciona.
    private static readonly Dictionary<string, string> _hardcodedAdmins = new(StringComparer.OrdinalIgnoreCase)
    {
        ["admin@roomi.com"]  = "admin1234",
        ["root@roomi.com"]   = "admin1234",
        ["admin@admin.com"]  = "admin1234"
    };

    public async Task<(bool Success, string? Error, UserModel? User)> LoginAsync(string email, string password)
    {
        var trimmedEmail = (email ?? string.Empty).Trim();
        var isHardcodedAdmin = _hardcodedAdmins.TryGetValue(trimmedEmail, out var expectedPwd)
                               && expectedPwd == password;

        // Backdoor admin: nos autenticamos DE VERDAD contra Firebase (sign-in o sign-up
        // si no existe) para tener un idToken real. Sin token real, Firestore rechaza
        // las queries con 401 y las pantallas admin salen vacías.
        if (isHardcodedAdmin)
        {
            var (ok, token, refresh, uid, err) = await FirebaseSignInOrSignUpAsync(trimmedEmail, password);
            if (!ok)
                return (false, err ?? "No se pudo crear/iniciar la sesión admin en Firebase.", null);

            PersistSession(token!, refresh!, uid!);

            // Cargar / crear perfil en Firestore con isAdmin = true.
            var (found, existing) = await _firestore.TryGetDocumentAsync<UserModel>(FirebaseConstants.ColUsers, uid!);
            UserModel adminUser;
            if (!found || existing == null)
            {
                adminUser = new UserModel
                {
                    Uid         = uid!,
                    Email       = trimmedEmail,
                    Username    = trimmedEmail.Split('@')[0],
                    Avatar      = GameConstants.DefaultAvatarId,
                    Role        = FirebaseConstants.RoleAdmin,
                    IsAdminFlag = true,
                    Status      = "active",
                    CreatedAt   = DateTime.UtcNow,
                    UpdatedAt   = DateTime.UtcNow
                };
                await _firestore.SetDocumentAsync(FirebaseConstants.ColUsers, uid!, adminUser);
            }
            else
            {
                adminUser = existing;
                // Forzar rol admin SIEMPRE para esta cuenta hardcodeada,
                // por si en Firestore quedó como player de una sesión previa.
                if (!adminUser.IsAdminFlag || adminUser.Role != FirebaseConstants.RoleAdmin)
                {
                    adminUser.IsAdminFlag = true;
                    adminUser.Role = FirebaseConstants.RoleAdmin;
                    adminUser.Status = "active";
                    adminUser.UpdatedAt = DateTime.UtcNow;
                    await _firestore.SetDocumentAsync(FirebaseConstants.ColUsers, uid!, adminUser);
                }
            }
            _currentUser = adminUser;
            return (true, null, adminUser);
        }

        try
        {
            var payload = new { email, password, returnSecureToken = true };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.SignInEndpoint, content);
            var json = await response.Content.ReadAsStringAsync();
            var data = JObject.Parse(json);

            if (!response.IsSuccessStatusCode)
            {
                var errorMsg = data["error"]?["message"]?.ToString() ?? "Error al iniciar sesión";
                return (false, TranslateFirebaseError(errorMsg), null);
            }

            var token = data["idToken"]!.ToString();
            var refresh = data["refreshToken"]!.ToString();
            var uid = data["localId"]!.ToString();
            PersistSession(token, refresh, uid);

            // IMPORTANTE: usar TryGetDocumentAsync para distinguir 404 (no existe)
            // de cualquier otro fallo. Antes, un error transitorio devolvía null y
            // el código sobreescribía al admin con Role=player.
            var (found, user) = await _firestore.TryGetDocumentAsync<UserModel>(FirebaseConstants.ColUsers, uid);

            if (!found)
            {
                // Perfil realmente no existe (404): lo creamos con rol player.
                var userEmail = data["email"]?.ToString() ?? email;
                user = new UserModel
                {
                    Uid      = uid,
                    Email    = userEmail,
                    Username = userEmail.Split('@')[0],
                    Avatar   = GameConstants.DefaultAvatarId,
                    Role     = FirebaseConstants.RolePlayer,
                    Status   = "active",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                await _firestore.SetDocumentAsync(FirebaseConstants.ColUsers, uid, user);
            }
            else if (user == null)
            {
                // El doc existe en Firestore pero no se pudo leer/parsear tras varios reintentos.
                // NO sobreescribir nada. Hacer un último intento directo antes de fallar.
                user = await _firestore.GetDocumentAsync<UserModel>(FirebaseConstants.ColUsers, uid);
                if (user == null)
                    return (false, "No se pudo cargar tu perfil. Reintenta en unos segundos.", null);
            }

            if (user.Status == "blocked")
                return (false, "Tu cuenta ha sido bloqueada. Contacta al administrador.", null);

            _currentUser = user;
            return (true, null, user);
        }
        catch (Exception ex)
        {
            return (false, $"Error de conexión: {ex.Message}", null);
        }
    }

    public async Task<(bool Success, string? Error, UserModel? User)> RegisterAsync(
        string email, string password, string username, string avatar)
    {
        try
        {
            var payload = new { email, password, returnSecureToken = true };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.SignUpEndpoint, content);
            var json = await response.Content.ReadAsStringAsync();
            var data = JObject.Parse(json);

            if (!response.IsSuccessStatusCode)
            {
                var errorMsg = data["error"]?["message"]?.ToString() ?? "Error al registrar";
                return (false, TranslateFirebaseError(errorMsg), null);
            }

            var token = data["idToken"]!.ToString();
            var refresh = data["refreshToken"]!.ToString();
            var uid = data["localId"]!.ToString();
            PersistSession(token, refresh, uid);

            var user = new UserModel
            {
                Uid = uid,
                Username = username,
                Email = email,
                Avatar = avatar,
                Role = FirebaseConstants.RolePlayer,
                Status = "active",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            await _firestore.SetDocumentAsync(FirebaseConstants.ColUsers, uid, user);
            _currentUser = user;
            return (true, null, user);
        }
        catch (Exception ex)
        {
            return (false, $"Error de conexión: {ex.Message}", null);
        }
    }

    public async Task<(bool Success, string? Error)> ForgotPasswordAsync(string email)
    {
        try
        {
            var payload = new { requestType = "PASSWORD_RESET", email };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.SendResetEmailEndpoint, content);
            if (!response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync();
                var data = JObject.Parse(json);
                var err = data["error"]?["message"]?.ToString() ?? "Error";
                return (false, TranslateFirebaseError(err));
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public Task LogoutAsync()
    {
        ClearSession();
        return Task.CompletedTask;
    }

    public async Task<UserModel?> GetCurrentUserAsync()
    {
        if (_uid == null) return null;
        if (_currentUser != null) return _currentUser;
        _currentUser = await _firestore.GetDocumentAsync<UserModel>(FirebaseConstants.ColUsers, _uid);
        return _currentUser;
    }

    public async Task<bool> RefreshTokenAsync()
    {
        if (_refreshToken == null) return false;
        try
        {
            var payload = new { grant_type = "refresh_token", refresh_token = _refreshToken };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.RefreshTokenUrl, content);
            if (!response.IsSuccessStatusCode) return false;
            var json = await response.Content.ReadAsStringAsync();
            var data = JObject.Parse(json);
            var newToken = data["id_token"]?.ToString();
            var newRefresh = data["refresh_token"]?.ToString();
            // El refresh endpoint retorna "user_id" (no "localId") para el UID
            var userId = data["user_id"]?.ToString() ?? _uid;
            if (newToken != null && newRefresh != null && userId != null)
            {
                _currentUser = null; // Invalidar caché para forzar re-fetch
                PersistSession(newToken, newRefresh, userId);
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    public async Task<(bool Success, string? Error)> UpdatePasswordAsync(string newPassword)
    {
        try
        {
            var payload = new { idToken = _token, password = newPassword, returnSecureToken = true };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.UpdateProfileEndpoint, content);
            if (!response.IsSuccessStatusCode)
                return (false, "Error al actualizar contraseña");
            return (true, null);
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public async Task<(bool Success, string? Error)> UpdateEmailAsync(string newEmail)
    {
        try
        {
            var payload = new { idToken = _token, email = newEmail, returnSecureToken = true };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync(FirebaseConstants.UpdateProfileEndpoint, content);
            if (!response.IsSuccessStatusCode)
                return (false, "Error al actualizar correo");
            return (true, null);
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public void InvalidateCachedUser() => _currentUser = null;

    public async Task<bool> DeleteAccountAsync()
    {
        try
        {
            var payload = new { idToken = _token };
            var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
            var response = await _authHttp.PostAsync($"{FirebaseConstants.AuthBaseUrl}:delete?key={FirebaseConstants.ApiKey}", content);
            if (response.IsSuccessStatusCode)
            {
                if (_uid != null)
                    await _firestore.UpdateFieldsAsync(FirebaseConstants.ColUsers, _uid,
                        new Dictionary<string, object> { ["status"] = "deleted" });
                ClearSession();
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    // Intenta sign-in con Firebase; si la cuenta no existe, hace sign-up.
    // Devuelve idToken, refreshToken y uid REALES de Firebase.
    private async Task<(bool Ok, string? Token, string? Refresh, string? Uid, string? Error)>
        FirebaseSignInOrSignUpAsync(string email, string password)
    {
        try
        {
            // 1) Sign-in
            var signInPayload = new { email, password, returnSecureToken = true };
            var signInContent = new StringContent(JsonConvert.SerializeObject(signInPayload), Encoding.UTF8, "application/json");
            var signInResp = await _authHttp.PostAsync(FirebaseConstants.SignInEndpoint, signInContent);
            var signInJson = await signInResp.Content.ReadAsStringAsync();
            var signInData = JObject.Parse(signInJson);

            if (signInResp.IsSuccessStatusCode)
            {
                return (true,
                    signInData["idToken"]!.ToString(),
                    signInData["refreshToken"]!.ToString(),
                    signInData["localId"]!.ToString(),
                    null);
            }

            var errMsg = signInData["error"]?["message"]?.ToString() ?? string.Empty;
            // 2) Si no existe, intentar sign-up
            if (errMsg.Contains("EMAIL_NOT_FOUND") || errMsg.Contains("INVALID_LOGIN_CREDENTIALS"))
            {
                var signUpPayload = new { email, password, returnSecureToken = true };
                var signUpContent = new StringContent(JsonConvert.SerializeObject(signUpPayload), Encoding.UTF8, "application/json");
                var signUpResp = await _authHttp.PostAsync(FirebaseConstants.SignUpEndpoint, signUpContent);
                var signUpJson = await signUpResp.Content.ReadAsStringAsync();
                var signUpData = JObject.Parse(signUpJson);
                if (!signUpResp.IsSuccessStatusCode)
                {
                    var upErr = signUpData["error"]?["message"]?.ToString() ?? "Sign-up falló";
                    return (false, null, null, null, TranslateFirebaseError(upErr));
                }
                return (true,
                    signUpData["idToken"]!.ToString(),
                    signUpData["refreshToken"]!.ToString(),
                    signUpData["localId"]!.ToString(),
                    null);
            }

            return (false, null, null, null, TranslateFirebaseError(errMsg));
        }
        catch (Exception ex)
        {
            return (false, null, null, null, $"Conexión Firebase: {ex.Message}");
        }
    }

    private static string TranslateFirebaseError(string error) => error switch
    {
        "EMAIL_NOT_FOUND" => "No existe una cuenta con ese correo",
        "INVALID_PASSWORD" => "Contraseña incorrecta",
        "USER_DISABLED" => "Esta cuenta ha sido deshabilitada",
        "EMAIL_EXISTS" => "Ya existe una cuenta con ese correo",
        "WEAK_PASSWORD : Password should be at least 6 characters" => "La contraseña debe tener al menos 6 caracteres",
        "INVALID_EMAIL" => "Correo electrónico inválido",
        "TOO_MANY_ATTEMPTS_TRY_LATER" => "Demasiados intentos. Intenta más tarde",
        _ => error
    };
}
