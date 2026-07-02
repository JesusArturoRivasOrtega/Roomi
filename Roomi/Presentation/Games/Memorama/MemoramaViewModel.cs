using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Games.Memorama;

[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class MemoramaViewModel : ObservableObject
{
    private readonly MemoramaLogicService _logic = new();
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;

    private MemoramaCard? _firstFlipped;
    private bool _canFlip = true;
    private DateTime _startTime;
    private System.Timers.Timer? _timer;
    private int _player1Seconds;
    private int _player1Moves;
    private bool _isOwner;
    private bool _initialized;
    private IDisposable? _cardListener;
    private IDisposable? _completionListener;

    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string gameId = GameConstants.SlugMemorama;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private List<MemoramaCard> cards = new();
    [ObservableProperty] private int moves;
    [ObservableProperty] private int matchedPairs;
    [ObservableProperty] private int totalPairs = 8;
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private string elapsedTime = "00:00";
    [ObservableProperty] private string statusMessage = "Encuentra todos los pares";
    [ObservableProperty] private string medalEmoji = "OK";
    [ObservableProperty] private string medalLabel = "Completado";
    [ObservableProperty] private int bestMoves;
    [ObservableProperty] private string bestTime = "--";
    [ObservableProperty] private bool isNewRecord;
    [ObservableProperty] private bool isLevelPickerVisible = true;
    [ObservableProperty] private string levelLabel = "Normal";
    [ObservableProperty] private int columns = 4;
    [ObservableProperty] private int currentPlayerNumber = 1;
    [ObservableProperty] private bool canContinueRace;
    [ObservableProperty] private string raceDetail = string.Empty;
    [ObservableProperty] private string primaryActionText = "Jugar de nuevo";

    public string CurrentPlayerName => CurrentPlayerNumber == 1 ? Player1Name : Player2Name;
    public bool IsRaceMode => Mode == GameConstants.ModeLocalMultiplayer;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;

    public MemoramaViewModel(FirestoreMatchService matchService, FirestoreRoomService roomService,
        FirebaseRealtimeService realtime, IAuthService auth,
        OfflineSyncService offlineSync, IConnectivityService connectivity)
    {
        _matchService = matchService;
        _roomService = roomService;
        _realtime = realtime;
        _auth = auth;
        _offlineSync = offlineSync;
        _connectivity = connectivity;
        LoadBest();
    }

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsRaceMode));
        OnPropertyChanged(nameof(IsOnlineMode));
    }

    partial void OnCurrentPlayerNumberChanged(int value) => OnPropertyChanged(nameof(CurrentPlayerName));

    public async Task InitializeOnlineAsync()
    {
        if (_initialized) return;
        _initialized = true;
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

            IsLevelPickerVisible = false;
            TotalPairs = 8;
            Columns = 4;

            if (_isOwner)
            {
                var generatedCards = _logic.GenerateCards(TotalPairs);
                var keys = generatedCards.Select(c => c.Key).ToArray();
                await _realtime.SetAsync($"rooms/{RoomId}/gameState", new
                {
                    cardKeys = keys,
                    pairs = TotalPairs,
                    gameStarted = true,
                    p1Done = false, p2Done = false,
                    p1Time = 0, p2Time = 0
                });
                Cards = generatedCards;
                StartGameCommon();
            }
            else
            {
                StatusMessage = "Esperando al anfitrion...";
                _cardListener = _realtime.Listen<Dictionary<string, object>>(
                    $"rooms/{RoomId}/gameState",
                    state =>
                    {
                        if (state == null || Cards.Count > 0) return;
                        bool started = Convert.ToBoolean(state.GetValueOrDefault("gameStarted") ?? false);
                        if (!started) return;

                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            _cardListener?.Dispose();
                            _cardListener = null;

                            if (state.TryGetValue("cardKeys", out var keysRaw) && keysRaw is JArray keysArr)
                            {
                                var keys = keysArr.Select(k => k?.ToString() ?? string.Empty)
                                    .Where(k => !string.IsNullOrEmpty(k)).ToArray();
                                Cards = _logic.GenerateFromKeys(keys);
                            }

                            StartGameCommon();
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
        if (IsGameOver) return;

        bool opDone = _isOwner ? p2Done : p1Done;
        int opTime = _isOwner ? p2Time : p1Time;

        if (opDone)
        {
            _timer?.Stop();
            IsGameOver = true;
            string opName = _isOwner ? Player2Name : Player1Name;
            MedalLabel = $"Gana {opName}!";
            RaceDetail = $"{opName} termino en {FormatTime(opTime)}";
            StatusMessage = "El oponente termino primero";
            PrimaryActionText = "Volver";
        }
    }

    private void StartGameCommon()
    {
        Moves = 0;
        MatchedPairs = 0;
        IsGameOver = false;
        IsNewRecord = false;
        CanContinueRace = false;
        RaceDetail = string.Empty;
        PrimaryActionText = "Volver";
        StatusMessage = $"Carrera online: encuentra los pares primero";
        _firstFlipped = null;
        _canFlip = true;
        _startTime = DateTime.UtcNow;
        ElapsedTime = "00:00";
        StartTimer();
    }

    private void LoadBest()
    {
        BestMoves = Preferences.Get($"memorama_best_moves_{TotalPairs}", 0);
        var bestSec = Preferences.Get($"memorama_best_time_{TotalPairs}", 0);
        BestTime = bestSec > 0 ? $"{bestSec / 60:D2}:{bestSec % 60:D2}" : "--";
    }

    [RelayCommand]
    private void SelectLevel(string level)
    {
        switch ((level ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "easy":
            case "facil":
            case "fácil":
                TotalPairs = 6; Columns = 3; LevelLabel = "Fácil"; break;
            case "hard":
            case "dificil":
            case "difícil":
                TotalPairs = 12; Columns = 4; LevelLabel = "Difícil"; break;
            default: TotalPairs = 8; Columns = 4; LevelLabel = "Normal"; break;
        }

        CurrentPlayerNumber = 1;
        _player1Seconds = 0;
        _player1Moves = 0;
        LoadBest();
        IsLevelPickerVisible = false;
        StartGame();
    }

    public void StartGame()
    {
        if (IsLevelPickerVisible) return;
        Cards = _logic.GenerateCards(TotalPairs);
        Moves = 0;
        MatchedPairs = 0;
        IsGameOver = false;
        IsNewRecord = false;
        CanContinueRace = false;
        RaceDetail = string.Empty;
        PrimaryActionText = "Jugar de nuevo";
        StatusMessage = IsRaceMode
            ? $"Turno de {CurrentPlayerName}: encuentra los pares"
            : "Encuentra todos los pares";
        _firstFlipped = null;
        _canFlip = true;
        _startTime = DateTime.UtcNow;
        ElapsedTime = "00:00";
        StartTimer();
    }

    [RelayCommand]
    private async Task FlipCard(int index)
    {
        if (!_canFlip || index < 0 || index >= Cards.Count) return;
        var card = Cards[index];
        if (card.IsFlipped || card.IsMatched) return;

        card.IsFlipped = true;

        if (_firstFlipped == null)
        {
            _firstFlipped = card;
            return;
        }

        Moves++;
        _canFlip = false;
        var first = _firstFlipped;
        try
        {
            if (_logic.IsMatch(first, card))
            {
                await Task.Delay(220);
                first.IsMatched = true;
                card.IsMatched = true;
                MatchedPairs++;
                StatusMessage = $"Par ({MatchedPairs}/{TotalPairs})";

                if (_logic.IsGameOver(Cards))
                {
                    _timer?.Stop();
                    if (IsOnlineMode)
                        await CompleteOnlineRoundAsync();
                    else
                    {
                        CompleteRound();
                        try { await SaveMatch(); } catch { }
                    }
                }
            }
            else
            {
                await Task.Delay(650);
                first.IsFlipped = false;
                card.IsFlipped = false;
                StatusMessage = "No coinciden, sigue intentando";
            }
        }
        finally
        {
            _firstFlipped = null;
            _canFlip = true;
        }
    }

    private async Task CompleteOnlineRoundAsync()
    {
        int seconds = (int)(DateTime.UtcNow - _startTime).TotalSeconds;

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

            IsGameOver = true;
            string myName = _isOwner ? Player1Name : Player2Name;
            string opName = _isOwner ? Player2Name : Player1Name;

            if (opDone)
            {
                bool iWon = seconds < opTime || (seconds == opTime);
                MedalLabel = iWon ? $"Gana {myName}!" : $"Gana {opName}!";
                RaceDetail = $"{myName}: {FormatTime(seconds)}  |  {opName}: {FormatTime(opTime)}";
            }
            else
            {
                MedalLabel = $"Primero! Gana {myName}";
                RaceDetail = $"Tu tiempo: {FormatTime(seconds)}  |  Esperando a {opName}...";
            }

            MedalEmoji = "A+";
            PrimaryActionText = "Volver";
        }
        catch
        {
            IsGameOver = true;
            MedalLabel = "Completado";
            PrimaryActionText = "Volver";
        }
    }

    private void CompleteRound()
    {
        int seconds = (int)(DateTime.UtcNow - _startTime).TotalSeconds;
        ComputeMedal(seconds);
        IsGameOver = true;

        if (!IsRaceMode)
        {
            ComputeRecord(seconds);
            RaceDetail = $"Tiempo: {FormatTime(seconds)}";
            PrimaryActionText = "Jugar de nuevo";
            return;
        }

        if (CurrentPlayerNumber == 1)
        {
            _player1Seconds = seconds;
            _player1Moves = Moves;
            CanContinueRace = true;
            MedalLabel = $"{Player1Name} termino";
            RaceDetail = $"Tiempo: {FormatTime(seconds)} con {Moves} movs. Sigue {Player2Name}.";
            PrimaryActionText = "Turno de Jugador 2";
            return;
        }

        var player2Score = seconds * 100 + Moves;
        var player1Score = _player1Seconds * 100 + _player1Moves;
        var winner = player2Score < player1Score ? Player2Name :
            player2Score > player1Score ? Player1Name : "Empate";
        MedalLabel = winner == "Empate" ? "Empate" : $"Gana {winner}";
        RaceDetail = $"{Player1Name}: {FormatTime(_player1Seconds)} / {_player1Moves} movs  |  {Player2Name}: {FormatTime(seconds)} / {Moves} movs";
        PrimaryActionText = "Nueva carrera";
    }

    private void ComputeMedal(int seconds)
    {
        int optimal = TotalPairs;
        double ratio = optimal / (double)Math.Max(1, Moves);

        if (Moves <= optimal + 2 || ratio >= 0.85)
        {
            MedalEmoji = "A+";
            MedalLabel = "Memoria de oro";
        }
        else if (ratio >= 0.65)
        {
            MedalEmoji = "A";
            MedalLabel = "Excelente";
        }
        else if (ratio >= 0.45)
        {
            MedalEmoji = "B";
            MedalLabel = "Bien hecho";
        }
        else
        {
            MedalEmoji = "OK";
            MedalLabel = "Completado";
        }

        RaceDetail = $"Tiempo: {FormatTime(seconds)}";
    }

    private void ComputeRecord(int seconds)
    {
        var bestM = Preferences.Get($"memorama_best_moves_{TotalPairs}", 0);
        if (bestM == 0 || Moves < bestM)
        {
            Preferences.Set($"memorama_best_moves_{TotalPairs}", Moves);
            BestMoves = Moves;
            IsNewRecord = true;
        }

        var bestS = Preferences.Get($"memorama_best_time_{TotalPairs}", 0);
        if (bestS == 0 || seconds < bestS)
        {
            Preferences.Set($"memorama_best_time_{TotalPairs}", seconds);
            BestTime = FormatTime(seconds);
            IsNewRecord = true;
        }
    }

    private void StartTimer()
    {
        _timer?.Dispose();
        _timer = new System.Timers.Timer(1000);
        _timer.Elapsed += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - _startTime;
            MainThread.BeginInvokeOnMainThread(() =>
                ElapsedTime = $"{(int)elapsed.TotalMinutes:D2}:{elapsed.Seconds:D2}");
        };
        _timer.Start();
    }

    private async Task SaveMatch()
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var duration = (int)(DateTime.UtcNow - _startTime).TotalSeconds;
        var match = new MatchModel
        {
            GameId = GameConstants.SlugMemorama,
            GameName = "Memorama",
            Mode = string.IsNullOrWhiteSpace(TournamentId) ? Mode : GameConstants.ModeTournament,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            DurationSeconds = duration,
            Players = new()
            {
                new()
                {
                    Uid = user.Uid, Username = user.Username,
                    Avatar = user.Avatar, Score = Moves, Result = GameConstants.ResultWin
                }
            }
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    public void StopTimer() => _timer?.Stop();

    public void ResumeTimer()
    {
        if (IsGameOver || IsLevelPickerVisible || Cards.Count == 0) return;
        _timer?.Stop();
        _timer?.Start();
    }

    public void OnDisappearing()
    {
        StopTimer();
        _cardListener?.Dispose();
        _cardListener = null;
        _completionListener?.Dispose();
        _completionListener = null;
        _initialized = false;
    }

    [RelayCommand]
    private void Restart()
    {
        if (IsRaceMode)
        {
            CurrentPlayerNumber = 1;
            _player1Seconds = 0;
            _player1Moves = 0;
        }
        StartGame();
    }

    [RelayCommand]
    private void ContinueRace()
    {
        if (!CanContinueRace) return;
        CurrentPlayerNumber = 2;
        StartGame();
    }

    [RelayCommand]
    private void ChangeLevel()
    {
        _timer?.Stop();
        IsGameOver = false;
        IsLevelPickerVisible = true;
    }

    [RelayCommand]
    private async Task Exit()
    {
        OnDisappearing();
        await Shell.Current.GoToAsync("..");
    }

    private static string FormatTime(int seconds) => $"{seconds / 60:D2}:{seconds % 60:D2}";
}
