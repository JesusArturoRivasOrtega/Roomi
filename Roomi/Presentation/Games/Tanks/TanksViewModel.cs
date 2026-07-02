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

namespace Roomi.Presentation.Games.Tanks;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(Difficulty), "difficulty")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
[QueryProperty(nameof(PlayerNumber), "playerNumber")]
public partial class TanksViewModel : ObservableObject, IDisposable
{
    public const float CanvasW = 360f;
    public const float CanvasH = 540f;
    public const float TankSize = 32f;
    public const float BulletSize = 5f;
    private const float MoveStep = 9f;
    private const float BulletSpeed = 12f;
    private const float AiBulletCooldown = 2.75f;
    private const float RotationSpeed = 95f;
    private const float ImpulseDistance = 42f;
    private const float HoldMoveSpeed = 135f;
    private const float HoldShotCooldown = 0.42f;
    private const float TapShotCooldown = 0.22f;
    private const int MaxHp = 5;
    private const double OnlineSyncMs = 50;

    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtime;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private bool _isOwner;
    private bool _initialized;
    private Timer? _syncTimer;
    private IDisposable? _guestInputListener;
    private IDisposable? _ownerStateListener;
    private long _lastGuestPulse;

    private Timer? _gameLoop;
    private bool _gameOver;
    private DateTime _lastAiShot = DateTime.MinValue;
    private DateTime _lastFrame = DateTime.UtcNow;
    private DateTime _startTime = DateTime.UtcNow;
    private DateTime _lastPlayerShot = DateTime.MinValue;
    private DateTime _lastP2Shot = DateTime.MinValue;
    private DateTime _aiMoveUntil = DateTime.MinValue;
    private DateTime _aiNextDecisionAt = DateTime.MinValue;
    private float _aiTargetAngle = 180f;
    private bool _holdingP1;
    private bool _holdingP2;
    private bool _isLoopRunning;
    private int _isFrameQueued;
    private int _isSyncInFlight;

    [ObservableProperty] private string gameId = "tanks";
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string difficulty = "Normal";
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private int playerNumber;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private string winnerText = string.Empty;
    [ObservableProperty] private int hp1 = MaxHp;
    [ObservableProperty] private int hp2 = MaxHp;
    [ObservableProperty] private int wins = Preferences.Get("tanks_wins", 0);
    [ObservableProperty] private int losses = Preferences.Get("tanks_losses", 0);
    [ObservableProperty] private double flashAlpha;

    public int MaxHpValue => MaxHp;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public string LocalPlayerLabel => IsOnlineMode && !_isOwner ? Player2Name : Player1Name;
    public string RemotePlayerLabel => IsOnlineMode && !_isOwner ? Player1Name : Player2Name;
    public int LocalHp => IsOnlineMode && !_isOwner ? Hp2 : Hp1;
    public int RemoteHp => IsOnlineMode && !_isOwner ? Hp1 : Hp2;
    private int LocalPlayerNumber => IsOnlineMode && !_isOwner ? 2 : 1;

    public TankState Tank1 { get; } = new()
    {
        X = CanvasW / 2,
        Y = CanvasH - 70,
        Angle = 0,
        BodyColor = Color.FromArgb("#7C3AED"),
        TreadColor = Color.FromArgb("#3F1D8E"),
    };

    public TankState Tank2 { get; } = new()
    {
        X = CanvasW / 2,
        Y = 70,
        Angle = 180,
        BodyColor = Color.FromArgb("#EF4444"),
        TreadColor = Color.FromArgb("#7F1D1D"),
    };

    public List<Bullet> Bullets { get; } = [];
    public List<Particle> Particles { get; } = [];
    public List<Obstacle> Obstacles { get; } = [];
    public List<Decoration> Decorations { get; } = [];

    public event Action? Redraw;

