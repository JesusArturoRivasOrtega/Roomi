using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Achievements.ViewModels;

public partial class AchievementsViewModel : ObservableObject
{
    private readonly FirestoreUserService _userService;
    private readonly IAuthService _auth;

    [ObservableProperty] private List<UserAchievementModel> achievements = [];
    [ObservableProperty] private int totalUnlocked;
    [ObservableProperty] private bool isLoading;

    public AchievementsViewModel(FirestoreUserService userService, IAuthService auth)
    {
        _userService = userService;
        _auth = auth;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var user = await _auth.GetCurrentUserAsync();
            if (user == null) return;
            Achievements = await _userService.GetUserAchievementsAsync(user.Uid);
            TotalUnlocked = Achievements.Count(a => a.Unlocked);
        }
        finally { IsLoading = false; }
    }
}
