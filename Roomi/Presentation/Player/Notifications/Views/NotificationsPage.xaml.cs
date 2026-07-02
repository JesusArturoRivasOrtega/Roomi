using Roomi.Presentation.Player.Notifications.ViewModels;

namespace Roomi.Presentation.Player.Notifications.Views;

public partial class NotificationsPage : ContentPage
{
    public NotificationsPage(NotificationsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
