using Roomi.Presentation.Auth.ViewModels;

namespace Roomi.Presentation.Auth.Views;

public partial class OnboardingPage : ContentPage
{
    public OnboardingPage(OnboardingViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
