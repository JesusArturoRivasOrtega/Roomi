using Roomi.Presentation.Admin.GamesCrud.ViewModels;

namespace Roomi.Presentation.Admin.GamesCrud.Views;

public partial class GamesCrudPage : ContentPage
{
    private readonly GamesCrudViewModel _vm;

    public GamesCrudPage(GamesCrudViewModel vm)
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
