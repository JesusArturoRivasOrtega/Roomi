using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Games;

namespace Roomi.Presentation.Games.Chess;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(Player1Name), "player1")]
[QueryProperty(nameof(Player2Name), "player2")]
[QueryProperty(nameof(Difficulty), "difficulty")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
[QueryProperty(nameof(PlayerNumber), "playerNumber")]
public partial class ChessViewModel : ObservableObject, IDisposable
{
    private readonly FirestoreRoomService _roomService;
    private readonly IAuthService _auth;
    private readonly FirestoreMatchService _matchService;
    private readonly OfflineSyncService _offlineSync;
    private readonly IConnectivityService _connectivity;
    private readonly Random _rng = new();
    private IDisposable? _roomListener;
    private int _selectedIndex = -1;
    private bool _whiteTurn = true;
    private bool _myPlaysWhite = true;
    private bool _initialized;
    private bool _isApplyingRemoteState;
    private bool _terminalMatchSaved;
    private DateTime _startTime = DateTime.UtcNow;
    private bool _whiteKingMoved;
    private bool _blackKingMoved;
    private bool _whiteQueenRookMoved;
    private bool _whiteKingRookMoved;
    private bool _blackQueenRookMoved;
    private bool _blackKingRookMoved;
    private int? _enPassantTarget;
    private int _halfmoveClock;
    private int _fullmoveNumber = 1;
    private readonly Dictionary<string, int> _positionCounts = new();

    [ObservableProperty] private string gameId = GameConstants.SlugChess;
    [ObservableProperty] private string mode = GameConstants.ModeAI;
    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string player1Name = "Blancas";
    [ObservableProperty] private string player2Name = "Negras";
    [ObservableProperty] private string difficulty = "Normal";
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private int playerNumber;
    [ObservableProperty] private ObservableCollection<ChessSquare> squares = [];
    // BoardView es la colección que se renderiza. Para el jugador blanco es igual
    // a Squares (a8 arriba-izq, h1 abajo-der). Para el jugador negro se invierte
    // para que sus piezas queden abajo y vea el tablero desde su perspectiva.
    [ObservableProperty] private ObservableCollection<ChessSquare> boardView = [];
    [ObservableProperty] private string statusMessage = "Turno de Blancas";
    [ObservableProperty] private string capturedByWhite = string.Empty;
    [ObservableProperty] private string capturedByBlack = string.Empty;
    [ObservableProperty] private ObservableCollection<CapturedPiece> capturedWhitePieces = [];
    [ObservableProperty] private ObservableCollection<CapturedPiece> capturedBlackPieces = [];
    [ObservableProperty] private bool isGameOver;
    [ObservableProperty] private string winnerText = string.Empty;

    public bool IsAiMode => Mode == GameConstants.ModeAI;
    public bool IsOnlineMode => Mode == GameConstants.ModeOnline;
    public string DifficultyLabel => NormalizeDifficulty() switch
    {
        "Facil" => "Fácil",
        "Dificil" => "Difícil",
        _ => "Normal"
    };
    public string ModeLabel => IsAiMode ? $"IA {DifficultyLabel}" :
        IsOnlineMode ? "Sala en línea" : "Dos jugadores";

    public ChessViewModel(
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
    }

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsAiMode));
        OnPropertyChanged(nameof(IsOnlineMode));
        OnPropertyChanged(nameof(ModeLabel));
    }

    partial void OnDifficultyChanged(string value)
    {
        OnPropertyChanged(nameof(DifficultyLabel));
        OnPropertyChanged(nameof(ModeLabel));
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        ResetBoard();
        _startTime = DateTime.UtcNow;

        if (IsOnlineMode && !string.IsNullOrWhiteSpace(RoomId))
            await InitializeOnlineAsync();

        UpdateStatus();
    }

    [RelayCommand]
    private async Task SquareTapped(int index)
    {
        if (index < 0 || index >= Squares.Count || IsGameOver) return;
        if (!CanCurrentDeviceMove()) return;

        var square = Squares[index];
        if (_selectedIndex >= 0 && Squares[index].IsLegalTarget)
        {
            await MovePieceAsync(_selectedIndex, index);
            return;
        }

        if (!string.IsNullOrEmpty(square.Piece) && BelongsToSide(square.Piece, _whiteTurn))
            SelectSquare(index);
        else
            ClearSelection();
    }

    [RelayCommand]
    private async Task Restart()
    {
        ResetBoard();
        await PushOnlineStateAsync();
        UpdateStatus();
    }

    [RelayCommand]
    private async Task Exit()
    {
        _roomListener?.Dispose();
        await Shell.Current.GoToAsync("..");
    }

    private async Task InitializeOnlineAsync()
    {
        try
        {
            var room = await _roomService.GetRoomAsync(RoomId);
            var uid = _auth.CurrentUid;
            if (room != null && uid != null)
            {
                PlayerNumber = OnlineGameRoleHelper.ResolvePlayerNumber(room, uid, PlayerNumber);
                _myPlaysWhite = PlayerNumber == 1;
                var white = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
                var black = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
                if (white != null) Player1Name = white.Username;
                if (black != null) Player2Name = black.Username;
            }
            else if (PlayerNumber is 1 or 2)
            {
                _myPlaysWhite = PlayerNumber == 1;
            }

            // Una vez sabemos de qué color juega este dispositivo, voltea la vista
            // si es negras. Hacerlo después de ResetBoard garantiza que las piezas
            // recién creadas se reordenen para esta perspectiva.
            RebuildBoardView();

            _roomListener = _roomService.ListenToRoom(RoomId, updated =>
            {
                if (updated?.GameState == null) return;
                MainThread.BeginInvokeOnMainThread(() => ApplyRemoteState(updated.GameState));
            });

            if (_myPlaysWhite && !HasBoardState(room?.GameState))
                await PushOnlineStateAsync();
            else if (room?.GameState != null)
                ApplyRemoteState(room.GameState);
        }
        catch
        {
            StatusMessage = "No se pudo enlazar la sala; jugando local.";
        }
    }

    private void ResetBoard()
    {
        var start = new[]
        {
            "r", "n", "b", "q", "k", "b", "n", "r",
            "p", "p", "p", "p", "p", "p", "p", "p",
            "", "", "", "", "", "", "", "",
            "", "", "", "", "", "", "", "",
            "", "", "", "", "", "", "", "",
            "", "", "", "", "", "", "", "",
            "P", "P", "P", "P", "P", "P", "P", "P",
            "R", "N", "B", "Q", "K", "B", "N", "R",
        };

        Squares = new ObservableCollection<ChessSquare>(
            start.Select((piece, index) => new ChessSquare(index, piece)));
        RebuildBoardView();
        _whiteTurn = true;
        _selectedIndex = -1;
        CapturedByWhite = string.Empty;
        CapturedByBlack = string.Empty;
        CapturedWhitePieces.Clear();
        CapturedBlackPieces.Clear();
        IsGameOver = false;
        WinnerText = string.Empty;
        _terminalMatchSaved = false;
        ClearSelection();
        ResetRuleState();
        RecordCurrentPosition();
    }

    private void RebuildBoardView()
    {
        // Mismas instancias de ChessSquare en ambas colecciones: cambios en Piece /
        // IsSelected / IsLegalTarget se propagan a los dos sin sincronización extra.
        var ordered = IsOnlineMode && !_myPlaysWhite
            ? Squares.Reverse()
            : (IEnumerable<ChessSquare>)Squares;
        BoardView = new ObservableCollection<ChessSquare>(ordered);
    }

    private void SelectSquare(int index)
    {
        ClearSelection();
        _selectedIndex = index;
        Squares[index].IsSelected = true;

        foreach (var target in GetLegalMoves(index))
            Squares[target].IsLegalTarget = true;
    }

    private void ClearSelection()
    {
        foreach (var square in Squares)
        {
            square.IsSelected = false;
            square.IsLegalTarget = false;
        }
        _selectedIndex = -1;
    }

    private async Task MovePieceAsync(int from, int to)
    {
        var moving = Squares[from].Piece;
        var captured = Squares[to].Piece;
        if (string.IsNullOrEmpty(moving)) return;
        if (!string.IsNullOrEmpty(captured) && char.ToUpperInvariant(captured[0]) == 'K') return;

        var originalMoving = moving;
        var movingWhite = char.IsUpper(originalMoving[0]);
        var movingKind = char.ToUpperInvariant(originalMoving[0]);
        var isPawnMove = movingKind == 'P';
        var isEnPassantCapture = isPawnMove &&
            _enPassantTarget == to &&
            string.IsNullOrEmpty(captured) &&
            from % 8 != to % 8;
        var capturedIndex = isEnPassantCapture
            ? movingWhite ? to + 8 : to - 8
            : to;

        if (isEnPassantCapture)
            captured = Squares[capturedIndex].Piece;

        if (!string.IsNullOrEmpty(captured))
        {
            if (_whiteTurn)
            {
                AddCapturedPiece(captured, byWhite: true);
            }
            else
            {
                AddCapturedPiece(captured, byWhite: false);
            }
        }

        var targetRow = to / 8;
        if (moving == "P" && targetRow == 0) moving = "Q";
        if (moving == "p" && targetRow == 7) moving = "q";

        var isCastling = movingKind == 'K' && Math.Abs(to - from) == 2;

        Squares[to].Piece = moving;
        Squares[from].Piece = string.Empty;
        if (isEnPassantCapture)
            Squares[capturedIndex].Piece = string.Empty;
        if (isCastling)
            MoveCastlingRook(from, to);

        UpdateRuleStateAfterMove(from, to, capturedIndex, originalMoving, captured);
        ClearSelection();

        if (!IsGameOver)
            _whiteTurn = !_whiteTurn;

        EvaluateGameStateAfterMove();
        if (!IsGameOver)
            EvaluateDrawRules();
        UpdateStatus();
        await PushOnlineStateAsync();

        if (!IsGameOver && IsAiMode && !_whiteTurn)
        {
            await Task.Delay(420);
            MakeAiMove();
            UpdateStatus();
        }
    }

    private void MakeAiMove()
    {
        var moves = GetAllMoves(white: false).ToList();
        if (moves.Count == 0)
        {
            if (IsKingInCheck(white: false)) EndGame(Player1Name);
            else DrawGame();
            return;
        }

        var difficultyKey = NormalizeDifficulty();
        var chosen = difficultyKey switch
        {
            "Facil" => moves[_rng.Next(moves.Count)],
            "Dificil" => moves.OrderByDescending(ScoreMove).First(),
            _ => moves.OrderByDescending(m => CaptureValue(Squares[m.To].Piece)).ThenBy(_ => _rng.Next()).First(),
        };

        _ = MovePieceAsync(chosen.From, chosen.To);
    }

    private int ScoreMove(ChessMove move)
    {
        int score = CaptureValue(Squares[move.To].Piece) * 10;
        int row = move.To / 8;
        int col = move.To % 8;
        score += 6 - Math.Abs(3 - row) - Math.Abs(3 - col);
        if (Squares[move.From].Piece == "p" && row == 7) score += 9;
        return score + _rng.Next(3);
    }

    private IEnumerable<ChessMove> GetAllMoves(bool white)
    {
        for (int i = 0; i < Squares.Count; i++)
        {
            if (!BelongsToSide(Squares[i].Piece, white)) continue;
            foreach (var target in GetLegalMoves(i))
                yield return new ChessMove(i, target);
        }
    }

    private List<int> GetLegalMoves(int index)
    {
        var piece = Squares[index].Piece;
        if (string.IsNullOrEmpty(piece)) return [];

        bool white = char.IsUpper(piece[0]);
        return GetPseudoLegalMoves(index)
            .Where(target => !WouldLeaveKingInCheck(index, target, white))
            .ToList();
    }

    private List<int> GetPseudoLegalMoves(int index)
    {
        var piece = Squares[index].Piece;
        var moves = new List<int>();
        if (string.IsNullOrEmpty(piece)) return moves;

        bool white = char.IsUpper(piece[0]);
        int row = index / 8;
        int col = index % 8;
        char kind = char.ToUpperInvariant(piece[0]);

        if (kind == 'P')
        {
            int dir = white ? -1 : 1;
            int startRow = white ? 6 : 1;
            AddPawnMove(moves, row + dir, col, white, captureOnly: false);
            if (row == startRow && IsEmpty(row + dir, col) && IsEmpty(row + dir * 2, col))
                AddIfInside(moves, row + dir * 2, col);
            AddPawnMove(moves, row + dir, col - 1, white, captureOnly: true);
            AddPawnMove(moves, row + dir, col + 1, white, captureOnly: true);
            return moves;
        }

        if (kind is 'R' or 'Q')
        {
            AddRay(moves, row, col, -1, 0, white);
            AddRay(moves, row, col, 1, 0, white);
            AddRay(moves, row, col, 0, -1, white);
            AddRay(moves, row, col, 0, 1, white);
        }

        if (kind is 'B' or 'Q')
        {
            AddRay(moves, row, col, -1, -1, white);
            AddRay(moves, row, col, -1, 1, white);
            AddRay(moves, row, col, 1, -1, white);
            AddRay(moves, row, col, 1, 1, white);
        }

        if (kind == 'N')
        {
            foreach (var (dr, dc) in new[] { (-2, -1), (-2, 1), (-1, -2), (-1, 2), (1, -2), (1, 2), (2, -1), (2, 1) })
                AddIfAvailable(moves, row + dr, col + dc, white);
        }

        if (kind == 'K')
        {
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    AddIfAvailable(moves, row + dr, col + dc, white);
                }
            }

            AddCastlingMoves(moves, index, white);
        }

        return moves;
    }

    private void AddPawnMove(List<int> moves, int row, int col, bool white, bool captureOnly)
    {
        if (!Inside(row, col)) return;
        var target = Squares[row * 8 + col].Piece;
        if (captureOnly)
        {
            if (!string.IsNullOrEmpty(target) && !BelongsToSide(target, white) &&
                char.ToUpperInvariant(target[0]) != 'K')
                moves.Add(row * 8 + col);
            else if (_enPassantTarget == row * 8 + col)
                moves.Add(row * 8 + col);
        }
        else if (string.IsNullOrEmpty(target))
        {
            moves.Add(row * 8 + col);
        }
    }

    private void AddRay(List<int> moves, int row, int col, int dr, int dc, bool white)
    {
        row += dr;
        col += dc;
        while (Inside(row, col))
        {
            var target = Squares[row * 8 + col].Piece;
            if (string.IsNullOrEmpty(target))
            {
                moves.Add(row * 8 + col);
            }
            else
            {
                if (!BelongsToSide(target, white) && char.ToUpperInvariant(target[0]) != 'K')
                    moves.Add(row * 8 + col);
                break;
            }
            row += dr;
            col += dc;
        }
    }

    private void AddIfAvailable(List<int> moves, int row, int col, bool white)
    {
        if (!Inside(row, col)) return;
        var target = Squares[row * 8 + col].Piece;
        if (string.IsNullOrEmpty(target) ||
            (!BelongsToSide(target, white) && char.ToUpperInvariant(target[0]) != 'K'))
            moves.Add(row * 8 + col);
    }

    private void AddIfInside(List<int> moves, int row, int col)
    {
        if (Inside(row, col)) moves.Add(row * 8 + col);
    }

    private bool IsEmpty(int row, int col) => Inside(row, col) && string.IsNullOrEmpty(Squares[row * 8 + col].Piece);

    private static bool Inside(int row, int col) => row is >= 0 and < 8 && col is >= 0 and < 8;

    private void AddCastlingMoves(List<int> moves, int kingIndex, bool white)
    {
        if (white && kingIndex != 60) return;
        if (!white && kingIndex != 4) return;

        if (CanCastle(white, kingSide: true))
            moves.Add(white ? 62 : 6);
        if (CanCastle(white, kingSide: false))
            moves.Add(white ? 58 : 2);
    }

    private bool CanCastle(bool white, bool kingSide)
    {
        if (white)
        {
            if (_whiteKingMoved) return false;
            if (kingSide && _whiteKingRookMoved) return false;
            if (!kingSide && _whiteQueenRookMoved) return false;
        }
        else
        {
            if (_blackKingMoved) return false;
            if (kingSide && _blackKingRookMoved) return false;
            if (!kingSide && _blackQueenRookMoved) return false;
        }

        var board = Squares.Select(square => square.Piece).ToArray();
        var kingFrom = white ? 60 : 4;
        var rookFrom = white
            ? kingSide ? 63 : 56
            : kingSide ? 7 : 0;
        var expectedRook = white ? "R" : "r";

        if (board[kingFrom] != (white ? "K" : "k") || board[rookFrom] != expectedRook)
            return false;
        if (IsKingInCheck(board, white))
            return false;

        var emptySquares = white
            ? kingSide ? new[] { 61, 62 } : new[] { 57, 58, 59 }
            : kingSide ? new[] { 5, 6 } : new[] { 1, 2, 3 };
        if (emptySquares.Any(index => !string.IsNullOrEmpty(board[index])))
            return false;

        var kingPath = white
            ? kingSide ? new[] { 61, 62 } : new[] { 59, 58 }
            : kingSide ? new[] { 5, 6 } : new[] { 3, 2 };
        return kingPath.All(index => !IsSquareAttacked(board, index / 8, index % 8, byWhite: !white));
    }

    private void MoveCastlingRook(int from, int to)
    {
        var (rookFrom, rookTo) = (from, to) switch
        {
            (60, 62) => (63, 61),
            (60, 58) => (56, 59),
            (4, 6) => (7, 5),
            (4, 2) => (0, 3),
            _ => (-1, -1)
        };

        if (rookFrom < 0) return;
        Squares[rookTo].Piece = Squares[rookFrom].Piece;
        Squares[rookFrom].Piece = string.Empty;
    }

    private void ResetRuleState()
    {
        _whiteKingMoved = false;
        _blackKingMoved = false;
        _whiteQueenRookMoved = false;
        _whiteKingRookMoved = false;
        _blackQueenRookMoved = false;
        _blackKingRookMoved = false;
        _enPassantTarget = null;
        _halfmoveClock = 0;
        _fullmoveNumber = 1;
        _positionCounts.Clear();
    }

    private void UpdateRuleStateAfterMove(int from, int to, int capturedIndex, string moving, string captured)
    {
        var movingWhite = char.IsUpper(moving[0]);
        var kind = char.ToUpperInvariant(moving[0]);

        UpdateCastlingRightsForMove(from, moving);
        if (!string.IsNullOrEmpty(captured))
            UpdateCastlingRightsForCapture(capturedIndex);

        _enPassantTarget = kind == 'P' && Math.Abs(to - from) == 16
            ? (from + to) / 2
            : null;

        _halfmoveClock = kind == 'P' || !string.IsNullOrEmpty(captured)
            ? 0
            : _halfmoveClock + 1;

        if (!movingWhite)
            _fullmoveNumber++;
    }

    private void UpdateCastlingRightsForMove(int from, string moving)
    {
        switch (moving)
        {
            case "K":
                _whiteKingMoved = true;
                break;
            case "k":
                _blackKingMoved = true;
                break;
            case "R" when from == 56:
                _whiteQueenRookMoved = true;
                break;
            case "R" when from == 63:
                _whiteKingRookMoved = true;
                break;
            case "r" when from == 0:
                _blackQueenRookMoved = true;
                break;
            case "r" when from == 7:
                _blackKingRookMoved = true;
                break;
        }
    }

    private void UpdateCastlingRightsForCapture(int capturedIndex)
    {
        switch (capturedIndex)
        {
            case 56:
                _whiteQueenRookMoved = true;
                break;
            case 63:
                _whiteKingRookMoved = true;
                break;
            case 0:
                _blackQueenRookMoved = true;
                break;
            case 7:
                _blackKingRookMoved = true;
                break;
        }
    }

    private void EvaluateDrawRules()
    {
        if (_halfmoveClock >= 100)
        {
            DrawGame("Empate por regla de 50 movimientos");
            return;
        }

        var key = BuildPositionKey();
        _positionCounts.TryGetValue(key, out var count);
        count++;
        _positionCounts[key] = count;
        if (count >= 3)
            DrawGame("Empate por repeticion");
    }

    private void RecordCurrentPosition()
    {
        var key = BuildPositionKey();
        _positionCounts[key] = 1;
    }

    private string BuildPositionKey()
    {
        var board = string.Join("", Squares.Select(s => string.IsNullOrEmpty(s.Piece) ? "." : s.Piece));
        var castling = string.Concat(
            !_whiteKingMoved && !_whiteKingRookMoved ? "K" : "",
            !_whiteKingMoved && !_whiteQueenRookMoved ? "Q" : "",
            !_blackKingMoved && !_blackKingRookMoved ? "k" : "",
            !_blackKingMoved && !_blackQueenRookMoved ? "q" : "");
        return $"{board}|{(_whiteTurn ? "w" : "b")}|{castling}|{_enPassantTarget?.ToString() ?? "-"}";
    }

    private static bool BelongsToSide(string piece, bool white) =>
        !string.IsNullOrEmpty(piece) && (white ? char.IsUpper(piece[0]) : char.IsLower(piece[0]));

    private void EvaluateGameStateAfterMove()
    {
        if (IsGameOver) return;

        bool sideToMoveWhite = _whiteTurn;
        bool inCheck = IsKingInCheck(sideToMoveWhite);
        bool hasLegalMove = GetAllMoves(sideToMoveWhite).Any();

        if (inCheck && !hasLegalMove)
        {
            EndGame(sideToMoveWhite ? Player2Name : Player1Name);
        }
        else if (!inCheck && !hasLegalMove)
        {
            DrawGame();
        }
    }

    private bool WouldLeaveKingInCheck(int from, int to, bool white)
    {
        var board = Squares.Select(square => square.Piece).ToArray();
        var moving = board[from];
        var isEnPassant = !string.IsNullOrEmpty(moving) &&
            char.ToUpperInvariant(moving[0]) == 'P' &&
            _enPassantTarget == to &&
            string.IsNullOrEmpty(board[to]) &&
            from % 8 != to % 8;

        board[to] = board[from];
        board[from] = string.Empty;
        if (isEnPassant)
            board[white ? to + 8 : to - 8] = string.Empty;

        return IsKingInCheck(board, white);
    }

    private bool IsKingInCheck(bool white) =>
        IsKingInCheck(Squares.Select(square => square.Piece).ToArray(), white);

    private static bool IsKingInCheck(string[] board, bool white)
    {
        string king = white ? "K" : "k";
        int kingIndex = Array.IndexOf(board, king);
        if (kingIndex < 0) return true;

        return IsSquareAttacked(board, kingIndex / 8, kingIndex % 8, byWhite: !white);
    }

    private static bool IsSquareAttacked(string[] board, int targetRow, int targetCol, bool byWhite)
    {
        for (int i = 0; i < board.Length; i++)
        {
            var piece = board[i];
            if (!BelongsToSide(piece, byWhite)) continue;

            int row = i / 8;
            int col = i % 8;
            char kind = char.ToUpperInvariant(piece[0]);

            if (kind == 'P')
            {
                int dir = byWhite ? -1 : 1;
                if (row + dir == targetRow && Math.Abs(col - targetCol) == 1)
                    return true;
            }
            else if (kind == 'N')
            {
                int dr = Math.Abs(row - targetRow);
                int dc = Math.Abs(col - targetCol);
                if ((dr == 2 && dc == 1) || (dr == 1 && dc == 2))
                    return true;
            }
            else if (kind == 'K')
            {
                if (Math.Abs(row - targetRow) <= 1 && Math.Abs(col - targetCol) <= 1)
                    return true;
            }
            else if (kind == 'R' || kind == 'B' || kind == 'Q')
            {
                if (CanRayAttack(board, row, col, targetRow, targetCol, kind))
                    return true;
            }
        }

        return false;
    }

    private static bool CanRayAttack(string[] board, int row, int col, int targetRow, int targetCol, char kind)
    {
        int dr = Math.Sign(targetRow - row);
        int dc = Math.Sign(targetCol - col);
        bool straight = row == targetRow || col == targetCol;
        bool diagonal = Math.Abs(targetRow - row) == Math.Abs(targetCol - col);

        if (kind == 'R' && !straight) return false;
        if (kind == 'B' && !diagonal) return false;
        if (kind == 'Q' && !straight && !diagonal) return false;
        if (dr == 0 && dc == 0) return false;

        int r = row + dr;
        int c = col + dc;
        while (Inside(r, c))
        {
            if (r == targetRow && c == targetCol)
                return true;

            if (!string.IsNullOrEmpty(board[r * 8 + c]))
                return false;

            r += dr;
            c += dc;
        }

        return false;
    }

    private bool CanCurrentDeviceMove()
    {
        if (IsAiMode && !_whiteTurn)
        {
            StatusMessage = "La IA esta pensando";
            return false;
        }

        if (IsOnlineMode && _whiteTurn != _myPlaysWhite)
        {
            StatusMessage = "Espera tu turno";
            return false;
        }

        return true;
    }

    private async Task PushOnlineStateAsync()
    {
        if (!IsOnlineMode || string.IsNullOrWhiteSpace(RoomId) || _isApplyingRemoteState) return;

        await _roomService.UpdateGameStateAsync(RoomId, new
        {
            board = Squares.Select(s => s.Piece).ToArray(),
            whiteTurn = _whiteTurn,
            capturedByWhite = CapturedByWhite,
            capturedByBlack = CapturedByBlack,
            whiteKingMoved = _whiteKingMoved,
            blackKingMoved = _blackKingMoved,
            whiteQueenRookMoved = _whiteQueenRookMoved,
            whiteKingRookMoved = _whiteKingRookMoved,
            blackQueenRookMoved = _blackQueenRookMoved,
            blackKingRookMoved = _blackKingRookMoved,
            enPassantTarget = _enPassantTarget,
            halfmoveClock = _halfmoveClock,
            fullmoveNumber = _fullmoveNumber,
            isGameOver = IsGameOver,
            winnerText = WinnerText
        });
    }

    private void ApplyRemoteState(Dictionary<string, object> state)
    {
        _isApplyingRemoteState = true;
        try
        {
            if (TryReadBoard(state, out var board) && board.Length == 64)
            {
                for (int i = 0; i < 64; i++)
                    Squares[i].Piece = board[i];
            }

            if (state.TryGetValue("whiteTurn", out var turn))
                _whiteTurn = Convert.ToBoolean(turn);
            if (state.TryGetValue("capturedByWhite", out var cw))
                CapturedByWhite = cw?.ToString() ?? string.Empty;
            if (state.TryGetValue("capturedByBlack", out var cb))
                CapturedByBlack = cb?.ToString() ?? string.Empty;
            if (state.TryGetValue("whiteKingMoved", out var wkm))
                _whiteKingMoved = Convert.ToBoolean(wkm);
            if (state.TryGetValue("blackKingMoved", out var bkm))
                _blackKingMoved = Convert.ToBoolean(bkm);
            if (state.TryGetValue("whiteQueenRookMoved", out var wqrm))
                _whiteQueenRookMoved = Convert.ToBoolean(wqrm);
            if (state.TryGetValue("whiteKingRookMoved", out var wkrm))
                _whiteKingRookMoved = Convert.ToBoolean(wkrm);
            if (state.TryGetValue("blackQueenRookMoved", out var bqrm))
                _blackQueenRookMoved = Convert.ToBoolean(bqrm);
            if (state.TryGetValue("blackKingRookMoved", out var bkrm))
                _blackKingRookMoved = Convert.ToBoolean(bkrm);
            if (state.TryGetValue("enPassantTarget", out var ep))
                _enPassantTarget = ReadOptionalInt(ep);
            if (state.TryGetValue("halfmoveClock", out var halfmove))
                _halfmoveClock = Convert.ToInt32(halfmove);
            if (state.TryGetValue("fullmoveNumber", out var fullmove))
                _fullmoveNumber = Convert.ToInt32(fullmove);
            if (state.TryGetValue("isGameOver", out var over))
                IsGameOver = Convert.ToBoolean(over);
            if (state.TryGetValue("winnerText", out var winner))
                WinnerText = winner?.ToString() ?? string.Empty;

            if (IsOnlineMode && _myPlaysWhite && IsGameOver && !_terminalMatchSaved)
                _ = SaveMatchAsync(ResultFromWinnerText());

            ClearSelection();
            RebuildCapturedPieces();
            UpdateStatus();
        }
        finally
        {
            _isApplyingRemoteState = false;
        }
    }

    private static bool TryReadBoard(Dictionary<string, object> state, out string[] board)
    {
        board = [];
        if (!state.TryGetValue("board", out var value) || value == null) return false;

        if (value is JArray array)
        {
            board = array.Select(token => token?.ToString() ?? string.Empty).ToArray();
            return true;
        }

        if (value is IEnumerable<object> objects)
        {
            board = objects.Select(item => item?.ToString() ?? string.Empty).ToArray();
            return true;
        }

        return false;
    }

    private static bool HasBoardState(Dictionary<string, object>? state) =>
        state != null && state.ContainsKey("board");

    private static int? ReadOptionalInt(object? value)
    {
        if (value == null) return null;
        if (value is JValue jv && jv.Type == JTokenType.Null) return null;
        var text = value.ToString();
        if (string.IsNullOrWhiteSpace(text) || text == "null") return null;
        return Convert.ToInt32(value);
    }

    private async void EndGame(string winner)
    {
        IsGameOver = true;
        WinnerText = $"Gana {winner}";
        StatusMessage = WinnerText;
        try { await SaveMatchAsync(winner == Player1Name ? GameConstants.ResultWin : GameConstants.ResultLoss); } catch { }
    }

    private async void DrawGame(string reason = "Empate por ahogado")
    {
        IsGameOver = true;
        WinnerText = reason;
        StatusMessage = WinnerText;
        try { await SaveMatchAsync(GameConstants.ResultDraw); } catch { }
    }

    private async Task SaveMatchAsync(string result)
    {
        if (IsOnlineMode)
        {
            if (_terminalMatchSaved) return;
            var winnerPlayer = result == GameConstants.ResultDraw
                ? 0
                : result == GameConstants.ResultWin ? 1 : 2;

            var saved = await OnlineMatchResultHelper.SaveAuthoritativeResultAsync(
                _roomService,
                _matchService,
                _auth,
                _connectivity,
                _offlineSync,
                RoomId,
                GameConstants.SlugChess,
                "Ajedrez",
                TournamentId,
                winnerPlayer,
                CapturedWhitePieces.Count,
                CapturedBlackPieces.Count,
                (int)(DateTime.UtcNow - _startTime).TotalSeconds);
            if (saved)
                _terminalMatchSaved = true;
            return;
        }

        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        var match = new MatchModel
        {
            GameId = GameConstants.SlugChess,
            GameName = "Ajedrez",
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
                    Score = CapturedWhitePieces.Count,
                    Result = result
                }
            ]
        };

        if (_connectivity.IsConnected) await _matchService.SaveMatchAsync(match);
        else _offlineSync.SavePendingMatch(match);
    }

    private void UpdateStatus()
    {
        if (IsGameOver)
        {
            StatusMessage = WinnerText;
            return;
        }

        var turnName = _whiteTurn ? Player1Name : Player2Name;
        if (IsKingInCheck(_whiteTurn))
        {
            StatusMessage = $"Jaque a {turnName}";
            return;
        }

        if (IsAiMode && !_whiteTurn)
            StatusMessage = "IA pensando...";
        else if (IsOnlineMode && _whiteTurn != _myPlaysWhite)
            StatusMessage = $"Turno de {turnName}";
        else
            StatusMessage = $"Turno de {turnName}";
    }

    private string ResultFromWinnerText()
    {
        if (WinnerText.StartsWith("Empate", StringComparison.OrdinalIgnoreCase))
            return GameConstants.ResultDraw;
        if (WinnerText.Contains(Player1Name, StringComparison.OrdinalIgnoreCase))
            return GameConstants.ResultWin;
        return GameConstants.ResultLoss;
    }

    private string NormalizeDifficulty()
    {
        var value = (Difficulty ?? string.Empty).ToLowerInvariant();
        if (value.Contains("fac") || value.Contains("fác") || value.Contains("easy")) return "Facil";
        if (value.Contains("dif") || value.Contains("difí") || value.Contains("hard")) return "Dificil";
        return "Normal";
    }

    private static int CaptureValue(string piece)
    {
        if (string.IsNullOrEmpty(piece)) return 0;
        return char.ToUpperInvariant(piece[0]) switch
        {
            'P' => 1,
            'N' or 'B' => 3,
            'R' => 5,
            'Q' => 9,
            'K' => 100,
            _ => 0
        };
    }

    private static string PieceLabel(string piece) => piece.ToUpperInvariant();

    private void AddCapturedPiece(string piece, bool byWhite)
    {
        if (byWhite)
        {
            CapturedByWhite += PieceLabel(piece);
            CapturedWhitePieces.Add(new CapturedPiece(PieceImageFor(piece)));
        }
        else
        {
            CapturedByBlack += PieceLabel(piece);
            CapturedBlackPieces.Add(new CapturedPiece(PieceImageFor(piece)));
        }
    }

    private void RebuildCapturedPieces()
    {
        CapturedWhitePieces = new ObservableCollection<CapturedPiece>(
            CapturedByWhite.Select(ch => new CapturedPiece(PieceImageFor(ch.ToString().ToLowerInvariant()))));
        CapturedBlackPieces = new ObservableCollection<CapturedPiece>(
            CapturedByBlack.Select(ch => new CapturedPiece(PieceImageFor(ch.ToString().ToUpperInvariant()))));
    }

    internal static string PieceImageFor(string piece) => piece switch
    {
        "K" => "chess_piece_white_king.png",
        "Q" => "chess_piece_white_queen.png",
        "R" => "chess_piece_white_rook.png",
        "B" => "chess_piece_white_bishop.png",
        "N" => "chess_piece_white_knight.png",
        "P" => "chess_piece_white_pawn.png",
        "k" => "chess_piece_black_king.png",
        "q" => "chess_piece_black_queen.png",
        "r" => "chess_piece_black_rook.png",
        "b" => "chess_piece_black_bishop.png",
        "n" => "chess_piece_black_knight.png",
        "p" => "chess_piece_black_pawn.png",
        _ => string.Empty
    };

    public void Dispose()
    {
        _roomListener?.Dispose();
        _roomListener = null;
        _initialized = false;
    }

    private readonly record struct ChessMove(int From, int To);
}

