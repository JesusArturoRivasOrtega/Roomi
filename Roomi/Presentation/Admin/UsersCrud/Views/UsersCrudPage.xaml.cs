using Roomi.Presentation.Admin.UsersCrud.ViewModels;

namespace Roomi.Presentation.Admin.UsersCrud.Views;

public partial class UsersCrudPage : ContentPage
{
    private readonly UsersCrudViewModel _vm;

    public UsersCrudPage(UsersCrudViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await _vm.LoadUsersAsync(); } catch { }
    }
}
