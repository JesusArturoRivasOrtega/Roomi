using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Games;

namespace Roomi.Presentation.Games.Timbiriche;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
[QueryProperty(nameof(PlayerNumber), "playerNumber")]
public partial class TimbiricheViewModel : ObservableObject
{
    public static readonly Color Player1Color = Color.FromArgb("#A855F7");
    public static readonly Color Player2Color = Color.FromArgb("#10B981");
    public static readonly Color Player1Fill  = Color.FromArgb("#5523283F");
    public static readonly Color Player2Fill  = Color.FromArgb("#5510B981");
    public static readonly Color LineIdle     = Color.FromArgb("#2C3543");
    public static readonly Color DotColor     = Color.FromArgb("#F0F6FC");

    private readonly FirestoreRoomService _roomService;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private TimbiricheLogicService _logic = new();
    private int _currentPlayer = 1;
    private bool _gameOver;
    private bool _isAiThinking;
    private bool _isApplyingRemoteState;
    private int _myPlayerNumber = 1;
    private IDisposable? _roomListener;
    private bool _initialized;
    private bool _terminalMatchSaved;
    private DateTime _startTime = DateTime.UtcNow;
    private readonly List<TimbiricheMove> _moveHistory = [];

    [ObservableProperty] private string gameId = "timbiriche";
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private int playerNumber;
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private int score1;
    [ObservableProperty] private int score2;
    [ObservableProperty] private string statusMessage = "Turno: Jugador 1";
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private string winnerText = string.Empty;
    [ObservableProperty] private Color currentPlayerColor = Player1Color;
    [ObservableProperty] private string currentPlayerLabel = "Jugador 1";

    [ObservableProperty] private List<LineCell> horizontalLines = [];
    [ObservableProperty] private List<LineCell> verticalLines = [];
    [ObservableProperty] private List<BoxCell> boxes = [];

    public int GridSize => TimbiricheLogicService.GridSize;
    public int Lines => TimbiricheLogicService.Lines;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public bool IsMyTurn => !IsOnlineMode || _currentPlayer == _myPlayerNumber;

    public TimbiricheViewModel(
        FirestoreRoomService roomService,
        IAuthService auth,
        FirestoreMatchService matchService,
        OfflineSyncService offlineSync,
        IConnectivityService connectivity)
    {
        _roomService = roomService;
        _auth = auth;
        _matchService = matchService;
        _offlineSync = offlineSync;
        _connectivity = connectivity;
        BuildGridData();
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        if (IsOnlineMode && !string.IsNullOrEmpty(RoomId))
        {
            try
            {
                var room = await _roomService.GetRoomAsync(RoomId);
                if (room != null && _auth.CurrentUid != null)
                {
                    PlayerNumber = OnlineGameRoleHelper.ResolvePlayerNumber(room, _auth.CurrentUid, PlayerNumber);
                    _myPlayerNumber = PlayerNumber == 2 ? 2 : 1;
                    var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
                    var guest = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
                    if (owner != null) Player1Name = owner.Username;
                    if (guest != null) Player2Name = guest.Username;
                    if (!HasMovesState(room.GameState) && _myPlayerNumber == 1)
                        await PushOnlineState();
                }
                else if (PlayerNumber is 1 or 2)
                {
                    _myPlayerNumber = PlayerNumber;
                }
                StartRoomListener();
            }
            catch { }
        }

        UpdateTurnIndicator();
        OnPropertyChanged(nameof(IsMyTurn));
    }

    private void StartRoomListener()
    {
        _roomListener = _roomService.ListenToRoom(RoomId, room =>
        {
            if (room?.GameState == null || _isApplyingRemoteState) return;
            MainThread.BeginInvokeOnMainThread(() => ApplyRemoteState(room.GameState));
        });
    }

