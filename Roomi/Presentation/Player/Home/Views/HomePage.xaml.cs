using Roomi.Core.Constants;
using Roomi.Presentation.Player.Home.ViewModels;

namespace Roomi.Presentation.Player.Home.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _vm;

    public HomePage(HomeViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowPlayerArea();
        try
        {
            await _vm.LoadDataAsync(forceRefresh: true);
            if (_vm.CurrentUser.IsAdmin)
            {
                if (Shell.Current is global::Roomi.AppShell adminShell)
                    adminShell.ShowAdminArea();
                await Shell.Current.GoToAsync(AppRoutes.AdminDashboard);
            }
        }
        catch { }
    }
}
