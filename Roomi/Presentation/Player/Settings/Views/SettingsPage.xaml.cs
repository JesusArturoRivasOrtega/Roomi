using Roomi.Presentation.Player.Settings.ViewModels;

namespace Roomi.Presentation.Player.Settings.Views;

public partial class SettingsPage : ContentPage
{
    public SettingsPage(SettingsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
