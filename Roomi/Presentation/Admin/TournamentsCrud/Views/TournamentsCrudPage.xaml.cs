using Roomi.Presentation.Admin.TournamentsCrud.ViewModels;

namespace Roomi.Presentation.Admin.TournamentsCrud.Views;

public partial class TournamentsCrudPage : ContentPage
{
    private readonly TournamentsCrudViewModel _vm;

    public TournamentsCrudPage(TournamentsCrudViewModel vm)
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
