using Roomi.Presentation.Auth.ViewModels;

namespace Roomi.Presentation.Auth.Views;

public partial class ForgotPasswordPage : ContentPage
{
    public ForgotPasswordPage(ForgotPasswordViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
