using Roomi.Presentation.Player.Rooms.ViewModels;

namespace Roomi.Presentation.Player.Rooms.Views;

public partial class OfflineMatchConfigPage : ContentPage
{
    public OfflineMatchConfigPage(OfflineMatchConfigViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