    private void ApplyRemoteState(Dictionary<string, object> state)
    {
        if (!TryReadMoves(state, out var moves))
            return;

        _isApplyingRemoteState = true;
        try
        {
            _moveHistory.Clear();
            _moveHistory.AddRange(moves);

            _logic = new TimbiricheLogicService();
            foreach (var m in _moveHistory)
            {
                if (m.IsH) _logic.PlaceHorizontal(m.Row, m.Col, m.Player);
                else _logic.PlaceVertical(m.Row, m.Col, m.Player);
            }

            // Update existing line cells without rebuilding lists
            foreach (var line in HorizontalLines) { line.IsOwned = false; line.OwnerColor = LineIdle; }
            foreach (var line in VerticalLines)   { line.IsOwned = false; line.OwnerColor = LineIdle; }
            foreach (var box in Boxes)            { box.Owner = 0; box.Color = Colors.Transparent; }

            for (int r = 0; r < TimbiricheLogicService.GridSize; r++)
                for (int c = 0; c < TimbiricheLogicService.Lines; c++)
                    if (_logic.HLines[r, c])
                    {
                        var line = HorizontalLines.FirstOrDefault(l => l.Row == r && l.Col == c);
                        var move = _moveHistory.FirstOrDefault(m => m.IsH && m.Row == r && m.Col == c);
                        if (line != null && move != default)
                        {
                            line.IsOwned = true;
                            line.OwnerColor = move.Player == 1 ? Player1Color : Player2Color;
                        }
                    }

            for (int r = 0; r < TimbiricheLogicService.Lines; r++)
                for (int c = 0; c < TimbiricheLogicService.GridSize; c++)
                    if (_logic.VLines[r, c])
                    {
                        var line = VerticalLines.FirstOrDefault(l => l.Row == r && l.Col == c);
                        var move = _moveHistory.FirstOrDefault(m => !m.IsH && m.Row == r && m.Col == c);
                        if (line != null && move != default)
                        {
                            line.IsOwned = true;
                            line.OwnerColor = move.Player == 1 ? Player1Color : Player2Color;
                        }
                    }

            for (int r = 0; r < TimbiricheLogicService.Lines; r++)
                for (int c = 0; c < TimbiricheLogicService.Lines; c++)
                {
                    var box = Boxes.FirstOrDefault(b => b.Row == r && b.Col == c);
                    if (box == null) continue;
                    box.Owner = _logic.BoxOwner[r, c];
                    box.Color = _logic.BoxOwner[r, c] switch
                    {
                        1 => Player1Fill,
                        2 => Player2Fill,
                        _ => Colors.Transparent
                    };
                }

            Score1 = _logic.Scores[0];
            Score2 = _logic.Scores[1];

            if (state.TryGetValue("currentPlayer", out var cp))
                _currentPlayer = Convert.ToInt32(cp);

            if (_logic.IsGameOver() && !IsGameOver)
            {
                _gameOver = true;
                IsGameOver = true;
                int w = _logic.GetWinner();
                WinnerText = w == 0 ? "¡Empate!" : $"Ganó {(w == 1 ? Player1Name : Player2Name)}!";
                if (IsOnlineMode && _myPlayerNumber == 1)
                    _ = SaveMatchAsync(w);
            }

            UpdateTurnIndicator();
            OnPropertyChanged(nameof(IsMyTurn));
        }
        finally
        {
            _isApplyingRemoteState = false;
        }
    }

    private async Task PushOnlineState()
    {
        if (!IsOnlineMode || string.IsNullOrEmpty(RoomId) || _isApplyingRemoteState) return;
        var moves = _moveHistory.Select(m => new { h = m.IsH, r = m.Row, c = m.Col, p = m.Player }).ToArray();
        await _roomService.UpdateGameStateAsync(RoomId, new
        {
            moves,
            currentPlayer = _currentPlayer,
            score1 = Score1,
            score2 = Score2,
            isGameOver = _gameOver,
            winnerText = WinnerText
        });
    }

    private void BuildGridData()
    {
        var h = new List<LineCell>();
        for (int r = 0; r < GridSize; r++)
            for (int c = 0; c < Lines; c++)
                h.Add(new LineCell { Row = r, Col = c, IsHorizontal = true });
        HorizontalLines = h;

        var v = new List<LineCell>();
        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < GridSize; c++)
                v.Add(new LineCell { Row = r, Col = c, IsHorizontal = false });
        VerticalLines = v;