public partial class ChessSquare : ObservableObject
{
    public ChessSquare(int index, string piece)
    {
        Index = index;
        Row = index / 8;
        Column = index % 8;
        Piece = piece;
    }

    public int Index { get; }
    public int Row { get; }
    public int Column { get; }
    public bool IsLightSquare => (Row + Column) % 2 == 0;

    [ObservableProperty] private string piece;
    [ObservableProperty] private bool isSelected;
    [ObservableProperty] private bool isLegalTarget;

    public string PieceText => Piece;
    public string PieceImage => ChessViewModel.PieceImageFor(Piece);
    public double PieceOpacity => string.IsNullOrEmpty(Piece) ? 0 : 1;
    // Selected = gold tint; legal target = no change (dot/ring drawn on top); normal board colors
    public Color BackgroundColor => IsSelected
        ? (IsLightSquare ? Color.FromArgb("#F0C976") : Color.FromArgb("#C8963E"))
        : (IsLightSquare ? Color.FromArgb("#D6C6A8") : Color.FromArgb("#6B4F36"));
    public Color PieceColor => string.IsNullOrEmpty(Piece) ? Colors.Transparent :
        char.IsUpper(Piece[0]) ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#111827");
    public Color PieceBackground => string.IsNullOrEmpty(Piece) ? Colors.Transparent :
        char.IsUpper(Piece[0]) ? Color.FromArgb("#334155") : Color.FromArgb("#F8FAFC");

    // Small dot for empty legal-move squares
    public bool ShowMoveDot => IsLegalTarget && string.IsNullOrEmpty(Piece);
    // Translucent ring for capture squares
    public bool ShowCaptureRing => IsLegalTarget && !string.IsNullOrEmpty(Piece);

    partial void OnPieceChanged(string value) => OnVisualChanged();
    partial void OnIsSelectedChanged(bool value) => OnVisualChanged();
    partial void OnIsLegalTargetChanged(bool value) => OnVisualChanged();

    private void OnVisualChanged()
    {
        OnPropertyChanged(nameof(PieceText));
        OnPropertyChanged(nameof(PieceImage));
        OnPropertyChanged(nameof(PieceOpacity));
        OnPropertyChanged(nameof(BackgroundColor));
        OnPropertyChanged(nameof(PieceColor));
        OnPropertyChanged(nameof(PieceBackground));
        OnPropertyChanged(nameof(ShowMoveDot));
        OnPropertyChanged(nameof(ShowCaptureRing));
    }
}

public sealed class CapturedPiece(string image)
{
    public string Image { get; } = image;
}