    public TanksViewModel(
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
        Hp1 = MaxHp;
        Hp2 = MaxHp;
        Tank1.X = CanvasW / 2; Tank1.Y = CanvasH - 70; Tank1.Angle = 0; Tank1.IsDead = false;
        Tank2.X = CanvasW / 2; Tank2.Y = 70; Tank2.Angle = 180; Tank2.IsDead = false;
        _holdingP1 = false;
        _holdingP2 = false;
        _lastPlayerShot = DateTime.MinValue;
        _lastP2Shot = DateTime.MinValue;
        _lastAiShot = DateTime.MinValue;
        _aiMoveUntil = DateTime.MinValue;
        _aiNextDecisionAt = DateTime.MinValue;
        _aiTargetAngle = 180f;
        _lastGuestPulse = 0;
        lock (Bullets) Bullets.Clear();
        lock (Particles) Particles.Clear();
        GenerateObstacles();
        GenerateDecorations();
        WinnerText = string.Empty;
        FlashAlpha = 0;
        _lastFrame = DateTime.UtcNow;
        _startTime = DateTime.UtcNow;

        if (IsOnlineMode)
        {
            if (_isOwner)
            {
                StartOwnerLoop();
            }
            else
            {
                // El guest no debe correr fisica local en online: los tanques, balas
                // y obstaculos los manda el owner via gameState. Si arrancaramos el
                // tank inicial en una posicion distinta a la que el owner pushea,
                // habria un salto. Esperamos al primer estado remoto.
                StartGuestReceiver();
            }
        }
        else
        {
            _gameLoop = new Timer(33);
            _gameLoop.Elapsed += OnTick;
            _isLoopRunning = true;
            _gameLoop.Start();
        }
    }

    private void StartOwnerLoop()
    {
        _gameLoop = new Timer(33);
        _gameLoop.Elapsed += OnTick;
        _isLoopRunning = true;
        _gameLoop.Start();

        // ~12 Hz de PUSH del owner. El guest recibe via SSE (FirebaseRealtimeService.Listen
        // ahora es Server-Sent Events, no polling) asi que la latencia real es
        // basicamente la del push + el viaje de red, no el polling.
        _syncTimer = new Timer(OnlineSyncMs);
        _syncTimer.Elapsed += OnSyncTick;
        _syncTimer.Start();

        _guestInputListener = _realtime.Listen<Dictionary<string, object>>(
            $"rooms/{RoomId}/guestInput",
            state => { if (state != null) MainThread.BeginInvokeOnMainThread(() => ApplyGuestInput(state)); },
            (int)OnlineSyncMs);

        _ = PushOwnerStateAsync();
    }

    private void StartGuestReceiver()
    {
        _gameLoop = new Timer(33);
        _gameLoop.Elapsed += OnGuestTick;
        _isLoopRunning = true;
        _gameLoop.Start();

        _ownerStateListener = _realtime.Listen<Dictionary<string, object>>(
            $"rooms/{RoomId}/gameState",
            state => { if (state != null) MainThread.BeginInvokeOnMainThread(() => ApplyOwnerState(state)); },
            (int)OnlineSyncMs);
    }

