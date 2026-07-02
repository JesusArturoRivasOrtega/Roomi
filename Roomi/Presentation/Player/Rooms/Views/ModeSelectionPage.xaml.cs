using Roomi.Presentation.Player.Rooms.ViewModels;

namespace Roomi.Presentation.Player.Rooms.Views;

public partial class ModeSelectionPage : ContentPage
{
    public ModeSelectionPage(ModeSelectionViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
