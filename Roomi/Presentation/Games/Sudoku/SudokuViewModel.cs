using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Games.Sudoku;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(Difficulty), "difficulty")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class SudokuViewModel : ObservableObject, IDisposable
{
    private readonly Dictionary<string, (string Puzzle, string Solution)> _puzzles = new()
    {
        ["Facil"] = (
            "530070000600195000098000060800060003400803001700020006060000280000419005000080079",
            "534678912672195348198342567859761423426853791713924856961537284287419635345286179"),
        ["Normal"] = (
            "000260701680070090190004500820100040004602900050003028009300074040050036703018000",
            "435269781682571493197834562826195347374682915951743628519326874248957136763418259"),
        ["Dificil"] = (
            "000000907000420180000705026100904000050000040000507009920108000034059000507000000",
            "462831957795426183381795426173984265659312748248567319926178534834259671517643892"),
    };

    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private readonly System.Timers.Timer _timer = new(1000);
    private DateTime _startedAt;
    private int _selectedIndex = -1;
    private int _player1Seconds;
    private bool _initialized;
    private bool _isOwner;
    private bool _onlineInitialized;
    private IDisposable? _boardListener;
    private IDisposable? _completionListener;

    [ObservableProperty] private string gameId = GameConstants.SlugSudoku;
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private string difficulty = "Normal";
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private ObservableCollection<SudokuCell> cells = [];
    [ObservableProperty] private string elapsedTime = "00:00";
    [ObservableProperty] private string statusMessage = "Completa el tablero sin errores";
    [ObservableProperty] private string recordText = "Récord: --";
    [ObservableProperty] private bool isRoundComplete;
    [ObservableProperty] private bool canContinueRace;
    [ObservableProperty] private string roundTitle = "Sudoku";
    [ObservableProperty] private string roundDetail = string.Empty;
    [ObservableProperty] private string primaryActionText = "Jugar de nuevo";
    [ObservableProperty] private int currentPlayerNumber = 1;

    public ObservableCollection<NumberChoice> Numbers { get; } = new(
        Enumerable.Range(1, 9).Select(n => new NumberChoice(n)));

    public string CurrentPlayerName => CurrentPlayerNumber == 1 ? Player1Name : Player2Name;
    public bool IsRaceMode => Mode == GameConstants.ModeLocalMultiplayer;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public string ModeLabel => IsRaceMode ? $"Carrera: {CurrentPlayerName}" : IsOnlineMode ? "En línea" : "Contra tiempo";

    public SudokuViewModel(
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

    partial void OnDifficultyChanged(string value) => LoadRecord();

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
                var puzzle = GetPuzzle();
                await _realtime.SetAsync($"rooms/{RoomId}/gameState", new
                {
                    puzzle = puzzle.Puzzle,
                    solution = puzzle.Solution,
                    gameStarted = true,
                    p1Done = false, p2Done = false,
                    p1Time = 0, p2Time = 0
                });
                StartBoardFromPuzzle(puzzle.Puzzle, puzzle.Solution);
            }
            else
            {
                StatusMessage = "Esperando al anfitrión...";
                _boardListener = _realtime.Listen<Dictionary<string, object>>(
                    $"rooms/{RoomId}/gameState",
                    state =>
                    {
                        if (state == null || Cells.Count > 0) return;
                        bool started = Convert.ToBoolean(state.GetValueOrDefault("gameStarted") ?? false);
                        if (!started) return;

                        string puz = state.GetValueOrDefault("puzzle")?.ToString() ?? string.Empty;
                        string sol = state.GetValueOrDefault("solution")?.ToString() ?? string.Empty;
                        if (puz.Length != 81) return;

                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            _boardListener?.Dispose();
                            _boardListener = null;
                            StartBoardFromPuzzle(puz, sol);
                        });
                    },
                    intervalMs: 500);
            }

            StartCompletionListener();
        }
        catch { }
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

    private void StartBoardFromPuzzle(string puzzle, string solution)
    {
        var next = new ObservableCollection<SudokuCell>();
        for (int i = 0; i < puzzle.Length && i < 81; i++)
        {
            int value = puzzle[i] - '0';
            int sol = i < solution.Length ? solution[i] - '0' : 0;
            next.Add(new SudokuCell(i, value, sol));
        }

        Cells = next;
        _selectedIndex = -1;
        IsRoundComplete = false;
        CanContinueRace = false;
        PrimaryActionText = "Volver";
        StatusMessage = IsOnlineMode
            ? "Carrera online: termina primero"
            : $"Turno de {CurrentPlayerName}: termina lo más rápido posible";
        ElapsedTime = "00:00";
        LoadRecord();
        _startedAt = DateTime.UtcNow;
        _timer.Stop();
        _timer.Start();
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
        if (index < 0 || index >= Cells.Count || IsRoundComplete) return;

        foreach (var cell in Cells)
            cell.IsSelected = false;

        _selectedIndex = index;
        Cells[index].IsSelected = true;
        StatusMessage = Cells[index].IsGiven
            ? "Ese numero ya viene en el tablero"
            : $"Casilla {Cells[index].Row + 1},{Cells[index].Column + 1}";
    }

    [RelayCommand]
    private async Task EnterNumber(int number)
    {
        if (_selectedIndex < 0 || _selectedIndex >= Cells.Count || IsRoundComplete) return;

        var cell = Cells[_selectedIndex];
        if (cell.IsGiven) return;

        cell.Value = number;
        cell.IsInvalid = cell.Solution != number;
        StatusMessage = cell.IsInvalid ? "Ese numero no encaja" : "Bien";

        if (Cells.All(c => c.Value == c.Solution))
        {
            if (IsOnlineMode)
                await CompleteOnlineRoundAsync();
            else
                CompleteRound();
        }
    }

    [RelayCommand]
    private void ClearCell()
    {
        if (_selectedIndex < 0 || _selectedIndex >= Cells.Count || IsRoundComplete) return;

        var cell = Cells[_selectedIndex];
        if (cell.IsGiven) return;
        cell.Value = 0;
        cell.IsInvalid = false;
        StatusMessage = "Casilla limpia";
    }

    [RelayCommand]
    private void CheckBoard()
    {
        foreach (var cell in Cells.Where(c => !c.IsGiven && c.Value != 0))
            cell.IsInvalid = cell.Value != cell.Solution;

        StatusMessage = Cells.Any(c => c.IsInvalid)
            ? "Hay numeros por corregir"
            : "Todo lo escrito va bien";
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
        var puzzle = GetPuzzle();
        StartBoardFromPuzzle(puzzle.Puzzle, puzzle.Solution);

        StatusMessage = IsRaceMode
            ? $"Turno de {CurrentPlayerName}: termina lo más rápido posible"
            : "Completa el tablero sin errores";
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
                RoundTitle = $"¡Primero! Gana {myName}";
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

    private async void CompleteRound()
    {
        _timer.Stop();
        int seconds = (int)(DateTime.UtcNow - _startedAt).TotalSeconds;
        IsRoundComplete = true;

        if (!IsRaceMode)
        {
            SaveRecord(seconds);
            RoundTitle = "Sudoku completado";
            RoundDetail = $"Tiempo: {FormatTime(seconds)}";
            PrimaryActionText = "Jugar de nuevo";
            try { await SaveMatchAsync(GameConstants.ResultWin, seconds); } catch { }
            return;
        }

        if (CurrentPlayerNumber == 1)
        {
            _player1Seconds = seconds;
            CanContinueRace = true;
            RoundTitle = $"{Player1Name} terminó";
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
            GameId = GameConstants.SlugSudoku,
            GameName = "Sudoku",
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
                    Score = Math.Max(1, 1000 - seconds),
                    Result = result
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    private (string Puzzle, string Solution) GetPuzzle()
    {
        var key = NormalizeDifficulty();
        try
        {
            return SudokuGenerator.CreatePuzzle(key);
        }
        catch
        {
            return _puzzles.TryGetValue(key, out var puzzle) ? puzzle : _puzzles["Normal"];
        }
    }

    private string NormalizeDifficulty()
    {
        var value = (Difficulty ?? string.Empty).ToLowerInvariant();
        if (value.Contains("fac") || value.Contains("fác") || value.Contains("easy")) return "Facil";
        if (value.Contains("dif") || value.Contains("difí") || value.Contains("hard")) return "Dificil";
        return "Normal";
    }

    private void LoadRecord()
    {
        var best = Preferences.Get($"sudoku_best_{NormalizeDifficulty()}", 0);
        RecordText = best > 0 ? $"Récord: {FormatTime(best)}" : "Récord: --";
    }

    private void SaveRecord(int seconds)
    {
        var key = $"sudoku_best_{NormalizeDifficulty()}";
        var best = Preferences.Get(key, 0);
        if (best == 0 || seconds < best)
        {
            Preferences.Set(key, seconds);
            RecordText = $"Nuevo récord: {FormatTime(seconds)}";
        }
        else
        {
            RecordText = $"Récord: {FormatTime(best)}";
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

internal static class SudokuGenerator
{
    private static readonly Random Random = new();

    public static (string Puzzle, string Solution) CreatePuzzle(string difficulty)
    {
        var solution = CreateSolvedBoard();
        var puzzle = (int[])solution.Clone();
        int targetClues = difficulty switch
        {
            "Facil" => 42,
            "Dificil" => 28,
            _ => 34
        };

        var positions = Enumerable.Range(0, 81).OrderBy(_ => Random.Next()).ToList();
        foreach (int position in positions)
        {
            if (puzzle.Count(n => n != 0) <= targetClues) break;

            int backup = puzzle[position];
            puzzle[position] = 0;

            var copy = (int[])puzzle.Clone();
            if (CountSolutions(copy, limit: 2) != 1)
                puzzle[position] = backup;
        }

        return (ToText(puzzle), ToText(solution));
    }

    private static int[] CreateSolvedBoard()
    {
        var board = new int[81];
        Fill(board, 0);
        return board;
    }

    private static bool Fill(int[] board, int index)
    {
        if (index >= 81) return true;
        if (board[index] != 0) return Fill(board, index + 1);

        foreach (int number in Enumerable.Range(1, 9).OrderBy(_ => Random.Next()))
        {
            if (!CanPlace(board, index, number)) continue;

            board[index] = number;
            if (Fill(board, index + 1)) return true;
            board[index] = 0;
        }

        return false;
    }

    private static int CountSolutions(int[] board, int limit)
    {
        int index = FindBestEmpty(board);
        if (index < 0) return 1;

        int count = 0;
        for (int number = 1; number <= 9; number++)
        {
            if (!CanPlace(board, index, number)) continue;

            board[index] = number;
            count += CountSolutions(board, limit);
            board[index] = 0;
            if (count >= limit) return count;
        }

        return count;
    }

    private static int FindBestEmpty(int[] board)
    {
        int best = -1;
        int bestOptions = 10;

        for (int i = 0; i < 81; i++)
        {
            if (board[i] != 0) continue;

            int options = 0;
            for (int number = 1; number <= 9; number++)
            {
                if (CanPlace(board, i, number))
                    options++;
            }

            if (options < bestOptions)
            {
                best = i;
                bestOptions = options;
                if (options == 1) break;
            }
        }

        return best;
    }

    private static bool CanPlace(int[] board, int index, int number)
    {
        int row = index / 9;
        int col = index % 9;

        for (int i = 0; i < 9; i++)
        {
            if (board[row * 9 + i] == number) return false;
            if (board[i * 9 + col] == number) return false;
        }

        int boxRow = row / 3 * 3;
        int boxCol = col / 3 * 3;
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                if (board[(boxRow + r) * 9 + boxCol + c] == number)
                    return false;
            }
        }

        return true;
    }

    private static string ToText(int[] board) => string.Concat(board.Select(n => (char)('0' + n)));
}

public partial class SudokuCell : ObservableObject
{
    public SudokuCell(int index, int initialValue, int solution)
    {
        Index = index;
        Row = index / 9;
        Column = index % 9;
        Value = initialValue;
        Solution = solution;
        IsGiven = initialValue != 0;
    }

    public int Index { get; }
    public int Row { get; }
    public int Column { get; }
    public int Solution { get; }
    public bool IsGiven { get; }

    [ObservableProperty] private int value;
    [ObservableProperty] private bool isSelected;
    [ObservableProperty] private bool isInvalid;

    public string DisplayText => Value == 0 ? string.Empty : Value.ToString();
    public Color BackgroundColor => IsSelected ? Color.FromArgb("#2563EB") :
        IsInvalid ? Color.FromArgb("#7F1D1D") :
        IsGiven ? Color.FromArgb("#1F2937") : Color.FromArgb("#0B1220");
    public Color TextColor => IsGiven ? Color.FromArgb("#F8FAFC") :
        IsInvalid ? Color.FromArgb("#FECACA") : Color.FromArgb("#93C5FD");
    public Thickness CellMargin => new(Column % 3 == 0 ? 2 : 0.5, Row % 3 == 0 ? 2 : 0.5, 0.5, 0.5);

    partial void OnValueChanged(int value) => OnVisualChanged();
    partial void OnIsSelectedChanged(bool value) => OnVisualChanged();
    partial void OnIsInvalidChanged(bool value) => OnVisualChanged();

    private void OnVisualChanged()
    {
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(BackgroundColor));
        OnPropertyChanged(nameof(TextColor));
    }
}

public sealed class NumberChoice(int value)
{
    public int Value { get; } = value;
}
