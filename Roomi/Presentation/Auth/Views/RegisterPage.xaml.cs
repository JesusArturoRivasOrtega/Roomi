using Roomi.Presentation.Auth.ViewModels;

namespace Roomi.Presentation.Auth.Views;

public partial class RegisterPage : ContentPage
{
    public RegisterPage(RegisterViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
