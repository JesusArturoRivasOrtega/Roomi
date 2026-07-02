using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Games.FlappyBird;

[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class FlappyBirdViewModel : ObservableObject
{
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;

    private bool _isOwner;
    private bool _initialized;
    private IDisposable? _guestInputListener;
    private IDisposable? _ownerStateListener;
    private System.Timers.Timer? _syncTimer;
    private int _lastReceivedJumpCount;
    private DateTime _lastSyncPush = DateTime.MinValue;
    private int _isTickQueued;
    private int _isSyncInFlight;

    [ObservableProperty] private string mode = GameConstants.ModeOffline;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";

    [ObservableProperty] private double birdY = 300;
    [ObservableProperty] private double birdVelocity;
    [ObservableProperty] private double birdRotation;
    [ObservableProperty] private bool isBird1Dead;
    [ObservableProperty] private int score;

    [ObservableProperty] private double bird2Y = 300;
    [ObservableProperty] private double bird2Velocity;
    [ObservableProperty] private double bird2Rotation;
    [ObservableProperty] private bool isBird2Dead;
    [ObservableProperty] private int score2;

    [ObservableProperty] private int highScore;
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private bool isPlaying;
    [ObservableProperty] private bool isStarted;
    [ObservableProperty] private bool isNewRecord;
    [ObservableProperty] private string medalEmoji = "!";
    [ObservableProperty] private string medalLabel = "Sigue intentando";
    [ObservableProperty] private string winnerText = string.Empty;

    [ObservableProperty] private double pipe1X = 400;
    [ObservableProperty] private double pipe1GapY = 300;
    [ObservableProperty] private double pipe2X = 700;
    [ObservableProperty] private double pipe2GapY = 300;

    public bool IsTwoPlayer => Mode == GameConstants.ModeLocalMultiplayer || Mode == GameConstants.ModeOnline;
    public bool IsSinglePlayer => !IsTwoPlayer;
    public bool IsBird2Visible => IsTwoPlayer && !IsBird2Dead;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsTwoPlayer));
        OnPropertyChanged(nameof(IsSinglePlayer));
        OnPropertyChanged(nameof(IsBird2Visible));
        OnPropertyChanged(nameof(IsOnlineMode));
    }

    partial void OnIsBird2DeadChanged(bool value) => OnPropertyChanged(nameof(IsBird2Visible));

    public double Pipe1TopHeight => Math.Max(10, Pipe1GapY - GapHeight / 2);
    public double Pipe1BottomY => Pipe1GapY + GapHeight / 2;
    public double Pipe1TopCapY => Math.Max(0, Pipe1GapY - GapHeight / 2 - 18);
    public double Pipe1BottomCapY => Pipe1GapY + GapHeight / 2;
    public double Pipe1CapX => Pipe1X - 4;

    public double Pipe2TopHeight => Math.Max(10, Pipe2GapY - GapHeight / 2);
    public double Pipe2BottomY => Pipe2GapY + GapHeight / 2;
    public double Pipe2TopCapY => Math.Max(0, Pipe2GapY - GapHeight / 2 - 18);
    public double Pipe2BottomCapY => Pipe2GapY + GapHeight / 2;
    public double Pipe2CapX => Pipe2X - 4;

    partial void OnPipe1XChanged(double value) => OnPropertyChanged(nameof(Pipe1CapX));
    partial void OnPipe2XChanged(double value) => OnPropertyChanged(nameof(Pipe2CapX));

    partial void OnPipe1GapYChanged(double value)
    {
        OnPropertyChanged(nameof(Pipe1TopHeight));
        OnPropertyChanged(nameof(Pipe1BottomY));
        OnPropertyChanged(nameof(Pipe1TopCapY));
        OnPropertyChanged(nameof(Pipe1BottomCapY));
    }

    partial void OnPipe2GapYChanged(double value)
    {
        OnPropertyChanged(nameof(Pipe2TopHeight));
        OnPropertyChanged(nameof(Pipe2BottomY));
        OnPropertyChanged(nameof(Pipe2TopCapY));
        OnPropertyChanged(nameof(Pipe2BottomCapY));
    }

    partial void OnBirdVelocityChanged(double value) => BirdRotation = Math.Clamp(value * 5, -25, 70);
    partial void OnBird2VelocityChanged(double value) => Bird2Rotation = Math.Clamp(value * 5, -25, 70);

    private const double Gravity = 0.55;
    private const double JumpForce = -9.5;
    private const double PipeSpeed = 3.4;
    private const double GapHeight = 160;
    private const double ScreenWidth = 360;
    private const double ScreenHeight = 620;
    private const double BirdX = 80;
    private const double BirdSize = 40;
    private const double PipeWidth = 56;

    private System.Timers.Timer? _gameTimer;
    private DateTime _startTime;
    private bool _isLoopRunning;

    public FlappyBirdViewModel(
        FirestoreMatchService matchService,
        FirestoreRoomService roomService,
        FirebaseRealtimeService realtime,
        IAuthService auth,
        OfflineSyncService offlineSync,
        IConnectivityService connectivity)
    {
        _matchService = matchService;
        _roomService = roomService;
        _realtime = realtime;
        _auth = auth;
        _offlineSync = offlineSync;
        _connectivity = connectivity;
        HighScore = Preferences.Get("flappy_highscore", 0);
    }

    public async Task InitializeOnlineAsync()
    {
        if (_initialized || !IsOnlineMode || string.IsNullOrEmpty(RoomId)) return;
        _initialized = true;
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
        }
        catch { }
    }

    public void StartGame()
    {
        BirdY = ScreenHeight / 2;
        BirdVelocity = 0; BirdRotation = 0; IsBird1Dead = false;
        Bird2Y = ScreenHeight / 2;
        Bird2Velocity = 0; Bird2Rotation = 0; IsBird2Dead = false;
        Score = 0; Score2 = 0;
        IsGameOver = false; IsNewRecord = false;
        IsPlaying = true; IsStarted = true;
        WinnerText = string.Empty;
        Pipe1X = ScreenWidth + 60;
        Pipe2X = ScreenWidth + 60 + ScreenWidth * 0.6;
        Pipe1GapY = Random.Shared.Next(140, (int)ScreenHeight - 180);
        Pipe2GapY = Random.Shared.Next(140, (int)ScreenHeight - 180);
        _startTime = DateTime.UtcNow;
        _lastReceivedJumpCount = 0;
        StartLoop();

        if (IsOnlineMode)
        {
            if (_isOwner)
            {
                // Owner broadcasts state every 200ms
                _syncTimer = new System.Timers.Timer(200);
                _syncTimer.Elapsed += OnSyncTick;
                _syncTimer.Start();

                // Listen for guest jump commands
                _guestInputListener = _realtime.Listen<Dictionary<string, object>>(
                    $"rooms/{RoomId}/guestInput",
                    ApplyGuestInput,
                    intervalMs: 200);
            }
            else
            {
                // Guest receives full game state from owner
                _ownerStateListener = _realtime.Listen<Dictionary<string, object>>(
                    $"rooms/{RoomId}/gameState",
                    ApplyOwnerState,
                    intervalMs: 200);
            }
        }
    }

    private void OnSyncTick(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if ((DateTime.UtcNow - _lastSyncPush).TotalMilliseconds < 160) return;
        if (System.Threading.Interlocked.Exchange(ref _isSyncInFlight, 1) == 1) return;

        _lastSyncPush = DateTime.UtcNow;
        _ = Task.Run(async () =>
        {
            try { await PushOwnerStateAsync(); }
            finally { System.Threading.Interlocked.Exchange(ref _isSyncInFlight, 0); }
        });
    }

    private async Task PushOwnerStateAsync()
    {
        if (string.IsNullOrEmpty(RoomId)) return;
        try
        {
            await _realtime.UpdateAsync($"rooms/{RoomId}", new Dictionary<string, object>
            {
                ["gameState"] = new
                {
                    b1y = BirdY, b1vy = BirdVelocity, b1dead = IsBird1Dead,
                    b2y = Bird2Y, b2vy = Bird2Velocity, b2dead = IsBird2Dead,
                    p1x = Pipe1X, p1gy = Pipe1GapY,
                    p2x = Pipe2X, p2gy = Pipe2GapY,
                    s1 = Score, s2 = Score2,
                    over = IsGameOver, winner = WinnerText
                },
                ["updatedAt"] = DateTime.UtcNow.ToString("o")
            });
        }
        catch { }
    }

    private void ApplyOwnerState(Dictionary<string, object>? state)
    {
        if (state == null) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // For guest, we apply owner's full game state
            // P1 = opponent (owner), P2 = our bird (but displayed inverted)
            if (state.TryGetValue("b1y", out var b1y)) Bird2Y = Convert.ToDouble(b1y);
            if (state.TryGetValue("b1vy", out var b1vy)) Bird2Velocity = Convert.ToDouble(b1vy);
            if (state.TryGetValue("b1dead", out var b1d)) IsBird2Dead = Convert.ToBoolean(b1d);
            if (state.TryGetValue("b2y", out var b2y)) BirdY = Convert.ToDouble(b2y);
            if (state.TryGetValue("b2vy", out var b2vy)) BirdVelocity = Convert.ToDouble(b2vy);
            if (state.TryGetValue("b2dead", out var b2d)) IsBird1Dead = Convert.ToBoolean(b2d);
            if (state.TryGetValue("p1x", out var p1x)) Pipe1X = Convert.ToDouble(p1x);
            if (state.TryGetValue("p1gy", out var p1gy)) Pipe1GapY = Convert.ToDouble(p1gy);
            if (state.TryGetValue("p2x", out var p2x)) Pipe2X = Convert.ToDouble(p2x);
            if (state.TryGetValue("p2gy", out var p2gy)) Pipe2GapY = Convert.ToDouble(p2gy);
            if (state.TryGetValue("s1", out var s1)) Score2 = Convert.ToInt32(s1);
            if (state.TryGetValue("s2", out var s2)) Score = Convert.ToInt32(s2);
            if (state.TryGetValue("over", out var over) && Convert.ToBoolean(over) && !IsGameOver)
            {
                IsGameOver = true;
                IsPlaying = false;
                WinnerText = state.TryGetValue("winner", out var w) ? w?.ToString() ?? "" : "";
            }
        });
    }

    private void ApplyGuestInput(Dictionary<string, object>? input)
    {
        if (input == null) return;
        if (input.TryGetValue("jumpCount", out var jc))
        {
            int newCount = Convert.ToInt32(jc);
            if (newCount > _lastReceivedJumpCount)
            {
                _lastReceivedJumpCount = newCount;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (IsPlaying && !IsBird2Dead)
                        Bird2Velocity = JumpForce;
                });
            }
        }
    }

    [RelayCommand]
    private void Jump()
    {
        if (IsGameOver) return;
        if (!IsStarted) { StartGame(); return; }

        if (IsOnlineMode && !_isOwner)
        {
            // Guest sends jump command to Firebase
            if (IsPlaying && !IsBird1Dead)
            {
                BirdVelocity = JumpForce; // local prediction
                var count = _lastReceivedJumpCount + 1;
                _lastReceivedJumpCount = count;
                _ = Task.Run(() => _realtime.UpdateAsync($"rooms/{RoomId}/guestInput",
                    new Dictionary<string, object> { ["jumpCount"] = count }));
            }
            return;
        }

        if (IsPlaying && !IsBird1Dead)
            BirdVelocity = JumpForce;
    }

    [RelayCommand]
    private void Jump2()
    {
        if (IsGameOver || IsOnlineMode) return;
        if (!IsStarted) { StartGame(); return; }

        if (IsPlaying && !IsBird2Dead)
            Bird2Velocity = JumpForce;
    }

    private void StartLoop()
    {
        StopLoop();
        _isLoopRunning = true;
        _gameTimer = new System.Timers.Timer(16);
        _gameTimer.Elapsed += OnGameTimerElapsed;
        _gameTimer.Start();
    }

    private void OnGameTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if (!_isLoopRunning) return;
        if (System.Threading.Interlocked.Exchange(ref _isTickQueued, 1) == 1) return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (!_isLoopRunning) return;
                if (IsOnlineMode && !_isOwner) LocalGuestTick();
                else GameTick();
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _isTickQueued, 0);
            }
        });
    }

    private void LocalGuestTick()
    {
        if (!IsPlaying) return;
        if (!IsBird1Dead)
        {
            BirdVelocity += Gravity;
            BirdY += BirdVelocity;
            if (BirdY < 0 || BirdY + BirdSize > ScreenHeight - 30)
                IsBird1Dead = true;
        }
    }

    private void GameTick()
    {
        if (!_isLoopRunning) return;
        if (!IsPlaying) return;

        if (!_isLoopRunning || !IsPlaying) return;

        if (!IsBird1Dead) { BirdVelocity += Gravity; BirdY += BirdVelocity; }
        if (IsTwoPlayer && !IsBird2Dead) { Bird2Velocity += Gravity; Bird2Y += Bird2Velocity; }

        Pipe1X -= PipeSpeed;
        Pipe2X -= PipeSpeed;

        if (Pipe1X < -PipeWidth) { Pipe1X = ScreenWidth + 60; Pipe1GapY = Random.Shared.Next(140, (int)ScreenHeight - 180); AddScore(); }
        if (Pipe2X < -PipeWidth) { Pipe2X = ScreenWidth + 60; Pipe2GapY = Random.Shared.Next(140, (int)ScreenHeight - 180); AddScore(); }

        if (!IsBird1Dead &&
            (BirdY < 0 || BirdY + BirdSize > ScreenHeight - 30 ||
             CheckPipeCollision(BirdY, Pipe1X, Pipe1GapY) ||
             CheckPipeCollision(BirdY, Pipe2X, Pipe2GapY)))
            KillBird1();

        if (IsTwoPlayer && !IsBird2Dead &&
            (Bird2Y < 0 || Bird2Y + BirdSize > ScreenHeight - 30 ||
             CheckPipeCollision(Bird2Y, Pipe1X, Pipe1GapY) ||
             CheckPipeCollision(Bird2Y, Pipe2X, Pipe2GapY)))
            KillBird2();

        CheckEndGame();
    }

    private void KillBird1()
    {
        IsBird1Dead = true;
        if (!IsTwoPlayer) EndGame();
    }

    private void KillBird2() => IsBird2Dead = true;

    private void CheckEndGame()
    {
        if (!IsTwoPlayer) return;
        if (IsBird1Dead && IsBird2Dead)
        {
            if (Score > Score2) WinnerText = IsOnlineMode ? $"Gana {Player1Name}!" : "Jugador 1 gana!";
            else if (Score2 > Score) WinnerText = IsOnlineMode ? $"Gana {Player2Name}!" : "Jugador 2 gana!";
            else WinnerText = "Empate!";
            EndGame();
        }
    }

    private void AddScore()
    {
        if (!IsBird1Dead) Score++;
        if (IsTwoPlayer && !IsBird2Dead) Score2++;

        var maxScore = Math.Max(Score, Score2);
        if (maxScore > HighScore)
        {
            HighScore = maxScore;
            IsNewRecord = true;
            Preferences.Set("flappy_highscore", HighScore);
        }
    }

    private static bool CheckPipeCollision(double y, double pipeX, double gapY)
    {
        bool inPipeX = BirdX + BirdSize > pipeX && BirdX < pipeX + PipeWidth;
        bool inTopPipe = y < gapY - GapHeight / 2;
        bool inBottomPipe = y + BirdSize > gapY + GapHeight / 2;
        return inPipeX && (inTopPipe || inBottomPipe);
    }

    private void ComputeMedal()
    {
        var s = Math.Max(Score, Score2);
        if (s >= 30) { MedalEmoji = "30+"; MedalLabel = "Leyenda"; }
        else if (s >= 20) { MedalEmoji = "20+"; MedalLabel = "Oro"; }
        else if (s >= 10) { MedalEmoji = "10+"; MedalLabel = "Plata"; }
        else if (s >= 5) { MedalEmoji = "5+"; MedalLabel = "Bronce"; }
        else if (s >= 1) { MedalEmoji = "OK"; MedalLabel = "Sigue así"; }
        else { MedalEmoji = "!"; MedalLabel = "A volar"; }
    }

    private async void EndGame()
    {
        if (!IsPlaying) return;
        StopLoop();
        ComputeMedal();
        IsGameOver = true;
        IsPlaying = false;
        try { await SaveMatch(); } catch { }
    }

    private async Task SaveMatch()
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var duration = (int)(DateTime.UtcNow - _startTime).TotalSeconds;
        var match = new MatchModel
        {
            GameId = GameConstants.SlugFlappyBird,
            GameName = "Flappy Bird",
            Mode = string.IsNullOrWhiteSpace(TournamentId)
                ? IsOnlineMode ? GameConstants.ModeOnline :
                  IsTwoPlayer ? GameConstants.ModeLocalMultiplayer : GameConstants.ModeOffline
                : GameConstants.ModeTournament,
            RoomId = IsOnlineMode && !string.IsNullOrEmpty(RoomId) ? RoomId : null,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            DurationSeconds = duration,
            Players =
            [
                new()
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar,
                    Score = Score,
                    Result = Score > 0 ? GameConstants.ResultWin : GameConstants.ResultLoss
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    public void StopGame()
    {
        StopLoop();
        var t = _syncTimer; _syncTimer = null;
        t?.Stop(); t?.Dispose();
        _guestInputListener?.Dispose(); _guestInputListener = null;
        _ownerStateListener?.Dispose(); _ownerStateListener = null;
        IsPlaying = false;
        _initialized = false;
    }

    private void StopLoop()
    {
        _isLoopRunning = false;
        System.Threading.Interlocked.Exchange(ref _isTickQueued, 0);
        var timer = _gameTimer; _gameTimer = null;
        if (timer == null) return;
        timer.Stop();
        timer.Elapsed -= OnGameTimerElapsed;
        timer.Dispose();
    }

    [RelayCommand]
    private void Restart() => StartGame();

    [RelayCommand]
    private async Task Exit() { StopGame(); await Shell.Current.GoToAsync(".."); }
}
