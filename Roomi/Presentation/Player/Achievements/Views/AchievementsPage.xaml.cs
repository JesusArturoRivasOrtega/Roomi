using Roomi.Presentation.Player.Achievements.ViewModels;

namespace Roomi.Presentation.Player.Achievements.Views;

public partial class AchievementsPage : ContentPage
{
    public AchievementsPage(AchievementsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
