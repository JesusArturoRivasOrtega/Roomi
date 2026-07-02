using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreGameService : IGameService
{
    private readonly FirestoreService _db;
    private bool _seedChecked;
    // Caché en memoria. Si la red es lenta, devolvemos lo último que se vio
    // (incluidas ediciones recién guardadas) en lugar del fallback estático.
    private List<GameModel>? _cachedGames;

    public FirestoreGameService(FirestoreService db) => _db = db;

    public async Task<List<GameModel>> GetAllGamesAsync()
    {
        try
        {
            var fromDb = await _db.GetCollectionAsync<GameModel>(FirebaseConstants.ColGames);
            var merged = MergeWithBuiltIns(fromDb);
            // Filtrar tombstones para que los borrados desaparezcan de todas las pantallas.
            var result = merged.Where(g => !g.IsDeleted)
                .Select(ApplyRequiredOnlineCapabilities)
                .ToList();
            _cachedGames = result;
            return result;
        }
        catch
        {
            // Sin red: devolver el último snapshot conocido (con ediciones) antes
            // de caer al fallback estático que sobreescribiría los cambios del admin.
            return _cachedGames ?? GetFallbackGames();
        }
    }

    public async Task<List<GameModel>> GetActiveGamesAsync()
    {
        var all = await GetAllGamesAsync();
        return all.Where(g => g.IsActive).ToList();
    }

    public async Task<GameModel?> GetGameByIdAsync(string gameId)
    {
        try
        {
            var fromDb = await _db.GetDocumentAsync<GameModel>(FirebaseConstants.ColGames, gameId);
            if (fromDb is { IsDeleted: false }) return ApplyRequiredOnlineCapabilities(fromDb);
            if (fromDb is { IsDeleted: true }) return null;

            if (fromDb == null)
            {
                var allFromDb = await _db.GetCollectionAsync<GameModel>(FirebaseConstants.ColGames);
                var bySlug = allFromDb.FirstOrDefault(g =>
                    string.Equals(g.Slug, gameId, StringComparison.OrdinalIgnoreCase));
                if (bySlug is { IsDeleted: true }) return null;
                if (bySlug != null) return ApplyRequiredOnlineCapabilities(bySlug);
            }
        }
        catch
        {
            // fall through to local fallback
        }

        var fallback = GetFallbackGames().FirstOrDefault(g => g.Id == gameId || g.Slug == gameId);
        return fallback == null ? null : ApplyRequiredOnlineCapabilities(fallback);
    }

    public async Task<GameModel?> GetGameBySlugAsync(string slug)
    {
        var all = await GetAllGamesAsync();
        return all.FirstOrDefault(g => g.Slug == slug);
    }

    public async Task<bool> CreateGameAsync(GameModel game)
    {
        game.CreatedAt = DateTime.UtcNow;
        game.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColGames, game.Id, game);
    }

    public async Task<bool> UpdateGameAsync(GameModel game)
    {
        game.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColGames, game.Id, game);
    }

    public async Task<bool> SetGameActiveAsync(string gameId, bool isActive) =>
        await _db.UpdateFieldsAsync(FirebaseConstants.ColGames, gameId,
            new Dictionary<string, object> { ["isActive"] = isActive, ["updatedAt"] = DateTime.UtcNow });

    public async Task<bool> DeleteGameAsync(string gameId)
    {
        // Tombstone: dejamos el doc en Firestore con isDeleted=true. Si fuera
        // DELETE real, los built-ins reaparecerían por el merge con fallback.
        var existing = await _db.GetDocumentAsync<GameModel>(FirebaseConstants.ColGames, gameId);
        if (existing != null)
        {
            existing.IsDeleted = true;
            existing.IsActive = false;
            existing.UpdatedAt = DateTime.UtcNow;
            return await _db.SetDocumentAsync(FirebaseConstants.ColGames, gameId, existing);
        }

        // Si el doc no existía (built-in puro), creamos un tombstone mínimo basado
        // en el fallback para que el merge sepa que el admin lo borró.
        var builtIn = GetFallbackGames().FirstOrDefault(g => g.Id == gameId);
        if (builtIn == null)
            return true; // nada que borrar, ok
        builtIn.IsDeleted = true;
        builtIn.IsActive = false;
        builtIn.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColGames, gameId, builtIn);
    }

    // Restaurar un built-in a los valores predeterminados que vienen en GetFallbackGames.
    // Se usa cuando el admin quiere deshacer todas sus ediciones de un juego clasico.
    public async Task<bool> ResetGameToDefaultsAsync(string gameId)
    {
        var builtIn = GetFallbackGames().FirstOrDefault(g => g.Id == gameId);
        if (builtIn == null) return false; // no es built-in, no hay defaults a los que volver
        builtIn.IsDeleted = false;
        builtIn.IsActive = true;
        builtIn.CreatedAt = DateTime.UtcNow;
        builtIn.UpdatedAt = DateTime.UtcNow;
        return await _db.SetDocumentAsync(FirebaseConstants.ColGames, builtIn.Id, builtIn);
    }

    // True si el id corresponde a un juego built-in (clasico). Sirve para que la UI
    // muestre el boton "Restablecer" solo cuando hace sentido.
    public bool IsBuiltInGame(string gameId) =>
        GetFallbackGames().Any(g => string.Equals(g.Id, gameId, StringComparison.OrdinalIgnoreCase));

    public async Task SeedInitialGamesAsync()
    {
        // Evitar GET innecesario en cada Load. Si ya verificamos en esta sesión
        // que Firestore tenía documentos, no volvemos a chequear.
        if (_seedChecked) return;

        // IMPORTANTE: chequear Firestore DIRECTO, sin pasar por GetAllGamesAsync
        // (que mergea built-ins y siempre devolvería count > 0, haciendo que el
        // seed nunca corra y luego los Delete sobre built-ins no funcionen).
        var fromDb = await _db.GetCollectionAsync<GameModel>(FirebaseConstants.ColGames);
        if (fromDb.Count > 0)
        {
            _seedChecked = true;
            return;
        }

        foreach (var game in GetFallbackGames())
            await CreateGameAsync(game);

        _seedChecked = true;
    }

    // Garantiza que un built-in específico esté en Firestore antes de operar sobre él
    // (delete / update). Si no existía, lo persiste con sus valores por defecto.
    public async Task EnsureGameInFirestoreAsync(string gameId)
    {
        var existing = await _db.GetDocumentAsync<GameModel>(FirebaseConstants.ColGames, gameId);
        if (existing != null) return;
        var builtIn = GetFallbackGames().FirstOrDefault(g => g.Id == gameId);
        if (builtIn == null) return;
        await CreateGameAsync(builtIn);
    }

    private static List<GameModel> MergeWithBuiltIns(List<GameModel> fromDb)
    {
        // La versión de Firestore manda: si un built-in fue editado / desactivado / borrado
        // por el admin, esos cambios DEBEN ganar. Solo usamos built-ins para rellenar los
        // que NO existen en la base (primera vez, dispositivo nuevo, etc).
        var result = new List<GameModel>(fromDb);
        var dbIds = new HashSet<string>(fromDb.Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
        var dbSlugs = new HashSet<string>(fromDb.Select(g => g.Slug ?? string.Empty), StringComparer.OrdinalIgnoreCase);

        foreach (var builtIn in GetFallbackGames())
        {
            if (dbIds.Contains(builtIn.Id)) continue;
            if (!string.IsNullOrEmpty(builtIn.Slug) && dbSlugs.Contains(builtIn.Slug)) continue;
            result.Add(builtIn);
        }

        return result;
    }

    private static GameModel ApplyRequiredOnlineCapabilities(GameModel game)
    {
        if (!OnlineGameRoleHelper.IsRequiredOnlineGame(game.Id) &&
            !OnlineGameRoleHelper.IsRequiredOnlineGame(game.Slug))
            return game;

        game.SupportsOnline = true;
        game.SupportsOffline = true;
        game.MinPlayers = 2;
        game.MaxPlayers = Math.Max(2, game.MaxPlayers);
        return game;
    }

    public static List<GameModel> GetFallbackGames() => new()
    {
        new()
        {
            Id = "tic_tac_toe", Name = "Gato", Slug = GameConstants.SlugTicTacToe,
            Description = "El duelo clasico de tres en raya: lee al rival, bloquea y remata.",
            Category = GameConstants.CategoryClassic, Difficulty = GameConstants.DifficultyEasy,
            MinPlayers = 2, MaxPlayers = 2, SupportsOnline = true, SupportsOffline = true,
            SupportsAI = true, CoverColor = "#38BDF8", CoverImage = "cover_gato.png", IconImage = "cover_gato.png", Icon = "XO", IsActive = true
        },

        new()
        {
            Id = "timbiriche", Name = "Timbiriche", Slug = GameConstants.SlugTimbiriche,
            Description = "Cierra cuadros, encadena turnos y roba territorio en una partida tactica.",
            Category = GameConstants.CategoryStrategy, Difficulty = GameConstants.DifficultyMedium,
            MinPlayers = 2, MaxPlayers = 2, SupportsOnline = true, SupportsOffline = true,
            SupportsAI = true, CoverColor = "#A855F7", CoverImage = "cover_timbiriche.png", IconImage = "cover_timbiriche.png", Icon = "DB", IsActive = true
        },

        new()
        {
            Id = "memorama", Name = "Memorama", Slug = GameConstants.SlugMemorama,
            Description = "Encuentra pares con cartas ilustradas, record por tiempo y carrera local de dos jugadores.",
            Category = GameConstants.CategoryMental, Difficulty = GameConstants.DifficultyEasy,
            MinPlayers = 1, MaxPlayers = 2, SupportsOnline = false, SupportsOffline = true,
            SupportsAI = false, CoverColor = "#10B981", CoverImage = "cover_memorama.png", IconImage = "cover_memorama.png", Icon = "MM", IsActive = true
        },

        new()
        {
            Id = "flappy_bird", Name = "Flappy Bird", Slug = GameConstants.SlugFlappyBird,
            Description = "Toca, sube, esquiva tuberias y pelea por un nuevo record en cada intento.",
            Category = GameConstants.CategoryArcade, Difficulty = GameConstants.DifficultyHard,
            MinPlayers = 1, MaxPlayers = 1, SupportsOnline = false, SupportsOffline = true,
            SupportsAI = false, CoverColor = "#F59E0B", CoverImage = "cover_flappy.png", IconImage = "cover_flappy.png", Icon = "FB", IsActive = true
        },

        new()
        {
            Id = "tanks", Name = "Tanques", Slug = GameConstants.SlugTanks,
            Description = "Combate de reflejos con sprites, campo ilustrado, cobertura y obstaculos.",
            Category = GameConstants.CategoryAction, Difficulty = GameConstants.DifficultyMedium,
            MinPlayers = 2, MaxPlayers = 2, SupportsOnline = true, SupportsOffline = true,
            SupportsAI = true, CoverColor = "#EF4444", CoverImage = "cover_tanks.png", IconImage = "cover_tanks.png", Icon = "TK", IsActive = true
        },

        new()
        {
            Id = "sudoku", Name = "Sudoku", Slug = GameConstants.SlugSudoku,
            Description = "Completa el tablero 9x9 contra el reloj, mejora tu record o compite por turnos.",
            Category = GameConstants.CategoryMental, Difficulty = GameConstants.DifficultyMedium,
            MinPlayers = 1, MaxPlayers = 2, SupportsOnline = false, SupportsOffline = true,
            SupportsAI = false, CoverColor = "#2563EB", CoverImage = "cover_sudoku.png", IconImage = "cover_sudoku.png", Icon = "S9", IsActive = true
        },

        new()
        {
            Id = "chess", Name = "Ajedrez", Slug = GameConstants.SlugChess,
            Description = "Ajedrez local o en sala, con IA de tres niveles para entrenar.",
            Category = GameConstants.CategoryStrategy, Difficulty = GameConstants.DifficultyHard,
            MinPlayers = 2, MaxPlayers = 2, SupportsOnline = true, SupportsOffline = true,
            SupportsAI = true, CoverColor = "#111827", CoverImage = "cover_chess.png", IconImage = "cover_chess.png", Icon = "CH", IsActive = true
        },

        new()
        {
            Id = "word_search", Name = "Sopa de Letras", Slug = GameConstants.SlugWordSearch,
            Description = "Encuentra todas las palabras tematicas contra tiempo o en carrera local.",
            Category = GameConstants.CategoryMental, Difficulty = GameConstants.DifficultyEasy,
            MinPlayers = 1, MaxPlayers = 2, SupportsOnline = false, SupportsOffline = true,
            SupportsAI = false, CoverColor = "#0F766E", CoverImage = "cover_wordsearch.png", IconImage = "cover_wordsearch.png", Icon = "ABC", IsActive = true
        },

        new()
        {
            Id = "air_hockey", Name = "Air Hockey", Slug = GameConstants.SlugAirHockey,
            Description = "Mesa neon con puck fisico, control tactil, IA y duelos locales a siete goles.",
            Category = GameConstants.CategoryArcade, Difficulty = GameConstants.DifficultyMedium,
            MinPlayers = 1, MaxPlayers = 2, SupportsOnline = true, SupportsOffline = true,
            SupportsAI = true, CoverColor = "#38BDF8", CoverImage = "cover_air_hockey.png", IconImage = "cover_air_hockey.png", Icon = "AH", IsActive = true
        }
    };
}
