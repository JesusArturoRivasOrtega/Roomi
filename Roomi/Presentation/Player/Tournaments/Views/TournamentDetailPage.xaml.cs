using Roomi.Presentation.Player.Tournaments.ViewModels;

namespace Roomi.Presentation.Player.Tournaments.Views;

public partial class TournamentDetailPage : ContentPage
{
    public TournamentDetailPage(TournamentDetailViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
