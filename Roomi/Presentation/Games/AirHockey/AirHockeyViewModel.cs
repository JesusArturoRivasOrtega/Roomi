using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Games;
using System.Timers;
using Timer = System.Timers.Timer;

namespace Roomi.Presentation.Games.AirHockey;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(Difficulty), "difficulty")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
[QueryProperty(nameof(PlayerNumber), "playerNumber")]
public partial class AirHockeyViewModel : ObservableObject, IDisposable
{
    public const float CanvasW = 360f;
    public const float CanvasH = 636f;
    public const float MalletRadius = 28f;
    public const float PuckRadius = 13f;

    private const float LeftRail = 34f;
    private const float RightRail = CanvasW - 34f;
    private const float TopRail = 30f;
    private const float BottomRail = CanvasH - 30f;
    private const float GoalHalfWidth = 58f;
    private const int TargetScore = 7;
    private const float MaxPuckSpeed = 740f;
    private const float PuckFriction = 0.988f;
    private const double OnlineSyncMs = 50;

    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;

    private Timer? _gameLoop;
    private Timer? _syncTimer;
    private IDisposable? _guestInputListener;
    private IDisposable? _ownerStateListener;
    private DateTime _lastFrame = DateTime.UtcNow;
    private DateTime _startTime = DateTime.UtcNow;
    private DateTime _roundHoldUntil = DateTime.MinValue;
    private DateTime _lastMalletPush = DateTime.MinValue;
    private bool _gameOver;
    private bool _holdingP1;
    private bool _holdingP2;
    private bool _isLoopRunning;
    private bool _isOwner;
    private bool _initialized;
    private int _isFrameQueued;
    private int _isSyncInFlight;

    [ObservableProperty] private string gameId = GameConstants.SlugAirHockey;
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string difficulty = "Normal";
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private int playerNumber;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "CPU";
    [ObservableProperty] private int score1;
    [ObservableProperty] private int score2;
    [ObservableProperty] private int wins = Preferences.Get("air_hockey_wins", 0);
    [ObservableProperty] private int losses = Preferences.Get("air_hockey_losses", 0);
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private string winnerText = string.Empty;
    [ObservableProperty] private string statusMessage = "Air Hockey";
    [ObservableProperty] private double flashAlpha;

    public AirMalletState PlayerMallet { get; } = new()
    {
        X = CanvasW / 2f,
        Y = CanvasH - 106f,
        GlowColor = Color.FromArgb("#38BDF8")
    };

    public AirMalletState OpponentMallet { get; } = new()
    {
        X = CanvasW / 2f,
        Y = 106f,
        GlowColor = Color.FromArgb("#FB3B69")
    };

    public AirPuckState Puck { get; } = new()
    {
        X = CanvasW / 2f,
        Y = CanvasH / 2f
    };

    public List<AirSpark> Sparks { get; } = [];

    public bool IsLocalMultiplayer => Mode == GameConstants.ModeLocalMultiplayer;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public string DifficultyLabel => DisplayTextHelper.Difficulty(Difficulty);
    public string LocalPlayerLabel => IsOnlineMode && !_isOwner ? Player2Name : Player1Name;
    public string OpponentLabel => IsOnlineMode && !_isOwner ? Player1Name :
        IsLocalMultiplayer || IsOnlineMode ? Player2Name : $"IA {DifficultyLabel}";
    public int LocalScore => IsOnlineMode && !_isOwner ? Score2 : Score1;
    public int OpponentScore => IsOnlineMode && !_isOwner ? Score1 : Score2;
    public string ScoreText => $"{OpponentScore} - {LocalScore}";
    public string TargetText => $"Meta {TargetScore}";
    private int LocalPlayerNumber => IsOnlineMode && !_isOwner ? 2 : 1;

    public event Action? Redraw;

    public AirHockeyViewModel(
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
    }

    partial void OnModeChanged(string value)
    {
        NotifyPerspectiveProperties();
    }

