namespace Roomi.Presentation.Games;

public static class GamePageTransitions
{
    public static async Task EnterAsync(ContentPage page)
    {
        if (page.Content is not View content) return;

        try
        {
            content.AbortAnimation("GameEnterFade");
            content.AbortAnimation("GameEnterScale");
            content.Opacity = 0;
            content.Scale = 0.985;
            content.TranslationY = 8;

            await Task.WhenAll(
                content.FadeToAsync(1, 180, Easing.CubicOut),
                content.ScaleToAsync(1, 220, Easing.CubicOut),
                content.TranslateToAsync(0, 0, 220, Easing.CubicOut));
        }
        catch
        {
            content.Opacity = 1;
            content.Scale = 1;
            content.TranslationY = 0;
        }
    }

    public static async Task PulseAsync(View? view, double scale = 1.035)
    {
        if (view == null) return;

        try
        {
            await view.ScaleToAsync(scale, 80, Easing.CubicOut);
            await view.ScaleToAsync(1, 120, Easing.CubicOut);
        }
        catch
        {
            view.Scale = 1;
        }
    }
}
