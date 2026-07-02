using Roomi.Presentation.Admin.MatchesCrud.ViewModels;

namespace Roomi.Presentation.Admin.MatchesCrud.Views;

public partial class MatchesCrudPage : ContentPage
{
    private readonly MatchesCrudViewModel _vm;

    public MatchesCrudPage(MatchesCrudViewModel vm)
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
