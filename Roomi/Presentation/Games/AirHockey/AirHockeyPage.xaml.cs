using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using GraphicsImage = Microsoft.Maui.Graphics.IImage;

namespace Roomi.Presentation.Games.AirHockey;

public partial class AirHockeyPage : ContentPage, IDrawable
{
    private readonly AirHockeyViewModel _vm;
    private GraphicsImage? _courtImage;
    private GraphicsImage? _blueMalletImage;
    private GraphicsImage? _redMalletImage;
    private GraphicsImage? _puckImage;
    private bool _assetsLoaded;
    private bool _eventsAttached;
    private int _activeOwner;

    public AirHockeyPage(AirHockeyViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        AttachEvents();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AttachEvents();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await LoadCanvasAssetsAsync();
        await _vm.InitializeOnlineAsync();
        _vm.StartGame();
        GameCanvas.Invalidate();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_activeOwner != 0)
            _vm.ReleaseMallet(_activeOwner);
        _activeOwner = 0;
        DetachEvents();
        _vm.Stop();
    }

    private void AttachEvents()
    {
        if (_eventsAttached) return;

        _vm.Redraw += OnRedraw;
        GameCanvas.StartInteraction += OnCanvasStartInteraction;
        GameCanvas.DragInteraction += OnCanvasDragInteraction;
        GameCanvas.EndInteraction += OnCanvasEndInteraction;
        GameCanvas.CancelInteraction += OnCanvasCancelInteraction;
        _eventsAttached = true;
    }

    private void DetachEvents()
    {
        if (!_eventsAttached) return;

        _vm.Redraw -= OnRedraw;
        GameCanvas.StartInteraction -= OnCanvasStartInteraction;
        GameCanvas.DragInteraction -= OnCanvasDragInteraction;
        GameCanvas.EndInteraction -= OnCanvasEndInteraction;
        GameCanvas.CancelInteraction -= OnCanvasCancelInteraction;
        _eventsAttached = false;
    }

    private void OnRedraw()
    {
        if (Dispatcher.IsDispatchRequired)
            Dispatcher.Dispatch(() => GameCanvas?.Invalidate());
        else
            GameCanvas?.Invalidate();
    }

    private async Task LoadCanvasAssetsAsync()
    {
        if (_assetsLoaded) return;

        _courtImage = await LoadImageAsync("air_hockey_court.png");
        _blueMalletImage = await LoadImageAsync("air_hockey_mallet_blue.png");
        _redMalletImage = await LoadImageAsync("air_hockey_mallet_red.png");
        _puckImage = await LoadImageAsync("air_hockey_puck.png");
        _assetsLoaded = true;
    }

    private static async Task<GraphicsImage?> LoadImageAsync(string fileName)
    {
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync(fileName);
            return PlatformImage.FromStream(stream);
        }
        catch
        {
            return null;
        }
    }

    private void OnCanvasStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0) return;

        if (_vm.IsLocalMultiplayer)
        {
            ProcessAllTouches(e.Touches);
        }
        else
        {
            var boardPoint = ToBoardPoint(e.Touches[0]);
            _activeOwner = ResolveOwner(boardPoint);
            _vm.SetMalletTarget(_activeOwner, boardPoint.X, boardPoint.Y, true);
        }
    }

    private void OnCanvasDragInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0) return;

        if (_vm.IsLocalMultiplayer)
        {
            ProcessAllTouches(e.Touches);
        }
        else
        {
            var boardPoint = ToBoardPoint(e.Touches[0]);
            if (_activeOwner == 0)
                _activeOwner = ResolveOwner(boardPoint);
            _vm.SetMalletTarget(_activeOwner, boardPoint.X, boardPoint.Y, true);
        }
    }

    private void OnCanvasEndInteraction(object? sender, TouchEventArgs e)
    {
        if (_vm.IsLocalMultiplayer)
        {
            bool p1Active = e.Touches.Any(t => ResolveOwner(ToBoardPoint(t)) == 1);
            bool p2Active = e.Touches.Any(t => ResolveOwner(ToBoardPoint(t)) == 2);
            if (!p1Active) _vm.ReleaseMallet(1);
            if (!p2Active) _vm.ReleaseMallet(2);
            if (e.Touches.Length > 0) ProcessAllTouches(e.Touches);
        }
        else
        {
            if (_activeOwner == 0) return;
            _vm.ReleaseMallet(_activeOwner);
            _activeOwner = 0;
        }
    }

    private void OnCanvasCancelInteraction(object? sender, EventArgs e)
    {
        _vm.ReleaseMallet(1);
        _vm.ReleaseMallet(2);
        _activeOwner = 0;
    }

    private void ProcessAllTouches(PointF[] touches)
    {
        foreach (var touch in touches)
        {
            var boardPoint = ToBoardPoint(touch);
            int owner = ResolveOwner(boardPoint);
            _vm.SetMalletTarget(owner, boardPoint.X, boardPoint.Y, true);
        }
    }

    private int ResolveOwner(PointF boardPoint) =>
        _vm.IsLocalMultiplayer && boardPoint.Y < AirHockeyViewModel.CanvasH / 2f ? 2 : 1;

    private PointF ToBoardPoint(PointF point)
    {
        float width = (float)Math.Max(1, GameCanvas.Width);
        float height = (float)Math.Max(1, GameCanvas.Height);
        float scale = Math.Min(width / AirHockeyViewModel.CanvasW, height / AirHockeyViewModel.CanvasH);
        float offsetX = (width - AirHockeyViewModel.CanvasW * scale) / 2f;
        float offsetY = (height - AirHockeyViewModel.CanvasH * scale) / 2f;
        float x = (point.X - offsetX) / scale;
        float y = (point.Y - offsetY) / scale;
        return new PointF(x, y);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        float scale = Math.Min(
            dirtyRect.Width / AirHockeyViewModel.CanvasW,
            dirtyRect.Height / AirHockeyViewModel.CanvasH);
        float offsetX = (dirtyRect.Width - AirHockeyViewModel.CanvasW * scale) / 2f;
        float offsetY = (dirtyRect.Height - AirHockeyViewModel.CanvasH * scale) / 2f;

        canvas.SaveState();
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(scale, scale);

        DrawCourt(canvas);
        DrawSplitHint(canvas);
        DrawPuckTrail(canvas);
        DrawMallet(canvas, _vm.OpponentMallet, _redMalletImage, AirHockeyViewModel.MalletRadius * 2.55f);
        DrawMallet(canvas, _vm.PlayerMallet, _blueMalletImage, AirHockeyViewModel.MalletRadius * 2.55f);
        DrawPuck(canvas);
        DrawSparks(canvas);
        DrawFlash(canvas);

        canvas.RestoreState();
    }

    private void DrawCourt(ICanvas canvas)
    {
        if (_courtImage != null)
        {
            canvas.DrawImage(_courtImage, 0, 0, AirHockeyViewModel.CanvasW, AirHockeyViewModel.CanvasH);
            return;
        }

        canvas.SetFillPaint(new LinearGradientPaint
        {
            StartColor = Color.FromArgb("#1B0B24"),
            EndColor = Color.FromArgb("#061329"),
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        }, new RectF(0, 0, AirHockeyViewModel.CanvasW, AirHockeyViewModel.CanvasH));
        canvas.FillRectangle(0, 0, AirHockeyViewModel.CanvasW, AirHockeyViewModel.CanvasH);
        canvas.StrokeColor = Color.FromArgb("#FB3B69");
        canvas.StrokeSize = 4;
        canvas.DrawLine(34, 34, AirHockeyViewModel.CanvasW - 34, 34);
        canvas.StrokeColor = Color.FromArgb("#38BDF8");
        canvas.DrawLine(34, AirHockeyViewModel.CanvasH - 34, AirHockeyViewModel.CanvasW - 34, AirHockeyViewModel.CanvasH - 34);
        canvas.StrokeColor = Color.FromArgb("#AAFFFFFF");
        canvas.StrokeSize = 1.5f;
        canvas.DrawLine(34, AirHockeyViewModel.CanvasH / 2f, AirHockeyViewModel.CanvasW - 34, AirHockeyViewModel.CanvasH / 2f);
        canvas.DrawCircle(AirHockeyViewModel.CanvasW / 2f, AirHockeyViewModel.CanvasH / 2f, 48);
    }

    private static void DrawSplitHint(ICanvas canvas)
    {
        canvas.StrokeColor = Color.FromArgb("#22FFFFFF");
        canvas.StrokeSize = 1;
        canvas.DrawLine(42, AirHockeyViewModel.CanvasH / 2f, AirHockeyViewModel.CanvasW - 42, AirHockeyViewModel.CanvasH / 2f);
    }

    private void DrawPuckTrail(ICanvas canvas)
    {
        float speed = MathF.Sqrt(_vm.Puck.Vx * _vm.Puck.Vx + _vm.Puck.Vy * _vm.Puck.Vy);
        if (speed < 40f) return;

        float alpha = Math.Clamp(speed / 620f, 0.12f, 0.42f);
        canvas.StrokeColor = new Color(0.78f, 0.49f, 1f, alpha);
        canvas.StrokeSize = 7;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawLine(_vm.Puck.PrevX, _vm.Puck.PrevY, _vm.Puck.X, _vm.Puck.Y);
    }

    private static void DrawMallet(ICanvas canvas, AirMalletState mallet, GraphicsImage? image, float size)
    {
        canvas.FillColor = Color.FromArgb("#55000000");
        canvas.FillEllipse(mallet.X - size * 0.42f, mallet.Y + size * 0.22f, size * 0.84f, size * 0.2f);

        if (image != null)
        {
            canvas.DrawImage(image, mallet.X - size / 2f, mallet.Y - size / 2f, size, size);
            return;
        }

        canvas.FillColor = mallet.GlowColor;
        canvas.FillCircle(mallet.X, mallet.Y, AirHockeyViewModel.MalletRadius);
        canvas.StrokeColor = Colors.White;
        canvas.StrokeSize = 3;
        canvas.DrawCircle(mallet.X, mallet.Y, AirHockeyViewModel.MalletRadius - 4);
    }

    private void DrawPuck(ICanvas canvas)
    {
        float size = AirHockeyViewModel.PuckRadius * 3.9f;
        canvas.FillColor = Color.FromArgb("#77000000");
        canvas.FillEllipse(_vm.Puck.X - size * 0.36f, _vm.Puck.Y + size * 0.28f, size * 0.72f, size * 0.17f);

        if (_puckImage != null)
        {
            canvas.DrawImage(_puckImage, _vm.Puck.X - size / 2f, _vm.Puck.Y - size / 2f, size, size);
            return;
        }

        canvas.FillColor = Colors.White;
        canvas.FillCircle(_vm.Puck.X, _vm.Puck.Y, AirHockeyViewModel.PuckRadius);
        canvas.StrokeColor = Color.FromArgb("#C084FC");
        canvas.StrokeSize = 2.5f;
        canvas.DrawCircle(_vm.Puck.X, _vm.Puck.Y, AirHockeyViewModel.PuckRadius - 2);
    }

    private void DrawSparks(ICanvas canvas)
    {
        lock (_vm.Sparks)
        {
            foreach (var spark in _vm.Sparks)
            {
                float alpha = Math.Clamp(spark.Life / Math.Max(0.001f, spark.MaxLife), 0f, 1f);
                var color = spark.Color;
                canvas.FillColor = new Color(color.Red, color.Green, color.Blue, alpha);
                canvas.FillCircle(spark.X, spark.Y, spark.Size);
            }
        }
    }

    private void DrawFlash(ICanvas canvas)
    {
        if (_vm.FlashAlpha <= 0.01) return;

        canvas.FillColor = new Color(1f, 1f, 1f, (float)_vm.FlashAlpha);
        canvas.FillRectangle(0, 0, AirHockeyViewModel.CanvasW, AirHockeyViewModel.CanvasH);
    }
}
