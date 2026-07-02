using Roomi.Presentation.Player.Rooms.ViewModels;

namespace Roomi.Presentation.Player.Rooms.Views;

public partial class OnlineMatchConfigPage : ContentPage
{
    public OnlineMatchConfigPage(OnlineMatchConfigViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    private void OnCreateTabClicked(object sender, EventArgs e)
    {
        if (BindingContext is OnlineMatchConfigViewModel vm)
            vm.IsCreating = true;
    }

    private void OnJoinTabClicked(object sender, EventArgs e)
    {
        if (BindingContext is OnlineMatchConfigViewModel vm)
            vm.IsCreating = false;
    }
}