    partial void OnDifficultyChanged(string value) => NotifyPerspectiveProperties();
    partial void OnPlayer1NameChanged(string value) => NotifyPerspectiveProperties();
    partial void OnPlayer2NameChanged(string value) => NotifyPerspectiveProperties();
    partial void OnPlayerNumberChanged(int value) => NotifyPerspectiveProperties();
    partial void OnScore1Changed(int value) => NotifyPerspectiveProperties();
    partial void OnScore2Changed(int value) => NotifyPerspectiveProperties();

    public async Task InitializeOnlineAsync()
    {
        if (_initialized || !IsOnlineMode || string.IsNullOrEmpty(RoomId)) return;
        _initialized = true;
        try
        {
            var room = await _roomService.GetRoomAsync(RoomId);
            if (room != null && _auth.CurrentUid != null)
            {
                PlayerNumber = OnlineGameRoleHelper.ResolvePlayerNumber(room, _auth.CurrentUid, PlayerNumber);
                _isOwner = PlayerNumber == 1;
                var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
                var guest = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
                if (owner != null) Player1Name = owner.Username;
                if (guest != null) Player2Name = guest.Username;
                NotifyPerspectiveProperties();
            }
            else if (PlayerNumber is 1 or 2)
            {
                _isOwner = PlayerNumber == 1;
                NotifyPerspectiveProperties();
            }
        }
        catch { }
    }

    public void StartGame()
    {
        Stop();
        _gameOver = false;
        IsGameOver = false;
        Score1 = 0;
        Score2 = 0;
        WinnerText = string.Empty;
        StatusMessage = "Air Hockey";
        FlashAlpha = 0;
        _holdingP1 = false;
        _holdingP2 = false;
        _startTime = DateTime.UtcNow;
        ResetPositions(serveOwner: Random.Shared.Next(0, 2) == 0 ? 1 : 2);

        if (IsOnlineMode)
        {
            if (_isOwner)
            {
                // Owner: run physics and sync state to Firebase
                StartOwnerLoop();
            }
            else
            {
                // Guest: receive state from owner, send own mallet input.
                // El guest NO debe simular el saque local: cualquier velocidad inicial
                // arrancaría a moverse aquí y se vería un "salto" cuando llegue el
                // primer pX/pVx del owner. Empezamos quietos y esperamos.
                Puck.Vx = 0;
                Puck.Vy = 0;
                StartGuestReceiver();
            }
        }
        else
        {
            StartLocalLoop();
        }
    }

    private void StartLocalLoop()
    {
        _lastFrame = DateTime.UtcNow;
        _gameLoop = new Timer(16);
        _gameLoop.Elapsed += OnTick;
        _isLoopRunning = true;
        _gameLoop.Start();
    }

    private void StartOwnerLoop()
    {
        // Run full physics
        StartLocalLoop();

        // ~12 Hz de PUSH del owner. El guest recibe via SSE (FirebaseRealtimeService.Listen
        // ahora es Server-Sent Events, no polling) asi que el puck en el lado
        // guest se mueve fluido — solo lo limita la latencia de red.
        _syncTimer = new Timer(OnlineSyncMs);
        _syncTimer.Elapsed += OnOwnerSyncTick;
        _syncTimer.Start();

        // Mallet input del guest llega via SSE en cuanto cambia.
        _guestInputListener = _realtime.Listen<Dictionary<string, object>>(
            $"rooms/{RoomId}/guestInput",
            ApplyGuestInput,
            (int)OnlineSyncMs);

        _ = PushOwnerStateAsync();
    }

    private void StartGuestReceiver()
    {
        // Guest runs minimal loop for sparks and local mallet display
        _lastFrame = DateTime.UtcNow;
        _gameLoop = new Timer(16);
        _gameLoop.Elapsed += OnGuestTick;
        _isLoopRunning = true;
        _gameLoop.Start();

        // Estado autoritativo del owner via SSE.
        _ownerStateListener = _realtime.Listen<Dictionary<string, object>>(
            $"rooms/{RoomId}/gameState",
            ApplyOwnerState,
            (int)OnlineSyncMs);
    }