        var b = new List<BoxCell>();
        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < Lines; c++)
                b.Add(new BoxCell { Row = r, Col = c });
        Boxes = b;
    }

    [RelayCommand]
    private async Task TapLineAsync(LineCell? line)
    {
        if (line == null || _gameOver || line.IsOwned || _isAiThinking) return;
        if (IsOnlineMode && !IsMyTurn) return;
        if (Mode == GameConstants.ModeAI && _currentPlayer == 2) return;

        await ApplyMoveAsync(line);
    }

    private async Task ApplyMoveAsync(LineCell line)
    {
        int completedBoxes = line.IsHorizontal
            ? _logic.PlaceHorizontal(line.Row, line.Col, _currentPlayer)
            : _logic.PlaceVertical(line.Row, line.Col, _currentPlayer);

        if (completedBoxes < 0) return;

        _moveHistory.Add(new TimbiricheMove(line.IsHorizontal, line.Row, line.Col, _currentPlayer));

        line.IsOwned = true;
        line.OwnerColor = _currentPlayer == 1 ? Player1Color : Player2Color;

        RefreshBoxes();
        Score1 = _logic.Scores[0];
        Score2 = _logic.Scores[1];

        if (_logic.IsGameOver())
        {
            _gameOver = true;
            IsGameOver = true;
            int winner = _logic.GetWinner();
            WinnerText = winner == 0 ? "¡Empate!" : $"Ganó {(winner == 1 ? Player1Name : Player2Name)}!";
            if (!IsOnlineMode || _myPlayerNumber == 1)
            {
                try { await SaveMatchAsync(winner); } catch { }
            }
            if (IsOnlineMode) await PushOnlineState();
            return;
        }

        if (completedBoxes == 0)
        {
            _currentPlayer = _currentPlayer == 1 ? 2 : 1;
            UpdateTurnIndicator();
        }
        else
        {
            StatusMessage = $"+{completedBoxes} caja(s) - sigue {(_currentPlayer == 1 ? Player1Name : Player2Name)}";
        }

        OnPropertyChanged(nameof(IsMyTurn));
        if (IsOnlineMode) await PushOnlineState();

        if (Mode == GameConstants.ModeAI && _currentPlayer == 2 && !_gameOver && !_isAiThinking)
            await DoAiMoveAsync();
    }

    private void UpdateTurnIndicator()
    {
        CurrentPlayerColor = _currentPlayer == 1 ? Player1Color : Player2Color;
        if (IsOnlineMode)
        {
            var name = _currentPlayer == 1 ? Player1Name : Player2Name;
            CurrentPlayerLabel = name;
            StatusMessage = IsMyTurn ? "Tu turno" : $"Turno de {name}";
        }
        else
        {
            CurrentPlayerLabel = $"Jugador {_currentPlayer}";
            StatusMessage = $"Turno: Jugador {_currentPlayer}";
        }
    }

    private async Task DoAiMoveAsync()
    {
        _isAiThinking = true;
        StatusMessage = "IA pensando...";
        try
        {
            while (!_gameOver && _currentPlayer == 2)
            {
                await Task.Delay(450);
                var (isH, row, col) = _logic.GetAiMove();
                var line = isH
                    ? HorizontalLines.FirstOrDefault(l => l.Row == row && l.Col == col)
                    : VerticalLines.FirstOrDefault(l => l.Row == row && l.Col == col);
                if (line == null || line.IsOwned) break;

                int before = _logic.Scores[1];
                await ApplyMoveAsync(line);
                if (_logic.Scores[1] == before) break;
            }
        }
        finally
        {
            _isAiThinking = false;
        }
    }

    private void RefreshBoxes()
    {
        var now = DateTime.UtcNow;
        foreach (var box in Boxes)
        {
            int owner = _logic.BoxOwner[box.Row, box.Col];
            if (box.Owner == 0 && owner != 0) box.CapturedAt = now;
            box.Owner = owner;
            box.Color = owner switch
            {
                1 => Player1Fill,
                2 => Player2Fill,
                _ => Colors.Transparent
            };
        }
    }

    [RelayCommand]
    private async Task NewGame()
    {
        _logic = new TimbiricheLogicService();
        _moveHistory.Clear();
        _currentPlayer = 1;
        _gameOver = false;
        _isAiThinking = false;
        IsGameOver = false;
        _terminalMatchSaved = false;
        Score1 = 0;
        Score2 = 0;
        WinnerText = string.Empty;
        _startTime = DateTime.UtcNow;
        BuildGridData();
        UpdateTurnIndicator();
        OnPropertyChanged(nameof(IsMyTurn));
        if (IsOnlineMode)
            await PushOnlineState();
    }

    private async Task SaveMatchAsync(int winner)
    {
        if (IsOnlineMode)
        {
            if (_terminalMatchSaved) return;
            var saved = await OnlineMatchResultHelper.SaveAuthoritativeResultAsync(
                _roomService,
                _matchService,
                _auth,
                _connectivity,
                _offlineSync,
                RoomId,
                GameConstants.SlugTimbiriche,
                "Timbiriche",
                TournamentId,
                winner,
                Score1,
                Score2,
                (int)(DateTime.UtcNow - _startTime).TotalSeconds);
            if (saved)
                _terminalMatchSaved = true;
            return;
        }

        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var result = winner == 0
            ? GameConstants.ResultDraw
            : winner == 1 ? GameConstants.ResultWin : GameConstants.ResultLoss;

        var match = new MatchModel
        {
            GameId = GameConstants.SlugTimbiriche,
            GameName = "Timbiriche",
            Mode = string.IsNullOrWhiteSpace(TournamentId) ? Mode : GameConstants.ModeTournament,
            RoomId = IsOnlineMode && !string.IsNullOrWhiteSpace(RoomId) ? RoomId : null,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            DurationSeconds = (int)(DateTime.UtcNow - _startTime).TotalSeconds,
            Players =
            [
                new()
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar,
                    Score = Score1,
                    Result = result
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    [RelayCommand]
    private Task GoBackAsync()
    {
        OnDisappearing();
        return Shell.Current.GoToAsync("..");
    }

    public void OnDisappearing()
    {
        _roomListener?.Dispose();
        _roomListener = null;
        _initialized = false;
        _isAiThinking = false;
    }

    private static bool HasMovesState(Dictionary<string, object>? state) =>
        state != null && state.ContainsKey("moves");

    private static bool TryReadMoves(Dictionary<string, object> state, out List<TimbiricheMove> moves)
    {
        moves = [];
        if (!state.TryGetValue("moves", out var raw) || raw == null)
            return false;

        if (raw is JArray jArray)
        {
            foreach (var moveObj in jArray.OfType<JObject>())
                moves.Add(ReadMove(moveObj));
            return true;
        }

        if (raw is not string && raw is IEnumerable<object> objects)
        {
            foreach (var item in objects)
            {
                if (item is JObject jObj)
                    moves.Add(ReadMove(jObj));
                else if (item is Dictionary<string, object> dict)
                    moves.Add(ReadMove(dict));
            }
            return true;
        }

        return false;
    }

    private static TimbiricheMove ReadMove(JObject moveObj) => new(
        IsH: Convert.ToBoolean(moveObj["h"] ?? false),
        Row: Convert.ToInt32(moveObj["r"] ?? 0),
        Col: Convert.ToInt32(moveObj["c"] ?? 0),
        Player: Convert.ToInt32(moveObj["p"] ?? 1));

    private static TimbiricheMove ReadMove(Dictionary<string, object> moveObj) => new(
        IsH: Convert.ToBoolean(moveObj.GetValueOrDefault("h") ?? false),
        Row: Convert.ToInt32(moveObj.GetValueOrDefault("r") ?? 0),
        Col: Convert.ToInt32(moveObj.GetValueOrDefault("c") ?? 0),
        Player: Convert.ToInt32(moveObj.GetValueOrDefault("p") ?? 1));

    private readonly record struct TimbiricheMove(bool IsH, int Row, int Col, int Player);
}

public partial class LineCell : ObservableObject
{
    public int Row { get; set; }
    public int Col { get; set; }
    public bool IsHorizontal { get; set; }
    [ObservableProperty] private bool isOwned;
    [ObservableProperty] private Color ownerColor = TimbiricheViewModel.LineIdle;
}

public partial class BoxCell : ObservableObject
{
    public int Row { get; set; }
    public int Col { get; set; }
    public DateTime? CapturedAt { get; set; }
    [ObservableProperty] private int owner;
    [ObservableProperty] private Color color = Colors.Transparent;
}
