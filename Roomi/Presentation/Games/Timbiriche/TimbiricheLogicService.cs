namespace Roomi.Presentation.Games.Timbiriche;

public class TimbiricheLogicService
{
    public const int GridSize = 5; // 5x5 dots → 4x4 boxes
    public const int Lines = GridSize - 1;

    // Horizontal lines: row 0..GridSize-1, col 0..Lines-1
    public bool[,] HLines { get; } = new bool[GridSize, Lines];
    // Vertical lines:   row 0..Lines-1,    col 0..GridSize-1
    public bool[,] VLines { get; } = new bool[Lines, GridSize];
    public int[,] BoxOwner { get; } = new int[Lines, Lines]; // 0=none, 1=P1, 2=P2

    public int[] Scores { get; } = [0, 0];

    public int PlaceHorizontal(int row, int col, int player)
    {
        if (row < 0 || row >= GridSize || col < 0 || col >= Lines) return -1;
        if (HLines[row, col]) return -1;
        HLines[row, col] = true;
        return CheckBoxes(player);
    }

    public int PlaceVertical(int row, int col, int player)
    {
        if (row < 0 || row >= Lines || col < 0 || col >= GridSize) return -1;
        if (VLines[row, col]) return -1;
        VLines[row, col] = true;
        return CheckBoxes(player);
    }

    private int CheckBoxes(int player)
    {
        int newBoxes = 0;
        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < Lines; c++)
                if (BoxOwner[r, c] == 0 && IsBoxComplete(r, c))
                {
                    BoxOwner[r, c] = player;
                    Scores[player - 1]++;
                    newBoxes++;
                }
        return newBoxes;
    }

    private bool IsBoxComplete(int r, int c) =>
        HLines[r, c] && HLines[r + 1, c] &&
        VLines[r, c] && VLines[r, c + 1];

    public bool IsGameOver()
    {
        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < Lines; c++)
                if (BoxOwner[r, c] == 0) return false;
        return true;
    }

    public int GetWinner() =>
        Scores[0] > Scores[1] ? 1 : Scores[1] > Scores[0] ? 2 : 0;

    public (bool isHorizontal, int row, int col) GetAiMove()
    {
        // 1) Try to complete a box
        for (int r = 0; r < GridSize; r++)
            for (int c = 0; c < Lines; c++)
                if (!HLines[r, c] && WouldCompleteBox(true, r, c))
                    return (true, r, c);

        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < GridSize; c++)
                if (!VLines[r, c] && WouldCompleteBox(false, r, c))
                    return (false, r, c);

        // 2) Avoid giving opponent a box (don't be the one that creates a 3-side)
        var safeMoves = new List<(bool, int, int)>();
        for (int r = 0; r < GridSize; r++)
            for (int c = 0; c < Lines; c++)
                if (!HLines[r, c] && !WouldGiveBox(true, r, c))
                    safeMoves.Add((true, r, c));

        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < GridSize; c++)
                if (!VLines[r, c] && !WouldGiveBox(false, r, c))
                    safeMoves.Add((false, r, c));

        if (safeMoves.Count > 0)
            return safeMoves[Random.Shared.Next(safeMoves.Count)];

        // 3) Pick the move that gives away the smallest chain
        var anyMoves = new List<(bool, int, int)>();
        for (int r = 0; r < GridSize; r++)
            for (int c = 0; c < Lines; c++)
                if (!HLines[r, c]) anyMoves.Add((true, r, c));
        for (int r = 0; r < Lines; r++)
            for (int c = 0; c < GridSize; c++)
                if (!VLines[r, c]) anyMoves.Add((false, r, c));

        if (anyMoves.Count > 0)
            return anyMoves[Random.Shared.Next(anyMoves.Count)];

        return (true, 0, 0);
    }

    private bool WouldCompleteBox(bool isH, int row, int col)
    {
        if (isH) HLines[row, col] = true;
        else VLines[row, col] = true;

        bool completes = false;
        if (isH)
        {
            if (row > 0 && IsBoxComplete(row - 1, col)) completes = true;
            if (row < Lines && IsBoxComplete(row, col)) completes = true;
        }
        else
        {
            if (col > 0 && IsBoxComplete(row, col - 1)) completes = true;
            if (col < Lines && IsBoxComplete(row, col)) completes = true;
        }

        if (isH) HLines[row, col] = false;
        else VLines[row, col] = false;
        return completes;
    }

    private bool WouldGiveBox(bool isH, int row, int col)
    {
        if (isH) HLines[row, col] = true;
        else VLines[row, col] = true;
        bool gives = false;

        if (isH)
        {
            if (row > 0 && CountBoxSides(row - 1, col) == 3) gives = true;
            if (row < Lines && CountBoxSides(row, col) == 3) gives = true;
        }
        else
        {
            if (col > 0 && CountBoxSides(row, col - 1) == 3) gives = true;
            if (col < Lines && CountBoxSides(row, col) == 3) gives = true;
        }

        if (isH) HLines[row, col] = false;
        else VLines[row, col] = false;
        return gives;
    }

    private int CountBoxSides(int r, int c) =>
        (HLines[r, c] ? 1 : 0) + (HLines[r + 1, c] ? 1 : 0) +
        (VLines[r, c] ? 1 : 0) + (VLines[r, c + 1] ? 1 : 0);
}
