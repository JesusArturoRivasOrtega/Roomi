namespace Roomi.Presentation.Games.TicTacToe;

public class TicTacToeLogicService
{
    private static readonly int[][] WinPatterns =
    {
        new[]{0,1,2}, new[]{3,4,5}, new[]{6,7,8}, // filas
        new[]{0,3,6}, new[]{1,4,7}, new[]{2,5,8}, // columnas
        new[]{0,4,8}, new[]{2,4,6}                  // diagonales
    };

    public string? CheckWinner(string[] board)
    {
        foreach (var pattern in WinPatterns)
        {
            var a = board[pattern[0]];
            if (a != "" && a == board[pattern[1]] && a == board[pattern[2]])
                return a;
        }
        return null;
    }

    public bool IsDraw(string[] board) =>
        board.All(cell => cell != "") && CheckWinner(board) == null;

    public int GetAIMove(string[] board, string aiSymbol)
    {
        var humanSymbol = aiSymbol == "X" ? "O" : "X";

        // 1. Ganar si es posible
        var win = FindBestMove(board, aiSymbol);
        if (win >= 0) return win;

        // 2. Bloquear al rival
        var block = FindBestMove(board, humanSymbol);
        if (block >= 0) return block;

        // 3. Centro
        if (board[4] == "") return 4;

        // 4. Esquinas
        int[] corners = { 0, 2, 6, 8 };
        var freeCorner = corners.FirstOrDefault(c => board[c] == "", -1);
        if (freeCorner >= 0) return freeCorner;

        // 5. Cualquier celda libre
        return Array.IndexOf(board, "");
    }

    private int FindBestMove(string[] board, string symbol)
    {
        foreach (var pattern in WinPatterns)
        {
            var vals = pattern.Select(i => board[i]).ToArray();
            if (vals.Count(v => v == symbol) == 2 && vals.Any(v => v == ""))
            {
                var emptyIdx = pattern.First(i => board[i] == "");
                return emptyIdx;
            }
        }
        return -1;
    }

    public int[]? GetWinningLine(string[] board)
    {
        foreach (var pattern in WinPatterns)
        {
            var a = board[pattern[0]];
            if (a != "" && a == board[pattern[1]] && a == board[pattern[2]])
                return pattern;
        }
        return null;
    }
}
