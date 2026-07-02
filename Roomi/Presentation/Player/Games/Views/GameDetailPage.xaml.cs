using Roomi.Presentation.Player.Games.ViewModels;

namespace Roomi.Presentation.Player.Games.Views;

public partial class GameDetailPage : ContentPage
{
    public GameDetailPage(GameDetailViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
