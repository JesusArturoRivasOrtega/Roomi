using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Games.WordSearch;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class WordSearchViewModel : ObservableObject, IDisposable
{
    private const int BoardSize = 10;
    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private readonly System.Timers.Timer _timer = new(1000);
    private readonly List<WordCell> _selectedCells = [];
    private static readonly Random Random = new();
    private static readonly string[] WordColors =
    [
        "#EF4444", "#F59E0B", "#22C55E", "#06B6D4",
        "#3B82F6", "#8B5CF6", "#EC4899", "#84CC16"
    ];
    private static readonly WordTheme[] Themes =
    [
        new("Animales", [
            new("GATO", "Dice miau"),
            new("PERRO", "Cuida la casa"),
            new("PATO", "Nada en el lago"),
            new("OSO", "Animal grande"),
            new("RANA", "Salta y croa"),
            new("PEZ", "Vive en agua"),
            new("LEON", "Rey de la selva"),
            new("AVE", "Tiene alas")
        ]),
        new("Comida", [
            new("PAN", "Va con mantequilla"),
            new("SOPA", "Se come con cuchara"),
            new("TACO", "Tortilla con relleno"),
            new("PIZZA", "Tiene queso"),
            new("MANGO", "Fruta amarilla"),
            new("ARROZ", "Grano blanco"),
            new("PASTA", "Fideos"),
            new("QUESO", "Va en quesadillas")
        ]),
        new("Juegos", [
            new("DADO", "Cubo con puntos"),
            new("CARTA", "Se baraja"),
            new("REY", "Pieza de ajedrez"),
            new("TANQUE", "Dispara en arena"),
            new("ROBOT", "Maquina amiga"),
            new("RETO", "Desafio"),
            new("NIVEL", "Etapa del juego"),
            new("PUNTO", "Suma marcador")
        ]),
        new("Escuela", [
            new("LIBRO", "Se lee"),
            new("LAPIZ", "Sirve para escribir"),
            new("MESA", "Tiene patas"),
            new("MAPA", "Muestra lugares"),
            new("CLASE", "Hora de aprender"),
            new("REGLA", "Mide lineas"),
            new("PAPEL", "Hoja para notas"),
            new("TAREA", "Se entrega")
        ])
    ];

    private DateTime _startedAt;
    private int _player1Seconds;
    private bool _initialized;
    private bool _isOwner;
    private bool _onlineInitialized;
    private IDisposable? _boardListener;
    private IDisposable? _completionListener;

    [ObservableProperty] private string gameId = GameConstants.SlugWordSearch;
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private ObservableCollection<WordCell> cells = [];
    [ObservableProperty] private ObservableCollection<WordTarget> words = [];
    [ObservableProperty] private string elapsedTime = "00:00";
    [ObservableProperty] private string statusMessage = "Encuentra las palabras";
    [ObservableProperty] private string themeName = "Tema";
    [ObservableProperty] private string recordText = "Record: --";
    [ObservableProperty] private bool isRoundComplete;
    [ObservableProperty] private bool canContinueRace;
    [ObservableProperty] private string roundTitle = "Sopa de Letras";
    [ObservableProperty] private string roundDetail = string.Empty;
    [ObservableProperty] private string primaryActionText = "Jugar de nuevo";
    [ObservableProperty] private int currentPlayerNumber = 1;

    public int FoundCount => Words.Count(w => w.IsFound);
    public int TotalWords => Words.Count;
    public string ProgressText => $"{FoundCount}/{TotalWords}";
    public string CurrentPlayerName => CurrentPlayerNumber == 1 ? Player1Name : Player2Name;
    public bool IsRaceMode => Mode == GameConstants.ModeLocalMultiplayer;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public string ModeLabel => IsRaceMode ? $"Carrera: {CurrentPlayerName}" : IsOnlineMode ? "En línea" : "Contra tiempo";

    public WordSearchViewModel(
        FirestoreRoomService roomService,
        FirebaseRealtimeService realtime,
        IAuthService auth,
        FirestoreMatchService matchService,
        OfflineSyncService offlineSync,
        IConnectivityService connectivity)
    {
        _roomService = roomService;
        _realtime = realtime;
        _auth = auth;
        _matchService = matchService;
        _offlineSync = offlineSync;
        _connectivity = connectivity;

        _timer.Elapsed += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - _startedAt;
            MainThread.BeginInvokeOnMainThread(() =>
                ElapsedTime = $"{(int)elapsed.TotalMinutes:D2}:{elapsed.Seconds:D2}");
        };
    }

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsRaceMode));
        OnPropertyChanged(nameof(IsOnlineMode));
        OnPropertyChanged(nameof(ModeLabel));
    }

    partial void OnCurrentPlayerNumberChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentPlayerName));
        OnPropertyChanged(nameof(ModeLabel));
    }

    public void EnsureStarted()
    {
        if (_initialized) return;
        _initialized = true;
        if (!IsOnlineMode)
            RestartSession();
    }

    public async Task InitializeOnlineAsync()
    {
        if (_onlineInitialized) return;
        _onlineInitialized = true;
        if (!IsOnlineMode || string.IsNullOrEmpty(RoomId)) return;

        try
        {
            var room = await _roomService.GetRoomAsync(RoomId);
            if (room != null && _auth.CurrentUid != null)
            {
                _isOwner = room.OwnerId == _auth.CurrentUid;
                var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
                var guest = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
                if (owner != null) Player1Name = owner.Username;
                if (guest != null) Player2Name = guest.Username;
            }

            if (_isOwner)
            {
                int themeIndex = Random.Next(Themes.Length);
                var theme = Themes[themeIndex];
                var wordTexts = theme.Words.Select(w => w.Text).ToArray();
                var grid = BuildGrid(wordTexts);
                var gridLetters = FlattenGrid(grid);

                await _realtime.SetAsync($"rooms/{RoomId}/gameState", new
                {
                    themeIndex,
                    gridLetters,
                    wordTexts,
                    gameStarted = true,
                    p1Done = false, p2Done = false,
                    p1Time = 0, p2Time = 0
                });

                ApplyBoardData(themeIndex, gridLetters, wordTexts);
            }
            else
            {
                StatusMessage = "Esperando al anfitrion...";
                _boardListener = _realtime.Listen<Dictionary<string, object>>(
                    $"rooms/{RoomId}/gameState",
                    state =>
                    {
                        if (state == null || Cells.Count > 0) return;
                        bool started = Convert.ToBoolean(state.GetValueOrDefault("gameStarted") ?? false);
                        if (!started) return;

                        int themeIdx = Convert.ToInt32(state.GetValueOrDefault("themeIndex") ?? 0);
                        string letters = state.GetValueOrDefault("gridLetters")?.ToString() ?? string.Empty;
                        if (letters.Length != BoardSize * BoardSize) return;

                        string[] wTexts = [];
                        if (state.TryGetValue("wordTexts", out var wRaw) && wRaw is JArray wArr)
                            wTexts = wArr.Select(w => w?.ToString() ?? string.Empty).ToArray();

                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            _boardListener?.Dispose();
                            _boardListener = null;
                            ApplyBoardData(themeIdx, letters, wTexts);
                        });
                    },
                    intervalMs: 500);
            }

            StartCompletionListener();
        }
        catch { }
    }

    private void ApplyBoardData(int themeIndex, string gridLetters, string[] wordTexts)
    {
        var theme = Themes[Math.Clamp(themeIndex, 0, Themes.Length - 1)];
        ThemeName = $"Tema: {theme.Name}";

        var wordList = new ObservableCollection<WordTarget>();
        for (int i = 0; i < wordTexts.Length; i++)
        {
            var hint = theme.Words.FirstOrDefault(w => w.Text == wordTexts[i])?.Hint ?? wordTexts[i];
            wordList.Add(new WordTarget(wordTexts[i], hint, WordColors[i % WordColors.Length]));
        }
        Words = wordList;

        var next = new ObservableCollection<WordCell>();
        for (int row = 0; row < BoardSize; row++)
        {
            for (int col = 0; col < BoardSize; col++)
            {
                int idx = row * BoardSize + col;
                char letter = idx < gridLetters.Length ? gridLetters[idx] : 'A';
                next.Add(new WordCell(idx, row, col, letter));
            }
        }
        Cells = next;

        _selectedCells.Clear();
        IsRoundComplete = false;
        CanContinueRace = false;
        PrimaryActionText = "Volver";
        StatusMessage = "Carrera online: encuentra todo primero";
        LoadRecord();
        OnPropertyChanged(nameof(FoundCount));
        OnPropertyChanged(nameof(TotalWords));
        OnPropertyChanged(nameof(ProgressText));
        ElapsedTime = "00:00";
        _startedAt = DateTime.UtcNow;
        _timer.Stop();
        _timer.Start();
    }

    private void StartCompletionListener()
    {
        _completionListener = _realtime.Listen<Dictionary<string, object>>(
            $"rooms/{RoomId}/gameState",
            state =>
            {
                if (state == null) return;
                bool p1Done = Convert.ToBoolean(state.GetValueOrDefault("p1Done") ?? false);
                bool p2Done = Convert.ToBoolean(state.GetValueOrDefault("p2Done") ?? false);
                int p1Time = Convert.ToInt32(state.GetValueOrDefault("p1Time") ?? 0);
                int p2Time = Convert.ToInt32(state.GetValueOrDefault("p2Time") ?? 0);
                MainThread.BeginInvokeOnMainThread(() =>
                    HandleOnlineCompletion(p1Done, p2Done, p1Time, p2Time));
            },
            intervalMs: 1000);
    }

    private void HandleOnlineCompletion(bool p1Done, bool p2Done, int p1Time, int p2Time)
    {
        if (IsRoundComplete) return;

        bool opDone = _isOwner ? p2Done : p1Done;
        int opTime = _isOwner ? p2Time : p1Time;

        if (opDone)
        {
            _timer.Stop();
            IsRoundComplete = true;
            string opName = _isOwner ? Player2Name : Player1Name;
            RoundTitle = $"Gana {opName}!";
            RoundDetail = $"{opName} termino en {FormatTime(opTime)}";
            PrimaryActionText = "Volver";
        }
    }

    public void StopTimer() => _timer.Stop();

    public void ResumeTimer()
    {
        if (!_initialized || IsRoundComplete || Cells.Count == 0) return;
        _timer.Stop();
        _timer.Start();
    }

    public void OnDisappearing()
    {
        StopTimer();
        _boardListener?.Dispose();
        _boardListener = null;
        _completionListener?.Dispose();
        _completionListener = null;
        _initialized = false;
        _onlineInitialized = false;
    }

    [RelayCommand]
    private void SelectCell(int index)
    {
        BeginSelection(index);
        EndSelection();
    }

    public void BeginSelection(int index)
    {
        ClearSelection();
        AddSelectionIndex(index);
    }

    public void DragSelection(int index)
    {
        if (_selectedCells.Count == 0)
        {
            BeginSelection(index);
            return;
        }

        if (index < 0 || index >= Cells.Count || IsRoundComplete) return;

        var first = _selectedCells[0];
        var current = Cells[index];
        int rowDelta = current.Row - first.Row;
        int colDelta = current.Column - first.Column;

        int stepRow = Math.Sign(rowDelta);
        int stepCol = Math.Sign(colDelta);
        bool aligned = rowDelta == 0 || colDelta == 0 || Math.Abs(rowDelta) == Math.Abs(colDelta);
        if (!aligned) return;

        int length = Math.Max(Math.Abs(rowDelta), Math.Abs(colDelta)) + 1;
        var path = new List<WordCell>();
        for (int i = 0; i < length; i++)
        {
            int row = first.Row + stepRow * i;
            int col = first.Column + stepCol * i;
            if (row < 0 || row >= BoardSize || col < 0 || col >= BoardSize) return;
            path.Add(Cells[row * BoardSize + col]);
        }

        foreach (var cell in _selectedCells)
            cell.IsSelected = false;
        _selectedCells.Clear();

        foreach (var cell in path)
        {
            cell.IsSelected = true;
            _selectedCells.Add(cell);
        }
    }

    public async Task EndSelectionAsync()
    {
        if (_selectedCells.Count == 0) return;

        var selectedText = string.Concat(_selectedCells.Select(c => c.Letter));
        var reversed = new string(selectedText.Reverse().ToArray());
        var match = Words.FirstOrDefault(w => !w.IsFound && (w.Text == selectedText || w.Text == reversed));
        if (match != null)
        {
            match.IsFound = true;
            foreach (var selected in _selectedCells)
            {
                selected.IsSelected = false;
                selected.IsFound = true;
                selected.FoundColor = match.ColorHex;
            }

            _selectedCells.Clear();
            StatusMessage = $"Encontraste {match.Text}";
            OnPropertyChanged(nameof(FoundCount));
            OnPropertyChanged(nameof(ProgressText));

            if (Words.All(w => w.IsFound))
            {
                if (IsOnlineMode)
                    await CompleteOnlineRoundAsync();
                else
                    CompleteRound();
            }
            return;
        }

        StatusMessage = "Suelta sobre una palabra completa";
        ClearSelection();
    }

    public void EndSelection()
    {
        _ = EndSelectionAsync();
    }

    private void AddSelectionIndex(int index)
    {
        if (index < 0 || index >= Cells.Count || IsRoundComplete) return;
        var cell = Cells[index];
        if (_selectedCells.Contains(cell)) return;
        cell.IsSelected = true;
        _selectedCells.Add(cell);
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var cell in _selectedCells)
            cell.IsSelected = false;
        _selectedCells.Clear();
    }

    [RelayCommand]
    private void RestartSession()
    {
        CurrentPlayerNumber = 1;
        _player1Seconds = 0;
        StartBoard();
    }

    [RelayCommand]
    private void ContinueRace()
    {
        if (!CanContinueRace) return;
        CurrentPlayerNumber = 2;
        StartBoard();
    }

    [RelayCommand]
    private async Task Exit()
    {
        OnDisappearing();
        await Shell.Current.GoToAsync("..");
    }

    private void StartBoard()
    {
        _selectedCells.Clear();
        var theme = Themes[Random.Next(Themes.Length)];
        ThemeName = $"Tema: {theme.Name}";
        Words = new ObservableCollection<WordTarget>(
            theme.Words.Select((w, i) => new WordTarget(w.Text, w.Hint, WordColors[i % WordColors.Length])));

        var grid = BuildGrid(Words.Select(w => w.Text).ToArray());
        var next = new ObservableCollection<WordCell>();
        for (int row = 0; row < BoardSize; row++)
        {
            for (int col = 0; col < BoardSize; col++)
                next.Add(new WordCell(row * BoardSize + col, row, col, grid[row, col]));
        }

        Cells = next;
        IsRoundComplete = false;
        CanContinueRace = false;
        PrimaryActionText = "Jugar de nuevo";
        StatusMessage = IsRaceMode
            ? $"Turno de {CurrentPlayerName}: encuentra todo primero"
            : $"Pistas de {theme.Name.ToLowerInvariant()}";
        LoadRecord();
        OnPropertyChanged(nameof(FoundCount));
        OnPropertyChanged(nameof(TotalWords));
        OnPropertyChanged(nameof(ProgressText));

        ElapsedTime = "00:00";
        _startedAt = DateTime.UtcNow;
        _timer.Stop();
        _timer.Start();
    }

    private async Task CompleteOnlineRoundAsync()
    {
        _timer.Stop();
        int seconds = (int)(DateTime.UtcNow - _startedAt).TotalSeconds;

        try
        {
            var currentState = await _realtime.GetAsync<Dictionary<string, object>>($"rooms/{RoomId}/gameState");
            bool opDone = _isOwner
                ? Convert.ToBoolean(currentState?.GetValueOrDefault("p2Done") ?? false)
                : Convert.ToBoolean(currentState?.GetValueOrDefault("p1Done") ?? false);
            int opTime = _isOwner
                ? Convert.ToInt32(currentState?.GetValueOrDefault("p2Time") ?? 0)
                : Convert.ToInt32(currentState?.GetValueOrDefault("p1Time") ?? 0);

            if (_isOwner)
                await _realtime.UpdateAsync($"rooms/{RoomId}/gameState",
                    new Dictionary<string, object> { ["p1Done"] = true, ["p1Time"] = seconds });
            else
                await _realtime.UpdateAsync($"rooms/{RoomId}/gameState",
                    new Dictionary<string, object> { ["p2Done"] = true, ["p2Time"] = seconds });

            IsRoundComplete = true;
            string myName = _isOwner ? Player1Name : Player2Name;
            string opName = _isOwner ? Player2Name : Player1Name;

            if (opDone)
            {
                bool iWon = seconds <= opTime;
                RoundTitle = iWon ? $"Gana {myName}!" : $"Gana {opName}!";
                RoundDetail = $"{myName}: {FormatTime(seconds)}  |  {opName}: {FormatTime(opTime)}";
            }
            else
            {
                RoundTitle = $"Primero! Gana {myName}";
                RoundDetail = $"Tu tiempo: {FormatTime(seconds)}  |  Esperando a {opName}...";
            }

            PrimaryActionText = "Volver";
        }
        catch
        {
            IsRoundComplete = true;
            RoundTitle = "Completado";
            PrimaryActionText = "Volver";
        }
    }

    private static char[,] BuildGrid(string[] words)
    {
        var grid = new char[BoardSize, BoardSize];
        foreach (var word in words.OrderByDescending(w => w.Length))
            PlaceWord(grid, word);

        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        for (int row = 0; row < BoardSize; row++)
        {
            for (int col = 0; col < BoardSize; col++)
            {
                if (grid[row, col] == '\0')
                    grid[row, col] = alphabet[Random.Next(alphabet.Length)];
            }
        }

        return grid;
    }

    private static string FlattenGrid(char[,] grid)
    {
        var sb = new System.Text.StringBuilder(BoardSize * BoardSize);
        for (int r = 0; r < BoardSize; r++)
            for (int c = 0; c < BoardSize; c++)
                sb.Append(grid[r, c]);
        return sb.ToString();
    }

    private static void PlaceWord(char[,] grid, string word)
    {
        var directions = new[] { (0, 1), (1, 0), (1, 1), (-1, 1) };
        for (int attempt = 0; attempt < 120; attempt++)
        {
            var (dr, dc) = directions[Random.Next(directions.Length)];
            int row = Random.Next(BoardSize);
            int col = Random.Next(BoardSize);
            if (!CanPlace(grid, word, row, col, dr, dc)) continue;

            for (int i = 0; i < word.Length; i++)
                grid[row + dr * i, col + dc * i] = word[i];
            return;
        }

        for (int row = 0; row < BoardSize; row++)
        {
            for (int col = 0; col <= BoardSize - word.Length; col++)
            {
                if (!CanPlace(grid, word, row, col, 0, 1)) continue;
                for (int i = 0; i < word.Length; i++)
                    grid[row, col + i] = word[i];
                return;
            }
        }
    }

    private static bool CanPlace(char[,] grid, string word, int row, int col, int dr, int dc)
    {
        int endRow = row + dr * (word.Length - 1);
        int endCol = col + dc * (word.Length - 1);
        if (endRow < 0 || endRow >= BoardSize || endCol < 0 || endCol >= BoardSize)
            return false;

        for (int i = 0; i < word.Length; i++)
        {
            char current = grid[row + dr * i, col + dc * i];
            if (current != '\0' && current != word[i])
                return false;
        }

        return true;
    }

    private async void CompleteRound()
    {
        _timer.Stop();
        int seconds = (int)(DateTime.UtcNow - _startedAt).TotalSeconds;
        IsRoundComplete = true;

        if (!IsRaceMode)
        {
            SaveRecord(seconds);
            RoundTitle = "Sopa completada";
            RoundDetail = $"Tiempo: {FormatTime(seconds)}";
            PrimaryActionText = "Jugar de nuevo";
            try { await SaveMatchAsync(GameConstants.ResultWin, seconds); } catch { }
            return;
        }

        if (CurrentPlayerNumber == 1)
        {
            _player1Seconds = seconds;
            CanContinueRace = true;
            RoundTitle = $"{Player1Name} termino";
            RoundDetail = $"Tiempo: {FormatTime(seconds)}. Sigue {Player2Name}.";
            PrimaryActionText = "Turno de Jugador 2";
            return;
        }

        string winner = seconds < _player1Seconds ? Player2Name :
            seconds > _player1Seconds ? Player1Name : "Empate";
        RoundTitle = winner == "Empate" ? "Empate" : $"Gana {winner}";
        RoundDetail = $"{Player1Name}: {FormatTime(_player1Seconds)}  |  {Player2Name}: {FormatTime(seconds)}";
        PrimaryActionText = "Nueva carrera";
        try
        {
            await SaveMatchAsync(
                winner == "Empate" ? GameConstants.ResultDraw :
                winner == Player1Name ? GameConstants.ResultWin : GameConstants.ResultLoss,
                seconds);
        }
        catch { }
    }

    private async Task SaveMatchAsync(string result, int seconds)
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var match = new MatchModel
        {
            GameId = GameConstants.SlugWordSearch,
            GameName = "Sopa de Letras",
            Mode = string.IsNullOrWhiteSpace(TournamentId) ? Mode : GameConstants.ModeTournament,
            RoomId = IsOnlineMode && !string.IsNullOrWhiteSpace(RoomId) ? RoomId : null,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            DurationSeconds = seconds,
            Players =
            [
                new()
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar,
                    Score = FoundCount,
                    Result = result
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    private void LoadRecord()
    {
        var best = Preferences.Get("wordsearch_best_time", 0);
        RecordText = best > 0 ? $"Record: {FormatTime(best)}" : "Record: --";
    }

    private void SaveRecord(int seconds)
    {
        var best = Preferences.Get("wordsearch_best_time", 0);
        if (best == 0 || seconds < best)
        {
            Preferences.Set("wordsearch_best_time", seconds);
            RecordText = $"Nuevo record: {FormatTime(seconds)}";
        }
        else
        {
            RecordText = $"Record: {FormatTime(best)}";
        }
    }

    private static string FormatTime(int seconds) => $"{seconds / 60:D2}:{seconds % 60:D2}";

    public void Dispose()
    {
        _timer.Dispose();
        _boardListener?.Dispose();
        _completionListener?.Dispose();
    }
}

public partial class WordCell : ObservableObject
{
    public WordCell(int index, int row, int column, char letter)
    {
        Index = index;
        Row = row;
        Column = column;
        Letter = letter.ToString();
    }

    public int Index { get; }
    public int Row { get; }
    public int Column { get; }
    public string Letter { get; }

    [ObservableProperty] private bool isSelected;
    [ObservableProperty] private bool isFound;
    [ObservableProperty] private string foundColor = "#047857";

    public Color BackgroundColor => IsFound ? Color.FromArgb(FoundColor) :
        IsSelected ? Color.FromArgb("#F59E0B") : Color.FromArgb("#111827");
    public Color TextColor => IsSelected ? Color.FromArgb("#111827") : Color.FromArgb("#F8FAFC");

    partial void OnIsSelectedChanged(bool value) => OnVisualChanged();
    partial void OnIsFoundChanged(bool value) => OnVisualChanged();
    partial void OnFoundColorChanged(string value) => OnVisualChanged();

    private void OnVisualChanged()
    {
        OnPropertyChanged(nameof(BackgroundColor));
        OnPropertyChanged(nameof(TextColor));
    }
}

internal sealed record ThemeWord(string Text, string Hint);

internal sealed record WordTheme(string Name, ThemeWord[] Words);

public partial class WordTarget(string text, string hint, string color) : ObservableObject
{
    public string Text { get; } = text;
    public string Hint { get; } = hint;
    public string ColorHex { get; } = color;

    [ObservableProperty] private bool isFound;

    public string DisplayText => IsFound ? $"✓ {Text}" : Text;
    public Color TextColor => IsFound ? Color.FromArgb(ColorHex) : Color.FromArgb("#94A3B8");
    public Color ChipColor => Color.FromArgb(ColorHex);

    partial void OnIsFoundChanged(bool value)
    {
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(TextColor));
        OnPropertyChanged(nameof(ChipColor));
    }
}
