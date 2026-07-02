using Roomi.Presentation.Admin.Reports.ViewModels;

namespace Roomi.Presentation.Admin.Reports.Views;

public partial class ReportsPage : ContentPage
{
    private readonly ReportsViewModel _vm;

    public ReportsPage(ReportsViewModel vm)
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
        try
        {
            if (_vm.LoadCommand.CanExecute(null))
                await _vm.LoadCommand.ExecuteAsync(null);
        }
        catch { }
    }
}
