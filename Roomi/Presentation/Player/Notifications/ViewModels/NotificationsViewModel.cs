using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Notifications.ViewModels;

public partial class NotificationsViewModel : ObservableObject
{
    private readonly FirestoreUserService _userService;
    private readonly IAuthService _auth;

    [ObservableProperty] private List<NotificationModel> notifications = [];
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool isEmpty;
    [ObservableProperty] private int unreadCount;

    public NotificationsViewModel(FirestoreUserService userService, IAuthService auth)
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

            Notifications = await _userService.GetUserNotificationsAsync(user.Uid);
            UnreadCount = Notifications.Count(n => !n.IsRead);
            IsEmpty = Notifications.Count == 0;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task MarkAllReadAsync()
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;
        await _userService.MarkAllNotificationsReadAsync(user.Uid);
        foreach (var n in Notifications) n.IsRead = true;
        UnreadCount = 0;
    }
}
