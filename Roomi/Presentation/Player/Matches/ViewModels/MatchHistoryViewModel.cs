using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Matches.ViewModels;

public partial class MatchHistoryViewModel : ObservableObject
{
    private readonly FirestoreMatchService _matchService;
    private readonly IAuthService _auth;

    [ObservableProperty] private List<MatchModel> matches = [];
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool isEmpty;

    public MatchHistoryViewModel(FirestoreMatchService matchService, IAuthService auth)
    {
        _matchService = matchService;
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

            Matches = await _matchService.GetUserMatchesAsync(user.Uid);
            IsEmpty = Matches.Count == 0;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");
}
