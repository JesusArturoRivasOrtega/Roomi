namespace Roomi.Core.Helpers;

public static class CodeGeneratorHelper
{
    private static readonly Random _rng = new();
    private const string Chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string GenerateRoomCode(int length = 6)
    {
        return new string(Enumerable.Repeat(Chars, length)
            .Select(s => s[_rng.Next(s.Length)]).ToArray());
    }

    public static string GenerateId() =>
        Guid.NewGuid().ToString("N")[..12].ToUpper();

    public static string GenerateMatchId() =>
        $"match_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{_rng.Next(1000, 9999)}";

    public static string GenerateTournamentId() =>
        $"tour_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{_rng.Next(100, 999)}";
}