    private void OnTick(object? sender, ElapsedEventArgs e)
    {
        if (!_isLoopRunning) return;
        if (_gameOver && Particles.Count == 0) return;
        if (System.Threading.Interlocked.Exchange(ref _isFrameQueued, 1) == 1) return;

        var now = DateTime.UtcNow;
        var dt = (float)(now - _lastFrame).TotalSeconds;
        _lastFrame = now;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (!_isLoopRunning) return;
                MoveBullets();
                UpdateParticles(dt);
                if (FlashAlpha > 0) FlashAlpha = Math.Max(0, FlashAlpha - dt * 3);
                if (!_gameOver)
                {
                    RotateTanks(dt);
                    HandleHeldInput(dt);
                    CheckCollisions();
                    if (Mode == GameConstants.ModeAI)
                        AiMove(dt);
                }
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
        var dt = (float)(now - _lastFrame).TotalSeconds;
        _lastFrame = now;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (!_isLoopRunning) return;
                UpdateParticles(dt);
                if (FlashAlpha > 0) FlashAlpha = Math.Max(0, FlashAlpha - dt * 3);
                Redraw?.Invoke();
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _isFrameQueued, 0);
            }
        });
    }

    private void OnSyncTick(object? sender, ElapsedEventArgs e)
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
        if (!IsOnlineMode || string.IsNullOrEmpty(RoomId)) return;
        try
        {
            object[] bulletSnaps;
            lock (Bullets)
                bulletSnaps = Bullets.Take(10)
                    .Select(b => (object)new { x = b.X, y = b.Y, a = b.Angle, o = b.Owner })
                    .ToArray();

            var obsSnaps = Obstacles
                .Select(o => (object)new { x = o.X, y = o.Y, w = o.W, h = o.H, hz = o.IsHazard })
                .ToArray();

            await _realtime.SetAsync($"rooms/{RoomId}/gameState", new
            {
                t1x = Tank1.X, t1y = Tank1.Y, t1a = Tank1.Angle, t1hp = Hp1, t1dead = Tank1.IsDead,
                t2x = Tank2.X, t2y = Tank2.Y, t2a = Tank2.Angle, t2hp = Hp2, t2dead = Tank2.IsDead,
                bullets = bulletSnaps,
                obs = obsSnaps,
                over = _gameOver,
                winner = _gameOver ? (Hp1 <= 0 ? 2 : 1) : 0
            });
        }
        catch { }
    }

    private void ApplyOwnerState(Dictionary<string, object> state)
    {
        Tank1.X = Convert.ToSingle(state.GetValueOrDefault("t1x") ?? Tank1.X);
        Tank1.Y = Convert.ToSingle(state.GetValueOrDefault("t1y") ?? Tank1.Y);
        Tank1.Angle = Convert.ToSingle(state.GetValueOrDefault("t1a") ?? Tank1.Angle);
        Hp1 = Convert.ToInt32(state.GetValueOrDefault("t1hp") ?? Hp1);
        Tank1.IsDead = Convert.ToBoolean(state.GetValueOrDefault("t1dead") ?? Tank1.IsDead);

        Tank2.X = Convert.ToSingle(state.GetValueOrDefault("t2x") ?? Tank2.X);
        Tank2.Y = Convert.ToSingle(state.GetValueOrDefault("t2y") ?? Tank2.Y);
        Tank2.Angle = Convert.ToSingle(state.GetValueOrDefault("t2a") ?? Tank2.Angle);
        Hp2 = Convert.ToInt32(state.GetValueOrDefault("t2hp") ?? Hp2);
        Tank2.IsDead = Convert.ToBoolean(state.GetValueOrDefault("t2dead") ?? Tank2.IsDead);

        if (state.TryGetValue("bullets", out var bRaw) && bRaw is JArray bArr)
        {
            lock (Bullets)
            {
                Bullets.Clear();
                foreach (JObject b in bArr.OfType<JObject>())
                {
                    float bx = (float)(b["x"] ?? 0f);
                    float by = (float)(b["y"] ?? 0f);
                    Bullets.Add(new Bullet
                    {
                        X = bx, Y = by, PrevX = bx, PrevY = by,
                        Angle = (float)(b["a"] ?? 0f),
                        Owner = (int)(b["o"] ?? 0)
                    });
                }
            }
        }

        if (state.TryGetValue("obs", out var oRaw) && oRaw is JArray oArr)
        {
            Obstacles.Clear();
            foreach (JObject o in oArr.OfType<JObject>())
            {
                Obstacles.Add(new Obstacle
                {
                    X = (float)(o["x"] ?? 0f),
                    Y = (float)(o["y"] ?? 0f),
                    W = (float)(o["w"] ?? 0f),
                    H = (float)(o["h"] ?? 0f),
                    IsHazard = (bool)(o["hz"] ?? false)
                });
            }
        }

        bool over = Convert.ToBoolean(state.GetValueOrDefault("over") ?? false);
        if (over && !IsGameOver)
        {
            _gameOver = true;
            int winner = Convert.ToInt32(state.GetValueOrDefault("winner") ?? 0);
            WinnerText = winner == LocalPlayerNumber ? "Victoria!" : "Derrota";
            IsGameOver = true;
            SpawnExplosion(
                winner == 2 ? Tank1.X : Tank2.X,
                winner == 2 ? Tank1.Y : Tank2.Y,
                Color.FromArgb("#FF6B6B"), 24, 200);
            FlashAlpha = 0.4;
        }

        Redraw?.Invoke();
    }

    private void ApplyGuestInput(Dictionary<string, object> input)
    {
        if (_gameOver) return;

        bool hold = Convert.ToBoolean(input.GetValueOrDefault("hold") ?? false);
        _holdingP2 = hold;

        long pulseTs = Convert.ToInt64(input.GetValueOrDefault("pulseTs") ?? 0L);
        if (pulseTs != 0 && pulseTs != _lastGuestPulse)
        {
            _lastGuestPulse = pulseTs;
            TryAdvance(Tank2, 2, ImpulseDistance, Tank2.Angle);
            TryShoot(2, TimeSpan.FromSeconds(TapShotCooldown));
        }
    }

    private void MoveBullets()
    {
        lock (Bullets)
        {
            for (int i = Bullets.Count - 1; i >= 0; i--)
            {
                var b = Bullets[i];
                b.PrevX = b.X;
                b.PrevY = b.Y;
                b.X += (float)(Math.Sin(b.Angle * Math.PI / 180) * BulletSpeed);
                b.Y -= (float)(Math.Cos(b.Angle * Math.PI / 180) * BulletSpeed);

                if (b.X < -10 || b.X > CanvasW + 10 || b.Y < -10 || b.Y > CanvasH + 10)
                {
                    Bullets.RemoveAt(i);
                    continue;
                }

                foreach (var o in Obstacles)
                {
                    if (b.X >= o.X && b.X <= o.X + o.W && b.Y >= o.Y && b.Y <= o.Y + o.H)
                    {
                        SpawnExplosion(b.X, b.Y, Color.FromArgb("#FBBF24"), count: 6, power: 80);
                        Bullets.RemoveAt(i);
                        break;
                    }
                }
            }
        }
    }

    private Obstacle? GetCollidingObstacle(float x, float y, float radius)
    {
        foreach (var o in Obstacles)
        {
            float cx = Math.Clamp(x, o.X, o.X + o.W);
            float cy = Math.Clamp(y, o.Y, o.Y + o.H);
            float dx = x - cx, dy = y - cy;
            if (dx * dx + dy * dy < radius * radius) return o;
        }
        return null;
    }

    private bool CollidesWithObstacle(float x, float y, float radius) =>
        GetCollidingObstacle(x, y, radius) != null;

    private void GenerateObstacles()
    {
        Obstacles.Clear();
        var rng = Random.Shared;
        int count = rng.Next(8, 12);
        int attempts = 0;
        while (Obstacles.Count < count && attempts++ < 120)
        {
            float w = rng.Next(34, 68);
            float h = rng.Next(18, 34);
            float x = rng.Next(20, (int)(CanvasW - w - 20));
            float y = rng.Next((int)(CanvasH * 0.25f), (int)(CanvasH * 0.75f - h));
            if (Math.Abs(y - (CanvasH - 70)) < 70 || Math.Abs(y - 70) < 70) continue;
            if (Obstacles.Any(o => RectsOverlap(x - 10, y - 10, w + 20, h + 20, o.X, o.Y, o.W, o.H))) continue;
            Obstacles.Add(new Obstacle { X = x, Y = y, W = w, H = h, IsHazard = rng.NextDouble() < 0.5 });
        }
    }

    private static bool RectsOverlap(float ax, float ay, float aw, float ah, float bx, float by, float bw, float bh) =>
        ax < bx + bw && ax + aw > bx && ay < by + bh && ay + ah > by;

    private void GenerateDecorations()
    {
        Decorations.Clear();
        var rng = Random.Shared;
        int count = rng.Next(8, 14);
        for (int i = 0; i < count; i++)
        {
            Decorations.Add(new Decoration
            {
                X = rng.Next(10, (int)CanvasW - 10),
                Y = rng.Next(10, (int)CanvasH - 10),
                Size = (float)(rng.NextDouble() * 8 + 6),
                Kind = rng.Next(0, 3),
            });
        }
    }

    private void UpdateParticles(float dt)
    {
        lock (Particles)
        {
            for (int i = Particles.Count - 1; i >= 0; i--)
            {
                var p = Particles[i];
                p.Life -= dt;
                if (p.Life <= 0)
                {
                    Particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Vy += 60 * dt;
                p.Vx *= 0.96f;
                p.Size = Math.Max(1, p.Size * 0.985f);
            }
        }
    }

    private void SpawnExplosion(float x, float y, Color color, int count = 18, float power = 160)
    {
        var rng = Random.Shared;
        lock (Particles)
        {
            for (int i = 0; i < count; i++)
            {
                double ang = rng.NextDouble() * Math.PI * 2;
                float speed = (float)(rng.NextDouble() * power + 40);
                Particles.Add(new Particle
                {
                    X = x, Y = y,
                    Vx = (float)Math.Cos(ang) * speed,
                    Vy = (float)Math.Sin(ang) * speed,
                    Life = (float)(rng.NextDouble() * 0.5 + 0.4),
                    MaxLife = 0.9f,
                    Size = (float)(rng.NextDouble() * 4 + 3),
                    Color = color,
                });
            }
        }
    }

    private void CheckCollisions()
    {
        lock (Bullets)
        {
            for (int i = Bullets.Count - 1; i >= 0; i--)
            {
                var b = Bullets[i];
                if (b.Owner == 1 && HitTest(b, Tank2))
                {
                    Bullets.RemoveAt(i);
                    Hp2 = Math.Max(0, Hp2 - 1);
                    SpawnExplosion(b.X, b.Y, Color.FromArgb("#F59E0B"));
                    FlashAlpha = 0.18;
                    if (Hp2 <= 0) EndGame(1);
                }
                else if (b.Owner == 2 && HitTest(b, Tank1))
                {
                    Bullets.RemoveAt(i);
                    Hp1 = Math.Max(0, Hp1 - 1);
                    SpawnExplosion(b.X, b.Y, Color.FromArgb("#FBBF24"));
                    FlashAlpha = 0.25;
                    if (Hp1 <= 0) EndGame(2);
                }
            }
        }
    }

    private static bool HitTest(Bullet b, TankState t) =>
        !t.IsDead &&
        Math.Abs(b.X - t.X) < TankSize / 2 + BulletSize &&
        Math.Abs(b.Y - t.Y) < TankSize / 2 + BulletSize;

    private async void EndGame(int winner)
    {
        _gameOver = true;
        var loser = winner == 1 ? Tank2 : Tank1;
        loser.IsDead = true;
        SpawnExplosion(loser.X, loser.Y, Color.FromArgb("#FF6B6B"), 36, 260);
        SpawnExplosion(loser.X, loser.Y, Color.FromArgb("#F59E0B"), 18, 180);
        FlashAlpha = 0.5;

        if (!IsOnlineMode)
        {
            if (winner == 1) { Wins++; Preferences.Set("tanks_wins", Wins); }
            else { Losses++; Preferences.Set("tanks_losses", Losses); }
            WinnerText = winner == 1 ? "Victoria!" : "Derrota";
        }
        else
        {
            WinnerText = winner == LocalPlayerNumber ? "Victoria!" : "Derrota";
        }

        IsGameOver = true;
        try { await SaveMatchAsync(winner); } catch { }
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
                GameConstants.SlugTanks,
                "Tanques",
                TournamentId,
                winner,
                Hp1,
                Hp2,
                (int)(DateTime.UtcNow - _startTime).TotalSeconds);
            return;
        }

        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var result = winner == 1 ? GameConstants.ResultWin : GameConstants.ResultLoss;
        var match = new MatchModel
        {
            GameId = GameConstants.SlugTanks,
            GameName = "Tanques",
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
                    Score = winner == 1 ? Hp1 : Hp2,
                    Result = result
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    private void AiMove(float dt)
    {
        if (Tank2.IsDead) return;

        var now = DateTime.UtcNow;
        float dx = Tank1.X - Tank2.X;
        float dy = Tank1.Y - Tank2.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        float angleToPlayer = NormalizeAngle((float)(Math.Atan2(dx, -dy) * 180 / Math.PI));

        if (now >= _aiNextDecisionAt)
        {
            var rng = Random.Shared;
            bool close = distance < 120;
            bool canShoot = HasLineOfSight(Tank2.X, Tank2.Y, Tank1.X, Tank1.Y);

            if (canShoot && distance < 315)
            {
                var aimNoise = DifficultyNoise();
                _aiTargetAngle = NormalizeAngle(angleToPlayer + aimNoise);
            }
            else if (close)
            {
                _aiTargetAngle = NormalizeAngle(angleToPlayer + (rng.NextDouble() < 0.5 ? 80 : -80));
            }
            else
            {
                _aiTargetAngle = NormalizeAngle(angleToPlayer + (float)(Math.Sin(Environment.TickCount64 * 0.001) * 16));
            }

            if (distance > 86 && Math.Abs(SignedAngleDelta(Tank2.Angle, _aiTargetAngle)) < 22)
                _aiMoveUntil = now.AddMilliseconds(rng.Next(280, 620));

            _aiNextDecisionAt = now.AddMilliseconds(rng.Next(380, 760));
        }

        var turn = SignedAngleDelta(Tank2.Angle, _aiTargetAngle);
        var maxTurn = RotationSpeed * dt;
        Tank2.Angle = NormalizeAngle(Tank2.Angle + Math.Clamp(turn, -maxTurn, maxTurn));

        bool alignedToMove = Math.Abs(SignedAngleDelta(Tank2.Angle, _aiTargetAngle)) < 18;
        if (now < _aiMoveUntil && alignedToMove)
        {
            if (!TryAdvance(Tank2, 2, HoldMoveSpeed * dt, Tank2.Angle))
            {
                _aiMoveUntil = DateTime.MinValue;
                _aiTargetAngle = NormalizeAngle(Tank2.Angle + (Random.Shared.NextDouble() < 0.5 ? 72 : -72));
                _aiNextDecisionAt = now.AddMilliseconds(180);
            }
        }

        bool aimedAtPlayer = Math.Abs(SignedAngleDelta(Tank2.Angle, angleToPlayer)) < 10;
        if (aimedAtPlayer && distance < 315 && HasLineOfSight(Tank2.X, Tank2.Y, Tank1.X, Tank1.Y))
            TryShoot(2, TimeSpan.FromSeconds(AiBulletCooldown));
    }

    private void RotateTanks(float dt)
    {
        if (!_holdingP1)
            Tank1.Angle = NormalizeAngle(Tank1.Angle + RotationSpeed * dt);

        if ((Mode == GameConstants.ModeLocalMultiplayer || IsOnlineMode) && !_holdingP2)
            Tank2.Angle = NormalizeAngle(Tank2.Angle - RotationSpeed * dt);
    }

    public void Pulse(int owner)
    {
        if (_gameOver) return;

        if (IsOnlineMode && !_isOwner)
        {
            _ = _realtime.SetAsync($"rooms/{RoomId}/guestInput", new
            {
                hold = _holdingP1,
                pulseTs = DateTime.UtcNow.Ticks
            });
            return;
        }

        var tank = owner == 1 ? Tank1 : Tank2;
        TryAdvance(tank, owner, ImpulseDistance, tank.Angle);
        TryShoot(owner, TimeSpan.FromSeconds(TapShotCooldown));
        Redraw?.Invoke();
    }

    public void SetHolding(int owner, bool isHolding)
    {
        if (owner == 1) _holdingP1 = isHolding;
        else _holdingP2 = isHolding;

        if (IsOnlineMode && !_isOwner)
        {
            _ = _realtime.SetAsync($"rooms/{RoomId}/guestInput", new
            {
                hold = isHolding,
                pulseTs = isHolding ? DateTime.UtcNow.Ticks : 0L
            });
            return;
        }

        if (isHolding)
            Pulse(owner);
    }

    private void HandleHeldInput(float dt)
    {
        if (_holdingP1 && !Tank1.IsDead)
        {
            TryAdvance(Tank1, 1, HoldMoveSpeed * dt, Tank1.Angle);
            TryShoot(1, TimeSpan.FromSeconds(HoldShotCooldown));
        }

        if ((Mode == GameConstants.ModeLocalMultiplayer || IsOnlineMode) && _holdingP2 && !Tank2.IsDead)
        {
            TryAdvance(Tank2, 2, HoldMoveSpeed * dt, Tank2.Angle);
            TryShoot(2, TimeSpan.FromSeconds(HoldShotCooldown));
        }
    }

    private bool TryAdvance(TankState tank, int owner, float distance, float angle)
    {
        float radians = angle * (float)Math.PI / 180f;
        float moveX = (float)Math.Sin(radians) * distance;
        float moveY = -(float)Math.Cos(radians) * distance;
        float nx = tank.X + moveX;
        float ny = tank.Y + moveY;

        float minY = TankSize;
        float maxY = CanvasH - TankSize;
        nx = Math.Clamp(nx, TankSize, CanvasW - TankSize);
        ny = Math.Clamp(ny, minY, maxY);

        var obstacle = GetCollidingObstacle(nx, ny, TankSize / 2 - 2);
        if (obstacle == null)
        {
            tank.X = nx;
            tank.Y = ny;
            return true;
        }

        if (TryPushObstacle(obstacle, moveX, moveY) &&
            !CollidesWithObstacle(nx, ny, TankSize / 2 - 2))
        {
            tank.X = nx;
            tank.Y = ny;
            return true;
        }

        return false;
    }

    private bool TryPushObstacle(Obstacle obstacle, float pushX, float pushY)
    {
        float length = MathF.Max(0.001f, MathF.Sqrt(pushX * pushX + pushY * pushY));
        float step = Math.Clamp(length * 0.65f, 2.2f, 12f);
        float dx = pushX / length * step;
        float dy = pushY / length * step;
        float nx = Math.Clamp(obstacle.X + dx, 4, CanvasW - obstacle.W - 4);
        float ny = Math.Clamp(obstacle.Y + dy, 4, CanvasH - obstacle.H - 4);

        foreach (var other in Obstacles)
        {
            if (ReferenceEquals(other, obstacle)) continue;
            if (RectsOverlap(nx - 2, ny - 2, obstacle.W + 4, obstacle.H + 4, other.X, other.Y, other.W, other.H))
                return false;
        }

        obstacle.X = nx;
        obstacle.Y = ny;
        return true;
    }

    private bool HasLineOfSight(float x1, float y1, float x2, float y2)
    {
        const int steps = 18;
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            float x = x1 + (x2 - x1) * t;
            float y = y1 + (y2 - y1) * t;
            if (Obstacles.Any(o => x >= o.X && x <= o.X + o.W && y >= o.Y && y <= o.Y + o.H))
                return false;
        }
        return true;
    }

    private static float NormalizeAngle(float angle)
    {
        angle %= 360f;
        return angle < 0 ? angle + 360f : angle;
    }

    private float DifficultyNoise()
    {
        return DifficultyLevel() switch
        {
            0 => Random.Shared.Next(-18, 19),
            2 => Random.Shared.Next(-5, 6),
            _ => Random.Shared.Next(-10, 11)
        };
    }

    private int DifficultyLevel()
    {
        var value = (Difficulty ?? string.Empty).ToLowerInvariant();
        if (value.Contains("facil") || value.Contains("easy")) return 0;
        if (value.Contains("dificil") || value.Contains("hard")) return 2;
        return 1;
    }

    private static float SignedAngleDelta(float current, float target)
    {
        var delta = (target - current + 540f) % 360f - 180f;
        return delta;
    }

    [RelayCommand]
    private void MoveLeft() => TryMovePlayer(-MoveStep, 0, -90);

    [RelayCommand]
    private void MoveRight() => TryMovePlayer(MoveStep, 0, 90);

    [RelayCommand]
    private void MoveUp() => TryMovePlayer(0, -MoveStep, 0);

    [RelayCommand]
    private void MoveDown() => TryMovePlayer(0, MoveStep, 180);

    private void TryMovePlayer(float dx, float dy, float angle)
    {
        Tank1.Angle = angle;
        float nx = Math.Clamp(Tank1.X + dx, TankSize, CanvasW - TankSize);
        float ny = Math.Clamp(Tank1.Y + dy, TankSize, CanvasH - TankSize);
        if (!CollidesWithObstacle(nx, ny, TankSize / 2 - 2))
        {
            Tank1.X = nx;
            Tank1.Y = ny;
        }
    }

    [RelayCommand]
    private void Fire() => Pulse(1);

    private void TryShoot(int owner, TimeSpan cooldown)
    {
        var now = DateTime.UtcNow;
        if (owner == 1)
        {
            if (now - _lastPlayerShot < cooldown) return;
            _lastPlayerShot = now;
        }
        else if (Mode == GameConstants.ModeAI)
        {
            if (now - _lastAiShot < cooldown) return;
            _lastAiShot = now;
        }
        else
        {
            if (now - _lastP2Shot < cooldown) return;
            _lastP2Shot = now;
        }

        Shoot(owner);
    }

    private void Shoot(int owner)
    {
        var tank = owner == 1 ? Tank1 : Tank2;
        if (tank.IsDead) return;
        lock (Bullets)
        {
            int active = Bullets.Count(x => x.Owner == owner);
            int maxActive = owner == 2 && Mode == GameConstants.ModeAI ? 1 : 3;
            if (active >= maxActive) return;

            float ang = tank.Angle * (float)Math.PI / 180f;
            float spawnX = tank.X + (float)Math.Sin(ang) * (TankSize / 2 + 6);
            float spawnY = tank.Y - (float)Math.Cos(ang) * (TankSize / 2 + 6);
            Bullets.Add(new Bullet
            {
                X = spawnX, Y = spawnY,
                PrevX = spawnX, PrevY = spawnY,
                Angle = tank.Angle,
                Owner = owner
            });

            SpawnExplosion(spawnX, spawnY,
                owner == 1 ? Color.FromArgb("#A855F7") : Color.FromArgb("#EF4444"),
                count: 6, power: 60);
        }
    }

    [RelayCommand]
    private void NewGame() => StartGame();

    [RelayCommand]
    private async Task GoBackAsync()
    {
        Stop();
        _initialized = false;
        await Shell.Current.GoToAsync("..");
    }

    public void Stop()
    {
        _isLoopRunning = false;
        System.Threading.Interlocked.Exchange(ref _isFrameQueued, 0);
        var loop = _gameLoop;
        _gameLoop = null;
        if (loop != null)
        {
            loop.Stop();
            loop.Elapsed -= OnTick;
            loop.Elapsed -= OnGuestTick;
            loop.Dispose();
        }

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

    partial void OnModeChanged(string value) => NotifyPerspectiveProperties();
    partial void OnPlayerNumberChanged(int value) => NotifyPerspectiveProperties();
    partial void OnPlayer1NameChanged(string value) => NotifyPerspectiveProperties();
    partial void OnPlayer2NameChanged(string value) => NotifyPerspectiveProperties();
    partial void OnHp1Changed(int value) => NotifyPerspectiveProperties();
    partial void OnHp2Changed(int value) => NotifyPerspectiveProperties();

    private void NotifyPerspectiveProperties()
    {
        OnPropertyChanged(nameof(IsOnlineMode));
        OnPropertyChanged(nameof(LocalPlayerLabel));
        OnPropertyChanged(nameof(RemotePlayerLabel));
        OnPropertyChanged(nameof(LocalHp));
        OnPropertyChanged(nameof(RemoteHp));
    }
}

public class TankState
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public bool IsDead { get; set; }
    public Color BodyColor { get; set; } = Colors.White;
    public Color TreadColor { get; set; } = Colors.Gray;
}

public class Bullet
{
    public float X { get; set; }
    public float Y { get; set; }
    public float PrevX { get; set; }
    public float PrevY { get; set; }
    public float Angle { get; set; }
    public int Owner { get; set; }
}

public class Particle
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Life { get; set; }
    public float MaxLife { get; set; } = 1f;
    public float Size { get; set; } = 4f;
    public Color Color { get; set; } = Colors.Orange;
}

public class Obstacle
{
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; }
    public float H { get; set; }
    public bool IsHazard { get; set; }
}

public class Decoration
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Size { get; set; }
    public int Kind { get; set; }
}
