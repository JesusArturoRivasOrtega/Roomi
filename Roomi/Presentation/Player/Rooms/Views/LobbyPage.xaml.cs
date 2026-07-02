using Roomi.Presentation.Player.Rooms.ViewModels;

namespace Roomi.Presentation.Player.Rooms.Views;

public partial class LobbyPage : ContentPage
{
    private readonly LobbyViewModel _vm;

    public LobbyPage(LobbyViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Dispose();
    }
}
