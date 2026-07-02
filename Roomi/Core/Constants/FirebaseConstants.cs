namespace Roomi.Core.Constants;

public static class FirebaseConstants
{
    public const string ApiKey         = "AIzaSyDMYZ1_pugeTOrAAMaoDfXOhVlxGsurQpo";
    public const string ProjectId      = "roomi-2df6b";
    public const string AuthDomain     = "roomi-2df6b.firebaseapp.com";
    public const string StorageBucket  = "roomi-2df6b.firebasestorage.app";
    public const string DatabaseUrl    = "https://roomi-2df6b-default-rtdb.firebaseio.com";

    // Firebase Auth REST
    public const string AuthBaseUrl = "https://identitytoolkit.googleapis.com/v1/accounts";
    public const string SignInEndpoint = $"{AuthBaseUrl}:signInWithPassword?key={ApiKey}";
    public const string SignUpEndpoint = $"{AuthBaseUrl}:signUp?key={ApiKey}";
    public const string SendResetEmailEndpoint = $"{AuthBaseUrl}:sendOobCode?key={ApiKey}";
    public const string GetUserDataEndpoint = $"{AuthBaseUrl}:lookup?key={ApiKey}";
    public const string UpdateProfileEndpoint = $"{AuthBaseUrl}:update?key={ApiKey}";
    public const string RefreshTokenUrl = $"https://securetoken.googleapis.com/v1/token?key={ApiKey}";

    // Firestore REST
    public const string FirestoreBaseUrl = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents";

    // Realtime Database REST
    public const string RealtimeBaseUrl = $"{DatabaseUrl}";

    // Colecciones Firestore
    public const string ColUsers = "users";
    public const string ColGames = "games";
    public const string ColRooms = "rooms";
    public const string ColMatches = "matches";
    public const string ColTournaments = "tournaments";
    public const string ColRankings = "rankings";
    public const string ColAchievements = "achievements";
    public const string ColUserAchievements = "userAchievements";
    public const string ColNotifications = "notifications";
    public const string ColAdminReports = "adminReports";

    // Roles
    public const string RolePlayer = "player";
    public const string RoleAdmin = "admin";
    public const string RoleGuest = "guest";

    // Token storage key
    public const string TokenKey = "firebase_token";
    public const string RefreshTokenKey = "firebase_refresh_token";
    public const string UidKey = "firebase_uid";
}
