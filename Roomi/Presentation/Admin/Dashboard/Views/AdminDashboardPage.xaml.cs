using Roomi.Presentation.Admin.Dashboard.ViewModels;

namespace Roomi.Presentation.Admin.Dashboard.Views;

public partial class AdminDashboardPage : ContentPage
{
    private readonly AdminDashboardViewModel _vm;

    public AdminDashboardPage(AdminDashboardViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAdminArea();
        try { await _vm.LoadDataAsync(); } catch { }
    }
}
