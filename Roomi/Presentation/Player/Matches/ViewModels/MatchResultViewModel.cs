using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;

namespace Roomi.Presentation.Player.Matches.ViewModels;

[QueryProperty(nameof(Result), "result")]
[QueryProperty(nameof(GameName), "gameName")]
[QueryProperty(nameof(ScoreText), "score")]
[QueryProperty(nameof(XpEarned), "xp")]
public partial class MatchResultViewModel : ObservableObject
{
    [ObservableProperty] private string result = "win";
    [ObservableProperty] private string gameName = string.Empty;
    [ObservableProperty] private string scoreText = string.Empty;
    [ObservableProperty] private int xpEarned;

    public string ResultEmoji => Result switch
    {
        GameConstants.ResultWin => "🏆",
        GameConstants.ResultDraw => "🤝",
        _ => "💀"
    };

    public string ResultTitle => Result switch
    {
        GameConstants.ResultWin => "¡Ganaste!",
        GameConstants.ResultDraw => "Empate",
        _ => "Derrota"
    };

    public Color ResultColor => Result switch
    {
        GameConstants.ResultWin => Color.FromArgb("#22C55E"),
        GameConstants.ResultDraw => Color.FromArgb("#F59E0B"),
        _ => Color.FromArgb("#EF4444")
    };

    [RelayCommand]
    private async Task PlayAgainAsync()
    {
        await Shell.Current.GoToAsync("../..");
    }

    [RelayCommand]
    private async Task GoHomeAsync()
    {
        await Shell.Current.GoToAsync(AppRoutes.Home);
    }

    [RelayCommand]
    private async Task ViewHistoryAsync()
    {
        await Shell.Current.GoToAsync(AppRoutes.MatchHistory);
    }
}
