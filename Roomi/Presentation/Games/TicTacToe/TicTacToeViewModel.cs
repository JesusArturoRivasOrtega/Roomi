using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Games;

namespace Roomi.Presentation.Games.TicTacToe;

[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
[QueryProperty(nameof(PlayerNumber), "playerNumber")]
public partial class TicTacToeViewModel : ObservableObject
{
    private readonly TicTacToeLogicService _logic = new();
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreUserService _userService;
    private readonly IAuthService _auth;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private readonly FirestoreRoomService _roomService;

    private string mode = GameConstants.ModeOffline;
    private string gameId = GameConstants.SlugTicTacToe;
    private string roomId = string.Empty;
    private string tournamentId = string.Empty;
    private string[] board = new[] { "", "", "", "", "", "", "", "", "" };
    private string currentTurn = "X";
    private string? winner;
    private bool isDraw;
    private bool isGameOver;
    private string player1Name = "Jugador 1";
    private string player2Name = "Jugador 2";
    private string player1Avatar = "X";
    private string player2Avatar = "O";
    private int playerNumber;
    private int scoreX;
    private int scoreO;
    private bool isMyTurn = true;
    private bool isAiMode;
    private string statusMessage = "Turno de X";
    private string turnHint = "X juega";
    private bool isXTurn = true;
    private bool[] winningCells = new bool[9];
    private bool isBusy;
    private string cell0 = string.Empty;
    private string cell1 = string.Empty;
    private string cell2 = string.Empty;
    private string cell3 = string.Empty;
    private string cell4 = string.Empty;
    private string cell5 = string.Empty;
    private string cell6 = string.Empty;
    private string cell7 = string.Empty;
    private string cell8 = string.Empty;
    private bool win0;
    private bool win1;
    private bool win2;
    private bool win3;
    private bool win4;
    private bool win5;
    private bool win6;
    private bool win7;
    private bool win8;

    public string Mode { get => mode; set => SetProperty(ref mode, value); }
    public string GameId { get => gameId; set => SetProperty(ref gameId, value); }
    public string RoomId { get => roomId; set => SetProperty(ref roomId, value); }
    public string TournamentId { get => tournamentId; set => SetProperty(ref tournamentId, value); }
    public string[] Board
    {
        get => board;
        set
        {
            if (SetProperty(ref board, value))
                SyncBoardCells();
        }
    }
    public string CurrentTurn { get => currentTurn; set => SetProperty(ref currentTurn, value); }
    public string? Winner { get => winner; set => SetProperty(ref winner, value); }
    public bool IsDraw { get => isDraw; set => SetProperty(ref isDraw, value); }
    public bool IsGameOver { get => isGameOver; set => SetProperty(ref isGameOver, value); }
    public string Player1Name { get => player1Name; set => SetProperty(ref player1Name, value); }
    public string Player2Name { get => player2Name; set => SetProperty(ref player2Name, value); }
    public string Player1Avatar { get => player1Avatar; set => SetProperty(ref player1Avatar, value); }
    public string Player2Avatar { get => player2Avatar; set => SetProperty(ref player2Avatar, value); }
    public int PlayerNumber { get => playerNumber; set => SetProperty(ref playerNumber, value); }
    public int ScoreX { get => scoreX; set => SetProperty(ref scoreX, value); }
    public int ScoreO { get => scoreO; set => SetProperty(ref scoreO, value); }
    public bool IsMyTurn { get => isMyTurn; set => SetProperty(ref isMyTurn, value); }
    public bool IsAiMode { get => isAiMode; set => SetProperty(ref isAiMode, value); }
    public string StatusMessage { get => statusMessage; set => SetProperty(ref statusMessage, value); }
    public string TurnHint { get => turnHint; set => SetProperty(ref turnHint, value); }
    public bool IsXTurn { get => isXTurn; set => SetProperty(ref isXTurn, value); }
    public bool[] WinningCells
    {
        get => winningCells;
        set
        {
            if (SetProperty(ref winningCells, value))
                SyncWinningCells();
        }
    }
    public bool IsBusy { get => isBusy; set => SetProperty(ref isBusy, value); }
    public string Cell0 { get => cell0; set => SetProperty(ref cell0, value); }
    public string Cell1 { get => cell1; set => SetProperty(ref cell1, value); }
    public string Cell2 { get => cell2; set => SetProperty(ref cell2, value); }
    public string Cell3 { get => cell3; set => SetProperty(ref cell3, value); }
    public string Cell4 { get => cell4; set => SetProperty(ref cell4, value); }
    public string Cell5 { get => cell5; set => SetProperty(ref cell5, value); }
    public string Cell6 { get => cell6; set => SetProperty(ref cell6, value); }
    public string Cell7 { get => cell7; set => SetProperty(ref cell7, value); }
    public string Cell8 { get => cell8; set => SetProperty(ref cell8, value); }
    public bool Win0 { get => win0; set => SetProperty(ref win0, value); }
    public bool Win1 { get => win1; set => SetProperty(ref win1, value); }
    public bool Win2 { get => win2; set => SetProperty(ref win2, value); }
    public bool Win3 { get => win3; set => SetProperty(ref win3, value); }
    public bool Win4 { get => win4; set => SetProperty(ref win4, value); }
    public bool Win5 { get => win5; set => SetProperty(ref win5, value); }
    public bool Win6 { get => win6; set => SetProperty(ref win6, value); }
    public bool Win7 { get => win7; set => SetProperty(ref win7, value); }
    public bool Win8 { get => win8; set => SetProperty(ref win8, value); }

    public IAsyncRelayCommand<string?> CellTappedCommand { get; }
    public IAsyncRelayCommand RestartCommand { get; }
    public IAsyncRelayCommand SaveAndExitCommand { get; }

    private string _mySymbol = "X";
    private DateTime _startTime = DateTime.UtcNow;
    private IDisposable? _roomListener;
    private bool _initialized;
    private string _scoredTerminalBoard = string.Empty;
    private bool _terminalMatchSaved;

    public TicTacToeViewModel(FirestoreMatchService matchService, FirestoreUserService userService,
        IAuthService auth, OfflineSyncService offlineSync, IConnectivityService connectivity,
        FirestoreRoomService roomService)
    {
        _matchService = matchService;
        _userService = userService;
        _auth = auth;
        _offlineSync = offlineSync;
        _connectivity = connectivity;
        _roomService = roomService;
        CellTappedCommand = new AsyncRelayCommand<string?>(CellTapped);
        RestartCommand = new AsyncRelayCommand(Restart);
        SaveAndExitCommand = new AsyncRelayCommand(SaveAndExit);
        SyncBoardCells();
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        IsAiMode = Mode == GameConstants.ModeAI;
        _startTime = DateTime.UtcNow;

        if (IsAiMode)
        {
            Player2Name = "CPU";
            Player2Avatar = "AI";
        }

        if (Mode == GameConstants.ModeOnline && !string.IsNullOrEmpty(RoomId))
        {
            try
            {
                var room = await _roomService.GetRoomAsync(RoomId);
                if (room != null && _auth.CurrentUid != null)
                {
                    PlayerNumber = OnlineGameRoleHelper.ResolvePlayerNumber(room, _auth.CurrentUid, PlayerNumber);
                    _mySymbol = PlayerNumber == 1 ? "X" : "O";
                    var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
                    var guest = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
                    if (owner != null) Player1Name = owner.Username;
                    if (guest != null) Player2Name = guest.Username;
                    Player1Avatar = "X";
                    Player2Avatar = "O";
                    IsMyTurn = CurrentTurn == _mySymbol;
                    ListenToRoom();
                    if (!HasBoardState(room.GameState) && PlayerNumber == 1)
                        await PushOnlineStateAsync();
                }
                else if (PlayerNumber is 1 or 2)
                {
                    _mySymbol = PlayerNumber == 1 ? "X" : "O";
                    IsMyTurn = CurrentTurn == _mySymbol;
                    ListenToRoom();
                }
            }
            catch
            {
                // network error: fall back to offline behavior
            }
        }

        UpdateTurnIndicator();
    }

    private void ListenToRoom()
    {
        _roomListener = _roomService.ListenToRoom(RoomId, async room =>
        {
            if (room?.GameState == null) return;
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (TryReadStringArray(room.GameState, "board", out var board, 9))
                    Board = NormalizeBoard(board);
                if (room.GameState.TryGetValue("currentTurn", out var t))
                    CurrentTurn = t.ToString()!;
                Winner = null;
                IsDraw = false;
                IsGameOver = false;
                WinningCells = new bool[9];
                CheckGameState();
                IsMyTurn = CurrentTurn == _mySymbol;
                UpdateTurnIndicator();
            });
        });
    }

    private async Task CellTapped(string? param)
    {
        if (!int.TryParse(param, out int index)) return;
        if (IsBusy || IsGameOver) return;
        if (index < 0 || index >= 9) return;
        Board = NormalizeBoard(Board);
        if (Board[index] != "") return;
        if (Mode == GameConstants.ModeOnline && !IsMyTurn) return;

        try
        {
            IsBusy = true;
            var newBoard = Board.ToArray();
            newBoard[index] = Mode == GameConstants.ModeOnline ? _mySymbol : CurrentTurn;
            Board = newBoard;

            CheckGameState();
            if (!IsGameOver)
            {
                CurrentTurn = CurrentTurn == "X" ? "O" : "X";

                // Bloquear inmediatamente el turno local en online. Si esperamos al
                // listener para que IsMyTurn se actualice por eco remoto, el usuario
                // alcanza a tocar varias celdas mientras viaja la red y termina
                // poniendo varias X locales antes de que llegue la confirmación.
                if (Mode == GameConstants.ModeOnline)
                    IsMyTurn = CurrentTurn == _mySymbol;

                UpdateTurnIndicator();

                if (Mode == GameConstants.ModeOnline)
                    await PushOnlineStateAsync();

                if (IsAiMode && CurrentTurn == "O")
                {
                    await Task.Delay(450);
                    MakeAiMove();
                    if (!IsGameOver)
                    {
                        CurrentTurn = "X";
                        UpdateTurnIndicator();
                    }
                }
            }
            else if (Mode == GameConstants.ModeOnline)
            {
                await PushOnlineStateAsync();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void MakeAiMove()
    {
        var move = _logic.GetAIMove(Board, "O");
        if (move < 0 || IsGameOver || Board[move] != "") return;

        var newBoard = Board.ToArray();
        newBoard[move] = "O";
        Board = newBoard;
        CheckGameState();
    }

    private void CheckGameState()
    {
        Board = NormalizeBoard(Board);
        var w = _logic.CheckWinner(Board);
        if (w != null)
        {
            Winner = w;
            IsGameOver = true;
            var boardKey = string.Concat(Board);
            if (_scoredTerminalBoard != boardKey)
            {
                if (w == "X") ScoreX++;
                else ScoreO++;
                _scoredTerminalBoard = boardKey;
            }

            var line = _logic.GetWinningLine(Board);
            if (line != null)
            {
                var arr = new bool[9];
                foreach (var i in line) arr[i] = true;
                WinningCells = arr;
            }

            string winnerName = w == "X" ? Player1Name : Player2Name;
            StatusMessage = $"Ganó {winnerName}";
            TurnHint = "Partida terminada";
            QueueTerminalSave();
        }
        else if (_logic.IsDraw(Board))
        {
            IsDraw = true;
            IsGameOver = true;
            StatusMessage = "Empate";
            TurnHint = "Partida terminada";
            QueueTerminalSave();
        }
        else
        {
            _scoredTerminalBoard = string.Empty;
        }
    }

    private void UpdateTurnIndicator()
    {
        IsXTurn = CurrentTurn == "X";
        if (IsAiMode)
        {
            TurnHint = CurrentTurn == "X" ? "Tu turno" : "Pensando...";
            StatusMessage = CurrentTurn == "X" ? "Tu turno" : "CPU pensando";
        }
        else if (Mode == GameConstants.ModeOnline)
        {
            var currentName = CurrentTurn == "X" ? Player1Name : Player2Name;
            TurnHint = IsMyTurn ? "Tu turno" : $"Turno de {currentName}";
            StatusMessage = TurnHint;
        }
        else
        {
            string name = CurrentTurn == "X" ? Player1Name : Player2Name;
            TurnHint = $"Turno de {name}";
            StatusMessage = TurnHint;
        }
    }

    private async Task Restart()
    {
        ResetBoard();
        CurrentTurn = "X";
        Winner = null;
        IsDraw = false;
        IsGameOver = false;
        IsMyTurn = _mySymbol == "X";
        WinningCells = new bool[9];
        _scoredTerminalBoard = string.Empty;
        _terminalMatchSaved = false;
        _startTime = DateTime.UtcNow;
        UpdateTurnIndicator();
        if (Mode == GameConstants.ModeOnline)
            await PushOnlineStateAsync();
    }

    private async Task SaveAndExit()
    {
        try
        {
            if (IsGameOver) await SaveTerminalMatchAsync();
            else await SaveMatch();
        }
        catch { }
        _roomListener?.Dispose();
        await Shell.Current.GoToAsync("..");
    }

    private void QueueTerminalSave()
    {
        if (_terminalMatchSaved) return;
        _ = SaveTerminalMatchAsync();
    }

    private async Task SaveTerminalMatchAsync()
    {
        if (_terminalMatchSaved) return;
        _terminalMatchSaved = true;
        await SaveMatch();
    }

    private async Task SaveMatch()
    {
        if (Mode == GameConstants.ModeOnline)
        {
            if (!IsGameOver) return;
            var winnerPlayer = IsDraw ? 0 : Winner == "X" ? 1 : 2;
            await OnlineMatchResultHelper.SaveAuthoritativeResultAsync(
                _roomService,
                _matchService,
                _auth,
                _connectivity,
                _offlineSync,
                RoomId,
                GameId,
                "Gato",
                TournamentId,
                winnerPlayer,
                ScoreX,
                ScoreO,
                (int)(DateTime.UtcNow - _startTime).TotalSeconds);
            return;
        }

        var currentUser = await _auth.GetCurrentUserAsync();
        if (currentUser == null) return;

        var duration = (int)(DateTime.UtcNow - _startTime).TotalSeconds;
        var match = new MatchModel
        {
            GameId = GameId,
            GameName = "Gato",
            Mode = string.IsNullOrWhiteSpace(TournamentId) ? Mode : GameConstants.ModeTournament,
            RoomId = string.IsNullOrEmpty(RoomId) ? null : RoomId,
            TournamentId = string.IsNullOrWhiteSpace(TournamentId) ? null : TournamentId,
            DurationSeconds = duration,
            Players = new List<MatchPlayerModel>
            {
                new() { Uid = currentUser.Uid, Username = currentUser.Username,
                    Avatar = currentUser.Avatar,
                    Result = Winner == _mySymbol ? GameConstants.ResultWin :
                             IsDraw ? GameConstants.ResultDraw : GameConstants.ResultLoss }
            }
        };

        if (_connectivity.IsConnected)
            await _matchService.SaveMatchAsync(match);
        else
            _offlineSync.SavePendingMatch(match);
    }

    private void ResetBoard() => Board = new[] { "", "", "", "", "", "", "", "", "" };

    private Task PushOnlineStateAsync()
    {
        if (Mode != GameConstants.ModeOnline || string.IsNullOrWhiteSpace(RoomId))
            return Task.CompletedTask;

        return _roomService.UpdateGameStateAsync(RoomId, new
        {
            board = Board,
            currentTurn = CurrentTurn,
            isGameOver = IsGameOver,
            winner = Winner,
            isDraw = IsDraw
        });
    }

    private static string[] NormalizeBoard(string[]? board)
    {
        var normalized = new[] { "", "", "", "", "", "", "", "", "" };
        if (board == null) return normalized;

        for (int i = 0; i < Math.Min(9, board.Length); i++)
            normalized[i] = board[i] == "O" || board[i] == "X" ? board[i] : string.Empty;
        return normalized;
    }

    private static bool HasBoardState(Dictionary<string, object>? state) =>
        state != null && state.ContainsKey("board");

    private static bool TryReadStringArray(Dictionary<string, object> state, string key, out string[] values, int expectedLength)
    {
        values = [];
        if (!state.TryGetValue(key, out var raw) || raw == null) return false;

        if (raw is Newtonsoft.Json.Linq.JArray jArray)
        {
            values = jArray.Select(token => token?.ToString() ?? string.Empty).ToArray();
            return values.Length >= expectedLength;
        }

        if (raw is not string && raw is IEnumerable<object> objects)
        {
            values = objects.Select(item => item?.ToString() ?? string.Empty).ToArray();
            return values.Length >= expectedLength;
        }

        if (raw is string[] strings)
        {
            values = strings;
            return values.Length >= expectedLength;
        }

        return false;
    }

    private void SyncBoardCells()
    {
        var safe = NormalizeBoard(Board);
        Cell0 = safe[0];
        Cell1 = safe[1];
        Cell2 = safe[2];
        Cell3 = safe[3];
        Cell4 = safe[4];
        Cell5 = safe[5];
        Cell6 = safe[6];
        Cell7 = safe[7];
        Cell8 = safe[8];
    }

    private void SyncWinningCells()
    {
        var safe = WinningCells is { Length: >= 9 } ? WinningCells : new bool[9];
        Win0 = safe[0];
        Win1 = safe[1];
        Win2 = safe[2];
        Win3 = safe[3];
        Win4 = safe[4];
        Win5 = safe[5];
        Win6 = safe[6];
        Win7 = safe[7];
        Win8 = safe[8];
    }

    public void OnDisappearing()
    {
        _roomListener?.Dispose();
        _roomListener = null;
        _initialized = false;
    }
}
