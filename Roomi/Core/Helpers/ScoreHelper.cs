using Roomi.Core.Constants;

namespace Roomi.Core.Helpers;

public static class ScoreHelper
{
    public static int CalculatePoints(string result) => result switch
    {
        GameConstants.ResultWin => GameConstants.PointsWin,
        GameConstants.ResultDraw => GameConstants.PointsDraw,
        _ => GameConstants.PointsLoss
    };

    public static int CalculateXp(string result) => result switch
    {
        GameConstants.ResultWin => GameConstants.XpWin,
        GameConstants.ResultDraw => GameConstants.XpDraw,
        _ => GameConstants.XpLoss
    };

    public static int CalculateLevel(int totalXp)
    {
        // Cada nivel requiere nivel*100 XP
        int level = 1;
        int xpNeeded = 0;
        while (xpNeeded + level * 100 <= totalXp)
        {
            xpNeeded += level * 100;
            level++;
        }
        return level;
    }

    public static int XpForNextLevel(int totalXp)
    {
        int level = CalculateLevel(totalXp);
        return level * 100;
    }

    public static int XpAtLevelStart(int totalXp)
    {
        int level = 1;
        int xpNeeded = 0;
        while (xpNeeded + level * 100 <= totalXp)
        {
            xpNeeded += level * 100;
            level++;
        }
        return xpNeeded;
    }

    public static double WinRate(int wins, int totalMatches)
    {
        if (totalMatches == 0) return 0;
        return Math.Round((double)wins / totalMatches * 100, 1);
    }

    public static string GetRankTitle(int level) => level switch
    {
        >= 50 => "Leyenda",
        >= 40 => "Gran Maestro",
        >= 30 => "Maestro",
        >= 20 => "Experto",
        >= 15 => "Avanzado",
        >= 10 => "Veterano",
        >= 5 => "Intermedio",
        _ => "Principiante"
    };
}
