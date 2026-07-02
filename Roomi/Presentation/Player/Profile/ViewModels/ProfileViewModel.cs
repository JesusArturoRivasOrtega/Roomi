using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Profile.ViewModels;

public partial class ProfileViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly FirestoreUserService _userService;
    private readonly FirestoreMatchService _matchService;

    [ObservableProperty] private UserModel user = new() { Avatar = GameConstants.DefaultAvatarId, Username = "...", Level = 1 };
    [ObservableProperty] private List<MatchModel> recentMatches = new();
    [ObservableProperty] private bool isLoading = true;
    [ObservableProperty] private string rankTitle = "Principiante";
    [ObservableProperty] private string winRateText = "0%";

    public int XpForNextLevel => ScoreHelper.XpForNextLevel(User.Xp);
    public double XpProgress
    {
        get
        {
            int xpForNext = XpForNextLevel;
            if (xpForNext <= 0) return 0;
            int xpWithin = User.Xp - ScoreHelper.XpAtLevelStart(User.Xp);
            return Math.Min(1.0, (double)xpWithin / xpForNext);
        }
    }

    partial void OnUserChanged(UserModel value)
    {
        OnPropertyChanged(nameof(XpForNextLevel));
        OnPropertyChanged(nameof(XpProgress));
    }

    public ProfileViewModel(IAuthService auth, FirestoreUserService userService,
        FirestoreMatchService matchService)
    {
        _auth = auth;
        _userService = userService;
        _matchService = matchService;
    }

    public async Task LoadDataAsync()
    {
        IsLoading = true;
        try
        {
            // Forzar re-fetch para detectar cambios de IsAdmin recientes.
            _auth.InvalidateCachedUser();
            var fetched = await _auth.GetCurrentUserAsync();
            if (fetched == null)
            {
                User = new UserModel { Uid = "guest", Username = "Invitado", Avatar = GameConstants.DefaultAvatarId, Level = 1 };
                RankTitle = "Invitado";
                WinRateText = "—";
                return;
            }

            User = fetched;

            // Si el usuario es admin, NO debería estar en la pantalla de Profile (player).
            // Lo mandamos directo al panel de admin con su barra de navegación correcta.
            if (fetched.IsAdmin)
            {
                if (Shell.Current is global::Roomi.AppShell appShell)
                    appShell.ShowAdminArea();
                await Shell.Current.GoToAsync(AppRoutes.AdminDashboard);
                return;
            }

            RankTitle = ScoreHelper.GetRankTitle(User.Level);
            WinRateText = $"{ScoreHelper.WinRate(User.Wins, User.TotalMatches)}%";
            try
            {
                var matches = await _matchService.GetUserMatchesAsync(User.Uid);
                RecentMatches = matches.Take(5).ToList();
            }
            catch { }
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task Refresh() => LoadDataAsync();

    [RelayCommand]
    private async Task EditProfile() =>
        await Shell.Current.GoToAsync(AppRoutes.EditProfile);

    [RelayCommand]
    private async Task ViewAchievements() =>
        await Shell.Current.GoToAsync(AppRoutes.Achievements);

    [RelayCommand]
    private async Task ViewHistory() =>
        await Shell.Current.GoToAsync(AppRoutes.MatchHistory);

    [RelayCommand]
    private async Task Logout()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Cerrar sesión", "¿Seguro que quieres salir?", "Sí", "Cancelar");
        if (!confirm) return;
        await _auth.LogoutAsync();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAuthArea();
        await Shell.Current.GoToAsync(AppRoutes.Welcome);
    }
}