    private void OnOwnerSyncTick(object? sender, ElapsedEventArgs e)
    {
        if (System.Threading.Interlocked.Exchange(ref _isSyncInFlight, 1) == 1) return;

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
                    pX = (double)Puck.X, pY = (double)Puck.Y,
                    pVx = (double)Puck.Vx, pVy = (double)Puck.Vy,
                    p1X = (double)PlayerMallet.X, p1Y = (double)PlayerMallet.Y,
                    p2X = (double)OpponentMallet.X, p2Y = (double)OpponentMallet.Y,
                    s1 = Score1, s2 = Score2,
                    over = IsGameOver,
                    winner = IsGameOver ? (Score1 > Score2 ? 1 : 2) : 0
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
            Puck.PrevX = Puck.X;
            Puck.PrevY = Puck.Y;

            if (state.TryGetValue("pX", out var pX)) Puck.X = FromHostX(Convert.ToSingle(pX));
            if (state.TryGetValue("pY", out var pY)) Puck.Y = FromHostY(Convert.ToSingle(pY));
            if (state.TryGetValue("pVx", out var pVx)) Puck.Vx = -Convert.ToSingle(pVx);
            if (state.TryGetValue("pVy", out var pVy)) Puck.Vy = -Convert.ToSingle(pVy);

            // Paleta del oponente (p1 = owner desde la vista del guest) — sí la aplicamos,
            // pero guardamos el target para poder interpolar suavemente entre updates.
            if (state.TryGetValue("p1X", out var p1X)) OpponentMallet.TargetX = FromHostX(Convert.ToSingle(p1X));
            if (state.TryGetValue("p1Y", out var p1Y)) OpponentMallet.TargetY = FromHostY(Convert.ToSingle(p1Y));
            OpponentMallet.LastRemoteUpdate = DateTime.UtcNow;

            // INPUT PREDICTION: el guest NO debe sobreescribir su propia paleta
            // (PlayerMallet) con la version autoritativa de p2 del owner. La paleta
            // local va MAS ADELANTADA que el eco del owner — sobreescribirla causa
            // que la paleta se sienta con goma y "jale" hacia atras. El owner igual
            // aplica colisiones contra OpponentMallet (que es esta paleta del guest
            // en frame del owner) usando los inputs que el guest envia a guestInput,
            // asi que la fisica sigue siendo consistente.

            if (state.TryGetValue("s1", out var s1)) Score1 = Convert.ToInt32(s1);
            if (state.TryGetValue("s2", out var s2)) Score2 = Convert.ToInt32(s2);
            if (state.TryGetValue("over", out var over) && Convert.ToBoolean(over) && !IsGameOver)
            {
                IsGameOver = true;
                var winner = state.TryGetValue("winner", out var w) ? Convert.ToInt32(w) : Score1 > Score2 ? 1 : 2;
                WinnerText = winner == LocalPlayerNumber ? "Victoria!" : "Derrota";
            }
            Redraw?.Invoke();
        });
    }

    private void ApplyGuestInput(Dictionary<string, object>? input)
    {
        if (input == null) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var x = input.TryGetValue("mx", out var mx) ? Convert.ToSingle(mx) : OpponentMallet.TargetX;
            var y = input.TryGetValue("my", out var my) ? Convert.ToSingle(my) : OpponentMallet.TargetY;
            var (minY, maxY) = GetOwnerYBounds(2);
            // Solo seteamos el target; OnTick (60 fps) lerpea hacia el. Asi la
            // paleta del guest se ve suave en pantalla del owner aunque los
            // inputs lleguen a 10 Hz (polling) en vez de 20 Hz (SSE).
            OpponentMallet.TargetX = Math.Clamp(x, LeftRail + MalletRadius, RightRail - MalletRadius);
            OpponentMallet.TargetY = Math.Clamp(y, minY, maxY);
            OpponentMallet.LastRemoteUpdate = DateTime.UtcNow;
        });
    }

    private void OnTick(object? sender, ElapsedEventArgs e)
    {
        if (!_isLoopRunning) return;
        if (System.Threading.Interlocked.Exchange(ref _isFrameQueued, 1) == 1) return;

        var now = DateTime.UtcNow;
        var dt = (float)Math.Clamp((now - _lastFrame).TotalSeconds, 0.001, 0.04);
        _lastFrame = now;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (!_isLoopRunning) return;
                if (_gameOver) return;
                Step(dt);
                Redraw?.Invoke();
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _isFrameQueued, 0);
            }
        });
    }

    private void OnGuestTick(object? sender, ElapsedEventArgs e)
    {
        if (!_isLoopRunning) return;
        if (System.Threading.Interlocked.Exchange(ref _isFrameQueued, 1) == 1) return;

        var now = DateTime.UtcNow;
        var dt = (float)Math.Clamp((now - _lastFrame).TotalSeconds, 0.001, 0.04);
        _lastFrame = now;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (!_isLoopRunning) return;
                // Guest only updates sparks and local mallet drift (no physics)
                if (FlashAlpha > 0) FlashAlpha = Math.Max(0, FlashAlpha - dt * 3.2f);
                PredictRemotePuck(dt);
                InterpolateOpponentMallet(dt);
                UpdateSparks(dt);
                Redraw?.Invoke();
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _isFrameQueued, 0);
            }
        });
    }

    private void InterpolateOpponentMallet(float dt)
    {
        // Lerp suave de la paleta del oponente hacia la ultima posicion conocida.
        // Factor ~18 da una respuesta rapida (95% del camino en ~165 ms) y oculta
        // los saltos discretos del polling. Si SSE entrega eventos a 20 Hz, el
        // target cambia tan seguido que el lerp parece movimiento natural.
        const float lerpSpeed = 18f;
        var k = 1f - MathF.Exp(-lerpSpeed * dt);

        var prevX = OpponentMallet.X;
        var prevY = OpponentMallet.Y;
        OpponentMallet.X += (OpponentMallet.TargetX - OpponentMallet.X) * k;
        OpponentMallet.Y += (OpponentMallet.TargetY - OpponentMallet.Y) * k;

        // Recalcular velocidad para que cuando el puck choque con la paleta del
        // owner (en el lado guest no calculamos colisiones, pero por consistencia)
        // tenga sentido si en el futuro agregamos prediccion local de impactos.
        if (dt > 0.0001f)
        {
            OpponentMallet.Vx = (OpponentMallet.X - prevX) / dt;
            OpponentMallet.Vy = (OpponentMallet.Y - prevY) / dt;
        }
    }

    private void Step(float dt)
    {
        if (FlashAlpha > 0)
            FlashAlpha = Math.Max(0, FlashAlpha - dt * 3.2f);

        UpdateSparks(dt);

        if (DateTime.UtcNow < _roundHoldUntil)
            return;

        if (!IsLocalMultiplayer && !IsOnlineMode)
            UpdateAi(dt);

        // En online el owner ve la paleta del guest via inputs intermitentes
        // (cada 50-100 ms). Interpolamos hacia el ultimo target conocido para
        // que se vea suave en vez de saltar entre updates.
        if (IsOnlineMode && _isOwner)
            InterpolateOpponentMallet(dt);

        DriftInactiveMallets(dt);
        UpdatePuck(dt);
        CollideWithMallet(PlayerMallet);
        CollideWithMallet(OpponentMallet);
        CheckGoal();
    }

    public void SetMalletTarget(int owner, float boardX, float boardY, bool isHolding)
    {
        if (_gameOver) return;
        if (owner == 2 && !IsLocalMultiplayer && !IsOnlineMode) return;

        // In online mode: guest controls mallet 1 on their screen, owner controls mallet 1 on theirs
        // Guest's mallet = PlayerMallet (owner=1 from their perspective)
        if (IsOnlineMode && !_isOwner && owner == 1)
        {
            _holdingP1 = isHolding;
            MoveMalletTo(PlayerMallet, 1, boardX, boardY);

            // Send position to Firebase (max 10 updates/sec)
            var now = DateTime.UtcNow;
            if ((now - _lastMalletPush).TotalMilliseconds >= OnlineSyncMs)
            {
                _lastMalletPush = now;
                var hostX = ToHostX(boardX);
                var hostY = ToHostY(boardY);
                _ = Task.Run(() => _realtime.UpdateAsync($"rooms/{RoomId}/guestInput",
                    new Dictionary<string, object> { ["mx"] = (double)hostX, ["my"] = (double)hostY }));
            }
            Redraw?.Invoke();
            return;
        }

        var mallet = owner == 1 ? PlayerMallet : OpponentMallet;
        if (owner == 1) _holdingP1 = isHolding;
        else _holdingP2 = isHolding;

        MoveMalletTo(mallet, owner, boardX, boardY);
        Redraw?.Invoke();
    }

    public void ReleaseMallet(int owner)
    {
        if (owner == 1) _holdingP1 = false;
        else _holdingP2 = false;

        var mallet = owner == 1 ? PlayerMallet : OpponentMallet;
        mallet.Vx *= 0.35f;
        mallet.Vy *= 0.35f;
    }

    private void MoveMalletTo(AirMalletState mallet, int owner, float boardX, float boardY)
    {
        var (minY, maxY) = GetOwnerYBounds(owner);
        float x = Math.Clamp(boardX, LeftRail + MalletRadius, RightRail - MalletRadius);
        float y = Math.Clamp(boardY, minY, maxY);

        var now = DateTime.UtcNow;
        float dt = (float)Math.Clamp((now - mallet.LastInputAt).TotalSeconds, 1.0 / 120.0, 0.08);
        mallet.Vx = (x - mallet.X) / dt;
        mallet.Vy = (y - mallet.Y) / dt;
        mallet.X = x;
        mallet.Y = y;
        mallet.LastInputAt = now;
    }

    private void DriftInactiveMallets(float dt)
    {
        if (!_holdingP1)
        {
            PlayerMallet.Vx *= 0.86f;
            PlayerMallet.Vy *= 0.86f;
        }

        if (IsLocalMultiplayer && !_holdingP2)
        {
            OpponentMallet.Vx *= 0.86f;
            OpponentMallet.Vy *= 0.86f;
        }
    }

    private void UpdateAi(float dt)
    {
        float speed = NormalizeDifficulty() switch
        {
            "Facil" => 245f,
            "Dificil" => 390f,
            _ => 315f
        };

        float targetX = CanvasW / 2f;
        float targetY = 96f;
        bool canAttack = Puck.Y < CanvasH * 0.58f || Puck.Vy < -90f;

        if (canAttack)
        {
            targetX = Math.Clamp(Puck.X + Puck.Vx * 0.08f, LeftRail + MalletRadius, RightRail - MalletRadius);
            targetY = Math.Clamp(Puck.Y - 24f, TopRail + MalletRadius, CanvasH / 2f - MalletRadius - 8f);
        }
        else
        {
            targetX = Math.Clamp(CanvasW / 2f + Puck.Vx * 0.03f, LeftRail + MalletRadius, RightRail - MalletRadius);
            targetY = 108f;
        }

        MoveAiToward(targetX, targetY, speed, dt);
    }

    private void MoveAiToward(float targetX, float targetY, float speed, float dt)
    {
        float dx = targetX - OpponentMallet.X;
        float dy = targetY - OpponentMallet.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance < 0.5f)
        {
            OpponentMallet.Vx *= 0.8f;
            OpponentMallet.Vy *= 0.8f;
            return;
        }

        float step = Math.Min(distance, speed * dt);
        float nx = OpponentMallet.X + dx / distance * step;
        float ny = OpponentMallet.Y + dy / distance * step;
        var (minY, maxY) = GetOwnerYBounds(2);
        nx = Math.Clamp(nx, LeftRail + MalletRadius, RightRail - MalletRadius);
        ny = Math.Clamp(ny, minY, maxY);
        OpponentMallet.Vx = (nx - OpponentMallet.X) / Math.Max(dt, 0.001f);
        OpponentMallet.Vy = (ny - OpponentMallet.Y) / Math.Max(dt, 0.001f);
        OpponentMallet.X = nx;
        OpponentMallet.Y = ny;
    }

    private void UpdatePuck(float dt)
    {
        Puck.PrevX = Puck.X;
        Puck.PrevY = Puck.Y;
        Puck.X += Puck.Vx * dt;
        Puck.Y += Puck.Vy * dt;

        Puck.Vx *= MathF.Pow(PuckFriction, dt * 60f);
        Puck.Vy *= MathF.Pow(PuckFriction, dt * 60f);

        if (MathF.Sqrt(Puck.Vx * Puck.Vx + Puck.Vy * Puck.Vy) < 6f)
        {
            Puck.Vx = 0;
            Puck.Vy = 0;
        }

        BounceWalls();
    }

    private void PredictRemotePuck(float dt)
    {
        if (!IsOnlineMode || _isOwner || IsGameOver)
            return;

        Puck.PrevX = Puck.X;
        Puck.PrevY = Puck.Y;
        Puck.X += Puck.Vx * dt;
        Puck.Y += Puck.Vy * dt;
        Puck.Vx *= MathF.Pow(PuckFriction, dt * 60f);
        Puck.Vy *= MathF.Pow(PuckFriction, dt * 60f);
        BounceWalls();
    }

    private void BounceWalls()
    {
        if (Puck.X < LeftRail + PuckRadius)
        {
            Puck.X = LeftRail + PuckRadius;
            Puck.Vx = Math.Abs(Puck.Vx) * 0.92f;
            SpawnSparks(Puck.X, Puck.Y, Color.FromArgb("#38BDF8"), 5);
        }
        else if (Puck.X > RightRail - PuckRadius)
        {
            Puck.X = RightRail - PuckRadius;
            Puck.Vx = -Math.Abs(Puck.Vx) * 0.92f;
            SpawnSparks(Puck.X, Puck.Y, Color.FromArgb("#FB3B69"), 5);
        }

        if (Puck.Y < TopRail + PuckRadius && !IsInGoalMouth(Puck.X))
        {
            Puck.Y = TopRail + PuckRadius;
            Puck.Vy = Math.Abs(Puck.Vy) * 0.92f;
            SpawnSparks(Puck.X, Puck.Y, Color.FromArgb("#FB3B69"), 6);
        }
        else if (Puck.Y > BottomRail - PuckRadius && !IsInGoalMouth(Puck.X))
        {
            Puck.Y = BottomRail - PuckRadius;
            Puck.Vy = -Math.Abs(Puck.Vy) * 0.92f;
            SpawnSparks(Puck.X, Puck.Y, Color.FromArgb("#38BDF8"), 6);
        }
    }

    private void CollideWithMallet(AirMalletState mallet)
    {
        float dx = Puck.X - mallet.X;
        float dy = Puck.Y - mallet.Y;
        float minDistance = MalletRadius + PuckRadius;
        float distanceSq = dx * dx + dy * dy;
        if (distanceSq <= 0.01f || distanceSq >= minDistance * minDistance)
            return;

        float distance = MathF.Sqrt(distanceSq);
        float nx = dx / distance;
        float ny = dy / distance;
        float overlap = minDistance - distance;
        Puck.X += nx * overlap;
        Puck.Y += ny * overlap;

        float relativeVx = Puck.Vx - mallet.Vx;
        float relativeVy = Puck.Vy - mallet.Vy;
        float normalSpeed = relativeVx * nx + relativeVy * ny;
        float malletPush = Math.Max(0, mallet.Vx * nx + mallet.Vy * ny);
        float impulse = Math.Max(120f, -normalSpeed * 1.15f + malletPush * 0.72f);

        Puck.Vx += nx * impulse + mallet.Vx * 0.16f;
        Puck.Vy += ny * impulse + mallet.Vy * 0.16f;
        ClampPuckSpeed();
        SpawnSparks(Puck.X, Puck.Y, mallet.GlowColor, 9);
    }

    private void ClampPuckSpeed()
    {
        float speed = MathF.Sqrt(Puck.Vx * Puck.Vx + Puck.Vy * Puck.Vy);
        if (speed <= MaxPuckSpeed) return;
        Puck.Vx = Puck.Vx / speed * MaxPuckSpeed;
        Puck.Vy = Puck.Vy / speed * MaxPuckSpeed;
    }

    private void CheckGoal()
    {
        if (Puck.Y < TopRail - PuckRadius && IsInGoalMouth(Puck.X))
        {
            Score1++;
            OnGoal(scoredBy: 1);
        }
        else if (Puck.Y > BottomRail + PuckRadius && IsInGoalMouth(Puck.X))
        {
            Score2++;
            OnGoal(scoredBy: 2);
        }
    }

    private void OnGoal(int scoredBy)
    {
        FlashAlpha = 0.22;
        SpawnSparks(Puck.X, Puck.Y, scoredBy == 1 ? PlayerMallet.GlowColor : OpponentMallet.GlowColor, 20);

        if (Score1 >= TargetScore || Score2 >= TargetScore)
        {
            EndGame(Score1 >= TargetScore ? 1 : 2);
            return;
        }

        StatusMessage = scoredBy == 1 ? "Gol de P1" : "Gol de P2";
        ResetPositions(serveOwner: scoredBy == 1 ? 2 : 1);
        _roundHoldUntil = DateTime.UtcNow.AddMilliseconds(650);
    }

    private async void EndGame(int winner)
    {
        _gameOver = true;
        IsGameOver = true;

        if (winner == 1)
        {
            Wins++;
            Preferences.Set("air_hockey_wins", Wins);
            WinnerText = IsOnlineMode
                ? winner == LocalPlayerNumber ? "Victoria!" : "Derrota"
                : "Victoria!";
        }
        else
        {
            Losses++;
            Preferences.Set("air_hockey_losses", Losses);
            WinnerText = IsOnlineMode
                ? winner == LocalPlayerNumber ? "Victoria!" : "Derrota"
                : IsLocalMultiplayer ? "Jugador 2 gana!" : "Derrota";
        }

        try { await SaveMatchAsync(winner); } catch { }
        if (IsOnlineMode) await PushOwnerStateAsync();
        Stop();
    }

    private async Task SaveMatchAsync(int winner)
    {
        if (IsOnlineMode)
        {
            await OnlineMatchResultHelper.SaveAuthoritativeResultAsync(
                _roomService,
                _matchService,
                _auth,
                _connectivity,
                _offlineSync,
                RoomId,
                GameConstants.SlugAirHockey,
                "Air Hockey",
                TournamentId,
                winner,
                Score1,
                Score2,
                (int)(DateTime.UtcNow - _startTime).TotalSeconds);
            return;
        }

        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var match = new MatchModel
        {
            GameId = GameConstants.SlugAirHockey,
            GameName = "Air Hockey",
            Mode = string.IsNullOrWhiteSpace(TournamentId) ? Mode : GameConstants.ModeTournament,
            RoomId = IsOnlineMode && !string.IsNullOrWhiteSpace(RoomId) ? RoomId : null,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            Players =
            [
                new()
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar,
                    Score = Score1,
                    Result = winner == 1 ? GameConstants.ResultWin : GameConstants.ResultLoss
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    private void ResetPositions(int serveOwner)
    {
        PlayerMallet.X = CanvasW / 2f;
        PlayerMallet.Y = CanvasH - 106f;
        PlayerMallet.Vx = 0; PlayerMallet.Vy = 0;
        PlayerMallet.TargetX = PlayerMallet.X;
        PlayerMallet.TargetY = PlayerMallet.Y;
        PlayerMallet.LastInputAt = DateTime.UtcNow;

        OpponentMallet.X = CanvasW / 2f;
        OpponentMallet.Y = 106f;
        OpponentMallet.Vx = 0; OpponentMallet.Vy = 0;
        OpponentMallet.TargetX = OpponentMallet.X;
        OpponentMallet.TargetY = OpponentMallet.Y;
        OpponentMallet.LastInputAt = DateTime.UtcNow;

        Puck.X = CanvasW / 2f;
        Puck.Y = CanvasH / 2f;
        float serveSpeed = 170f;
        Puck.Vx = Random.Shared.Next(-35, 36);
        Puck.Vy = serveOwner == 1 ? -serveSpeed : serveSpeed;
        Puck.PrevX = Puck.X;
        Puck.PrevY = Puck.Y;
    }

    private void SpawnSparks(float x, float y, Color color, int count)
    {
        lock (Sparks)
        {
            for (int i = 0; i < count; i++)
            {
                double angle = Random.Shared.NextDouble() * Math.PI * 2;
                float speed = (float)(Random.Shared.NextDouble() * 96 + 42);
                Sparks.Add(new AirSpark
                {
                    X = x, Y = y,
                    Vx = (float)Math.Cos(angle) * speed,
                    Vy = (float)Math.Sin(angle) * speed,
                    Life = (float)(Random.Shared.NextDouble() * 0.28 + 0.22),
                    MaxLife = 0.5f,
                    Size = (float)(Random.Shared.NextDouble() * 2.4 + 1.8),
                    Color = color
                });
            }
        }
    }

    private void UpdateSparks(float dt)
    {
        lock (Sparks)
        {
            for (int i = Sparks.Count - 1; i >= 0; i--)
            {
                var spark = Sparks[i];
                spark.Life -= dt;
                if (spark.Life <= 0) { Sparks.RemoveAt(i); continue; }
                spark.X += spark.Vx * dt;
                spark.Y += spark.Vy * dt;
                spark.Vx *= 0.94f;
                spark.Vy *= 0.94f;
            }
        }
    }

    private static bool IsInGoalMouth(float x) => Math.Abs(x - CanvasW / 2f) <= GoalHalfWidth;

    private static float ToHostX(float localX) => CanvasW - localX;
    private static float ToHostY(float localY) => CanvasH - localY;
    private static float FromHostX(float hostX) => CanvasW - hostX;
    private static float FromHostY(float hostY) => CanvasH - hostY;

    private static (float MinY, float MaxY) GetOwnerYBounds(int owner) =>
        owner == 1
            ? (CanvasH / 2f + MalletRadius, BottomRail - MalletRadius)
            : (TopRail + MalletRadius, CanvasH / 2f - MalletRadius);

    [RelayCommand]
    private void NewGame() => StartGame();

    [RelayCommand]
    private async Task GoBackAsync()
    {
        Stop();
        await Shell.Current.GoToAsync("..");
    }

    public void Stop()
    {
        _isLoopRunning = false;
        System.Threading.Interlocked.Exchange(ref _isFrameQueued, 0);
        StopTimer(ref _gameLoop);
        StopTimer(ref _syncTimer);
        _guestInputListener?.Dispose();
        _guestInputListener = null;
        _ownerStateListener?.Dispose();
        _ownerStateListener = null;
    }

    private static void StopTimer(ref Timer? timer)
    {
        var t = timer;
        timer = null;
        if (t == null) return;
        t.Stop();
        t.Dispose();
    }

    public void Dispose() => Stop();

    private void NotifyPerspectiveProperties()
    {
        OnPropertyChanged(nameof(IsLocalMultiplayer));
        OnPropertyChanged(nameof(IsOnlineMode));
        OnPropertyChanged(nameof(DifficultyLabel));
        OnPropertyChanged(nameof(LocalPlayerLabel));
        OnPropertyChanged(nameof(OpponentLabel));
        OnPropertyChanged(nameof(LocalScore));
        OnPropertyChanged(nameof(OpponentScore));
        OnPropertyChanged(nameof(ScoreText));
    }

    private string NormalizeDifficulty()
    {
        var value = (Difficulty ?? string.Empty).Trim().ToLowerInvariant();
        if (value.Contains("fac") || value.Contains("fác") || value.Contains("easy")) return "Facil";
        if (value.Contains("dif") || value.Contains("difí") || value.Contains("hard")) return "Dificil";
        return "Normal";
    }
}

public class AirMalletState
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public Color GlowColor { get; set; } = Colors.White;
    public DateTime LastInputAt { get; set; } = DateTime.UtcNow;

    // Para interpolar la paleta del oponente entre updates de red (online).
    // X/Y son la posicion renderizada actual; TargetX/TargetY son el objetivo
    // mas reciente recibido del owner. Cada frame el guest hace lerp hacia el
    // target con un factor proporcional al delta de tiempo, lo que disimula
    // los saltos del polling.
    public float TargetX { get; set; }
    public float TargetY { get; set; }
    public DateTime LastRemoteUpdate { get; set; } = DateTime.UtcNow;
}

public class AirPuckState
{
    public float X { get; set; }
    public float Y { get; set; }
    public float PrevX { get; set; }
    public float PrevY { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
}

public class AirSpark
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Life { get; set; }
    public float MaxLife { get; set; } = 0.5f;
    public float Size { get; set; } = 2f;
    public Color Color { get; set; } = Colors.White;
}
